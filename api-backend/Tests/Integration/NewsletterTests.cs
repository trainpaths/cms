using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using api_backend.Models.Auth;
using api_backend.Models.Dto;
using api_backend.Models.Newsletter;
using api_backend.Services.Auth.JWT;
using api_backend.Services.Cms;
using api_backend.Services.Newsletter;
using api_backend.Services.Rendering;
using AwesomeAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace api_backend.Tests.Integration;

/// <summary>
/// The newsletter against a real database. Batches are run by hand (<see cref="Site.SendAsync"/>), the background worker only
/// runs in <see cref="Worker_SendsRightAfterTheSignup"/>. Time passes by moving stored dates back.
/// </summary>
public class NewsletterTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
	private const string Public = "/api/public/newsletter";
	private const string Admin = "/api/newsletter";
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static readonly CmsConfig On = ApiFactory.Cms with { Newsletter = new CmsNewsletterConfig { Enabled = true } };

	private sealed record Site(WebApplicationFactory<Program> App, FakeRenderer Renderer, CollectingEmailSender Mail,
		HttpClient Client, string Token) : IAsyncDisposable
	{
		private long _scheduled = -1;

		public QueryCounter Counter => App.Services.GetRequiredService<QueryCounter>();

		public ValueTask DisposeAsync()
		{
			Client.Dispose();
			return App.DisposeAsync();
		}

		/// <summary>One batch, like the worker: works out the due times first when something changed.</summary>
		public async Task<BatchOutcome> SendAsync(bool count = false)
		{
			using var scope = App.Services.CreateScope();
			var mailer = scope.ServiceProvider.GetRequiredService<NewsletterMailer>();
			var version = App.Services.GetRequiredService<NewsletterSignal>().Version;
			if (version != _scheduled)
				await mailer.RescheduleAsync(Ct);
			_scheduled = version;
			if (count)
			{
				Counter.Reset();
				Counter.TrackCaller();
			}
			return await mailer.SendDueAsync(Ct);
		}

		public async Task<HttpResponseMessage> RequestAsync(HttpMethod method, string url, JsonNode? body = null, bool count = false)
		{
			using var request = new HttpRequestMessage(method, url);
			request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Token);
			if (count)
			{
				Counter.Reset();
				request.Headers.Add(QueryCounter.Header, "1");
			}
			if (body is not null)
				request.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
			return await Client.SendAsync(request, Ct);
		}

		public async Task<T> DbAsync<T>(Func<AppDbContext, Task<T>> use)
		{
			using var scope = App.Services.CreateScope();
			return await use(scope.ServiceProvider.GetRequiredService<AppDbContext>());
		}

		public Task<NewsletterSubscriber> SubscriberAsync(string email) =>
			DbAsync(db => db.NewsletterSubscribers.AsNoTracking().SingleAsync(s => s.Email == email, Ct));

		/// <summary>As if this much time had passed for every subscriber.</summary>
		public Task PassAsync(TimeSpan time) => DbAsync(db => db.NewsletterSubscribers.ExecuteUpdateAsync(set => set
			.SetProperty(s => s.DueAt, s => s.DueAt - time)
			.SetProperty(s => s.LastSeriesAt, s => s.LastSeriesAt - time)
			.SetProperty(s => s.ConfirmSentAt, s => s.ConfirmSentAt - time)
			.SetProperty(s => s.LastSentAt, s => s.LastSentAt - time)
			.SetProperty(s => s.RejectedSince, s => s.RejectedSince - time), Ct));

		public async Task SignUpAsync(params string[] emails)
		{
			foreach (var email in emails)
				(await Client.PostAsJsonAsync($"{Public}/subscribe", new NewsletterSignupRequest(email), Ct))
					.StatusCode.Should().Be(HttpStatusCode.OK);
		}

		public async Task<Guid> AddEmailAsync(string subject)
		{
			var response = await RequestAsync(HttpMethod.Post, $"{Admin}/emails", EmailJson(subject));
			response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
			return (await response.Content.ReadFromJsonAsync<NewsletterEmailItem>(Ct))!.Id;
		}

		public async Task<(Guid Id, string Slug)> CreatePostAsync(string title, string? externalUrl = null)
		{
			var create = await RequestAsync(HttpMethod.Post, "/api/pages",
				new JsonObject { ["title"] = title, ["kind"] = "post", ["externalUrl"] = externalUrl });
			create.StatusCode.Should().Be(HttpStatusCode.Created);
			var page = (await create.Content.ReadFromJsonAsync<PageDetail>(Ct))!;
			return (page.Id, page.Slug);
		}

		public async Task SetStatusAsync(Guid id, string status) =>
			(await RequestAsync(HttpMethod.Put, $"/api/pages/{id}", new JsonObject { ["status"] = status }))
				.StatusCode.Should().Be(HttpStatusCode.OK);

		public List<string> SubjectsFor(string email) =>
			Mail.Messages.Where(m => m.To == email).Select(m => m.Subject).ToList();
	}

	private static JsonObject EmailJson(string subject) => new()
	{
		["subject"] = subject,
		["body"] = JsonNode.Parse("""{ "type": "doc", "content": [{ "type": "paragraph", "content": [{ "type": "text", "text": "Hello" }] }] }"""),
	};

	private async Task<Site> StartAsync(CmsConfig? cms = null, bool worker = false, int postDelay = 0,
		int batchSize = 40)
	{
		// one database for the class; before the app starts: its worker would send to the last test's subscribers
		using (var before = factory.Services.CreateScope())
		{
			var old = before.ServiceProvider.GetRequiredService<AppDbContext>();
			await old.NewsletterSubscribers.ExecuteDeleteAsync(Ct);
			await old.NewsletterEmails.ExecuteDeleteAsync(Ct);
			await old.NewsletterSettings.ExecuteDeleteAsync(Ct);
		}
		var (renderer, mail) = (new FakeRenderer(), new CollectingEmailSender());
		var app = factory.WithWebHostBuilder(b =>
		{
			b.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
			{
				["Email:LinkBaseUrl"] = "https://site.test",
				["Newsletter:PostDelayMinutes"] = postDelay.ToString(),
				["Newsletter:BatchSize"] = batchSize.ToString(),
				["RateLimiting:Newsletter:PermitLimit"] = "100000",
			}));
			b.ConfigureTestServices(s =>
			{
				s.RemoveAll<CmsConfig>();
				s.AddSingleton(cms ?? On);
				s.RemoveAll<IRendererClient>();
				s.AddSingleton<IRendererClient>(renderer);
				s.RemoveAll<Services.Email.IEmailSender>();
				s.AddSingleton<Services.Email.IEmailSender>(mail);
				if (!worker)
					s.Remove(s.Single(d => d.ImplementationType == typeof(NewsletterWorker)));
			});
		});
		var client = app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = false });
		using var scope = app.Services.CreateScope();
		var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
		var staff = new Staff { TotpConfirmedAt = DateTimeOffset.UtcNow, Email = $"news-{Guid.NewGuid()}@test.com", PasswordHash = "x" };
		db.Staff.Add(staff);
		await db.SaveChangesAsync(Ct);
		var token = app.Services.GetRequiredService<JwtTokenService>()
			.CreateAccessToken(staff.Id, staff.Email, "staff", ["staff"]).Token;
		return new Site(app, renderer, mail, client, token);
	}

	[Fact]
	public async Task Off_EverythingIs404_AndPublishingQueuesNothing()
	{
		await using var site = await StartAsync(ApiFactory.Cms);
		(await site.Client.PostAsJsonAsync($"{Public}/subscribe", new NewsletterSignupRequest("a@test.com"), Ct))
			.StatusCode.Should().Be(HttpStatusCode.NotFound);
		(await site.Client.PostAsync($"{Public}/unsubscribe?token=x", null, Ct)).StatusCode.Should().Be(HttpStatusCode.NotFound);
		(await site.RequestAsync(HttpMethod.Get, Admin)).StatusCode.Should().Be(HttpStatusCode.NotFound);
		(await site.Client.GetFromJsonAsync<InstanceConfig>("/api/public/instance", Ct))!.Newsletter.Should().BeFalse();
		(await site.Client.GetFromJsonAsync<SiteConfigResponse>("/api/public/site-config", Ct))!.Newsletter.Should().BeFalse();

		// rows from when it was on stay as they are
		await site.DbAsync(db =>
		{
			db.NewsletterSubscribers.Add(new NewsletterSubscriber
			{
				Email = "old@test.com", Token = "old", Lang = "en", ConfirmedAt = DateTimeOffset.UtcNow,
			});
			return db.SaveChangesAsync(Ct);
		});
		await site.SetStatusAsync((await site.CreatePostAsync("Unheard")).Id, "published");
		(await site.SubscriberAsync("old@test.com")).PendingPosts.Should().BeEmpty();
	}

	[Fact]
	public async Task Admin_NeedsStaff()
	{
		await using var site = await StartAsync();
		(await site.Client.GetAsync(Admin, Ct)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
		(await site.Client.GetAsync($"{Admin}/subscribers", Ct)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
		(await site.Client.GetAsync($"{Admin}/subscribers/export", Ct)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
	}

	[Theory]
	[InlineData("")]
	[InlineData("nobody")]
	[InlineData("a<victim@test.com>")]
	[InlineData("victim@test.com,1")]
	[InlineData("\"victim@test.com,1\"@test.com")]
	[InlineData("a@test.com\nBcc: b@test.com")]
	public async Task Signup_TakesOnePlainAddress(string email)
	{
		await using var site = await StartAsync();
		(await site.Client.PostAsJsonAsync($"{Public}/subscribe", new NewsletterSignupRequest(email), Ct))
			.StatusCode.Should().Be(HttpStatusCode.BadRequest);
	}

	[Fact]
	public async Task Signup_IsTheSameForAKnownAddress_AndIgnoresBots()
	{
		await using var site = await StartAsync();
		var first = await site.Client.PostAsJsonAsync($"{Public}/subscribe", new NewsletterSignupRequest(" A@Test.com "), Ct);
		var token = (await site.SubscriberAsync("a@test.com")).Token;
		var again = await site.Client.PostAsJsonAsync($"{Public}/subscribe", new NewsletterSignupRequest("a@test.com"), Ct);
		(await again.Content.ReadAsStringAsync(Ct)).Should().Be(await first.Content.ReadAsStringAsync(Ct));
		(await site.SubscriberAsync("a@test.com")).Token.Should().Be(token);

		await site.Client.PostAsJsonAsync($"{Public}/subscribe", new NewsletterSignupRequest("bot@test.com", null, "spam"), Ct);
		(await site.DbAsync(db => db.NewsletterSubscribers.CountAsync(Ct))).Should().Be(1);
	}

	[Fact]
	public async Task Series_GoesOutInOrder_OnePerInterval()
	{
		await using var site = await StartAsync();
		await site.AddEmailAsync("One");
		await site.AddEmailAsync("Two");
		await site.SignUpAsync("a@test.com");

		(await site.SendAsync()).Attempts.Should().Be(1);
		var next = await site.SendAsync();
		next.Attempts.Should().Be(0);
		next.NextDueAt.Should().BeCloseTo(DateTimeOffset.UtcNow.AddDays(2), TimeSpan.FromMinutes(1));

		await site.PassAsync(TimeSpan.FromDays(2));
		await site.SendAsync();
		(await site.SendAsync()).NextDueAt.Should().BeNull("both emails are out");
		site.SubjectsFor("a@test.com").Should().Equal("One", "Two");
	}

	[Fact]
	public async Task Series_MovingDeletingAndAddingEmails_RepeatsAndSkipsNone()
	{
		await using var site = await StartAsync();
		var (one, two, three) = (await site.AddEmailAsync("One"), await site.AddEmailAsync("Two"), await site.AddEmailAsync("Three"));
		await site.SignUpAsync("a@test.com");
		await site.SendAsync();

		// "One" (already had) goes last, "Three" first
		(await site.RequestAsync(HttpMethod.Put, $"{Admin}/emails/order", new JsonObject { ["ids"] = new JsonArray(three, two, one) }))
			.StatusCode.Should().Be(HttpStatusCode.NoContent);
		await site.PassAsync(TimeSpan.FromDays(2));
		await site.SendAsync();
		(await site.RequestAsync(HttpMethod.Delete, $"{Admin}/emails/{two}")).StatusCode.Should().Be(HttpStatusCode.NoContent);
		(await site.SendAsync()).NextDueAt.Should().BeNull();

		// somebody who had them all gets a new one an interval after their last
		await site.AddEmailAsync("Four");
		(await site.SendAsync()).NextDueAt.Should().BeCloseTo(DateTimeOffset.UtcNow.AddDays(2), TimeSpan.FromMinutes(1));
		await site.PassAsync(TimeSpan.FromDays(2));
		await site.SendAsync();
		site.SubjectsFor("a@test.com").Should().Equal("One", "Three", "Four");

		(await site.RequestAsync(HttpMethod.Put, $"{Admin}/emails/order", new JsonObject { ["ids"] = new JsonArray(three, two) }))
			.StatusCode.Should().Be(HttpStatusCode.Conflict);
	}

	[Fact]
	public async Task NewExternalPost_IsAnnouncedWithItsLink()
	{
		await using var site = await StartAsync();
		await site.SignUpAsync("a@test.com");
		await site.SetStatusAsync((await site.CreatePostAsync("Elsewhere", "https://example.com/article")).Id, "published");
		await site.SendAsync();
		site.Mail.Messages.Single().Body.Should().Contain("action:https://example.com/article|");
	}

	[Fact]
	public async Task NewPost_IsAnnouncedOnce_WhateverHappensToItLater()
	{
		await using var site = await StartAsync();
		await site.SignUpAsync("a@test.com", "b@test.com");
		var (id, slug) = await site.CreatePostAsync("Fresh news");
		await site.SendAsync();
		site.Mail.Messages.Should().BeEmpty("a draft is no news");

		await site.SetStatusAsync(id, "published");
		await site.SendAsync();
		site.SubjectsFor("a@test.com").Should().Equal("post Fresh news");
		site.SubjectsFor("b@test.com").Should().HaveCount(1);
		var token = (await site.SubscriberAsync("a@test.com")).Token;
		var mail = site.Mail.Messages.First(m => m.To == "a@test.com");
		mail.Body.Should().Contain($"action:https://site.test/{slug}")
			.And.Contain($"unsubscribe:https://site.test/newsletter-unsubscribe?token={token}");
		mail.Headers!["List-Unsubscribe"].Should().Be($"<https://site.test{Public}/unsubscribe?token={token}>");
		site.Renderer.Emails.Should().HaveCount(1, "rendered once for both");

		await site.SetStatusAsync(id, "published");
		await site.SetStatusAsync(id, "draft");
		await site.SetStatusAsync(id, "published");
		(await site.SendAsync()).Attempts.Should().Be(0);
	}

	[Fact]
	public async Task NewPost_TakenBackBeforeTheDelay_IsAnnouncedWhenPublishedAgain()
	{
		await using var site = await StartAsync(postDelay: 5);
		await site.SignUpAsync("a@test.com");
		var (id, _) = await site.CreatePostAsync("Too early");
		await site.SetStatusAsync(id, "published");
		(await site.SendAsync()).NextDueAt.Should().NotBeNull();
		(await site.SendAsync()).NextDueAt.Should().BeCloseTo(DateTimeOffset.UtcNow.AddMinutes(5), TimeSpan.FromMinutes(1));

		await site.SetStatusAsync(id, "draft");
		(await site.SendAsync()).NextDueAt.Should().BeNull();

		await site.SetStatusAsync(id, "published");
		await site.DbAsync(db => db.Pages.Where(p => p.Id == id)
			.ExecuteUpdateAsync(set => set.SetProperty(p => p.PublishedAt, DateTimeOffset.UtcNow.AddMinutes(-6)), Ct));
		await site.SendAsync();
		site.SubjectsFor("a@test.com").Should().Equal("post Too early");
	}

	[Fact]
	public async Task PostEmailsOff_AnnouncesNothing_AlsoNotLater()
	{
		await using var site = await StartAsync(postDelay: 5);
		await site.SignUpAsync("a@test.com");
		await site.SetStatusAsync((await site.CreatePostAsync("Waiting")).Id, "published");
		await SaveSettingsAsync(site, 1, postEmails: false);
		await site.SetStatusAsync((await site.CreatePostAsync("Quiet")).Id, "published");
		await SaveSettingsAsync(site, 1, postEmails: true);
		(await site.SubscriberAsync("a@test.com")).PendingPosts.Should().BeEmpty();
	}

	private static async Task SaveSettingsAsync(Site site, double days, bool postEmails) =>
		(await site.RequestAsync(HttpMethod.Put, $"{Admin}/settings",
			new JsonObject { ["intervalDays"] = days, ["postEmails"] = postEmails })).StatusCode.Should().Be(HttpStatusCode.OK);

	[Fact]
	public async Task RefusedAddress_IsPaused_ThenGivenUp_OthersGoOn()
	{
		await using var site = await StartAsync();
		await site.AddEmailAsync("One");
		site.Mail.Refused["bad@test.com"] = 0;
		await site.SignUpAsync("bad@test.com", "good@test.com");

		(await site.SendAsync()).Attempts.Should().Be(2);
		site.SubjectsFor("good@test.com").Should().Equal("One");
		var bad = await site.SubscriberAsync("bad@test.com");
		bad.RejectedSince.Should().NotBeNull();
		bad.DueAt.Should().BeCloseTo(DateTimeOffset.UtcNow.AddHours(12), TimeSpan.FromMinutes(1));

		// nobody else got a mail since: may be the server's fault
		await site.PassAsync(TimeSpan.FromDays(4));
		await site.SendAsync();
		(await site.SubscriberAsync("bad@test.com")).DueAt.Should().NotBeNull();

		await site.SignUpAsync("new@test.com");
		await site.SendAsync();
		await site.PassAsync(TimeSpan.FromHours(12));
		await site.SendAsync();
		bad = await site.SubscriberAsync("bad@test.com");
		(bad.DueAt, bad.RejectedSince is null).Should().Be((null, false));

		// signing up again = another chance
		site.Mail.Refused.Clear();
		await site.SignUpAsync("bad@test.com");
		await site.SendAsync();
		site.SubjectsFor("bad@test.com").Should().Equal("One");
		(await site.SubscriberAsync("bad@test.com")).RejectedSince.Should().BeNull();
	}

	[Fact]
	public async Task ServerFailure_KeepsWhatWentOut_AndBlamesNobody()
	{
		await using var site = await StartAsync();
		await site.AddEmailAsync("One");
		await site.SignUpAsync("a@test.com", "b@test.com", "c@test.com");
		site.Mail.FailsAfter = 1;

		(await site.SendAsync()).Failed.Should().BeTrue();
		site.Mail.FailsAfter = null;
		(await site.SendAsync()).Failed.Should().BeFalse();
		site.Mail.Messages.Select(m => m.To).Should().BeEquivalentTo("a@test.com", "b@test.com", "c@test.com");
		(await site.DbAsync(db => db.NewsletterSubscribers.CountAsync(s => s.RejectedSince != null, Ct))).Should().Be(0);
	}

	[Fact]
	public async Task UnrenderableEmail_WaitsAlone_OthersGoOn()
	{
		await using var site = await StartAsync(batchSize: 2);
		var broken = await site.AddEmailAsync("Broken");
		await site.AddEmailAsync("Two");
		site.Renderer.FailSubjects["Broken"] = 0;
		await site.SignUpAsync("a@test.com", "b@test.com", "c@test.com", "last@test.com");
		// the last in the queue gets another email
		await site.DbAsync(db => db.NewsletterSubscribers.Where(s => s.Email == "last@test.com")
			.ExecuteUpdateAsync(set => set.SetProperty(s => s.Received, new[] { broken }), Ct));

		(await site.SendAsync()).Failed.Should().BeFalse();
		(await site.SendAsync()).Attempts.Should().Be(1);
		site.Mail.Messages.Select(m => (m.To, m.Subject)).Should().Equal(("last@test.com", "Two"));
		var waiting = await site.SubscriberAsync("a@test.com");
		waiting.DueAt.Should().BeCloseTo(DateTimeOffset.UtcNow.AddHours(1), TimeSpan.FromMinutes(1));
		waiting.RejectedSince.Should().BeNull("the address isn't to blame");

		site.Renderer.FailSubjects.Clear();
		await site.PassAsync(TimeSpan.FromHours(1));
		await site.SendAsync();
		await site.SendAsync();
		site.SubjectsFor("a@test.com").Should().Equal("Broken");
	}

	[Fact]
	public async Task ConfirmEmails_GoBeforeAMailToTheWholeList()
	{
		await using var site = await StartAsync(On with { Newsletter = On.Newsletter with { ConfirmSignup = true } }, batchSize: 1);
		await site.AddEmailAsync("One");
		await site.SendAsync(); // works out the due times: not again below
		await site.SignUpAsync("old1@test.com", "old2@test.com");
		await site.DbAsync(db => db.NewsletterSubscribers.ExecuteUpdateAsync(set => set
			.SetProperty(s => s.ConfirmedAt, DateTimeOffset.UtcNow)
			.SetProperty(s => s.DueAt, DateTimeOffset.UtcNow.AddHours(-1)), Ct));

		await site.SignUpAsync("new@test.com");
		await site.SendAsync();
		site.Mail.Messages.Select(m => m.To).Should().Equal("new@test.com");
	}

	[Fact]
	public async Task Reschedule_WritesOnlyWhatChanged()
	{
		await using var site = await StartAsync(batchSize: 1);
		await site.AddEmailAsync("One");
		await site.AddEmailAsync("Two");
		await site.SignUpAsync("had-one@test.com", "waiting@test.com");
		await site.SendAsync();
		var before = await VersionsAsync();

		// a third email changes nobody's next date
		await site.AddEmailAsync("Three");
		await RescheduleAsync();
		(await VersionsAsync()).Should().Equal(before);

		await SaveSettingsAsync(site, 7, postEmails: true);
		await RescheduleAsync();
		var after = await VersionsAsync();
		after[0].Should().NotBe(before[0]);
		after[1].Should().Be(before[1]);
		(await site.SubscriberAsync("had-one@test.com")).DueAt.Should()
			.BeCloseTo(DateTimeOffset.UtcNow.AddDays(7), TimeSpan.FromMinutes(1));

		// Postgres' id of the transaction that wrote the row
		Task<List<string>> VersionsAsync() => site.DbAsync(db => db.Database
			.SqlQueryRaw<string>("SELECT xmin::text AS \"Value\" FROM newsletter_subscribers ORDER BY \"Email\"").ToListAsync(Ct));

		async Task RescheduleAsync()
		{
			using var scope = site.App.Services.CreateScope();
			await scope.ServiceProvider.GetRequiredService<NewsletterMailer>().RescheduleAsync(Ct);
		}
	}

	[Fact]
	public async Task ConfirmSignup_SendsOnlyTheLink_UntilItIsOpened()
	{
		await using var site = await StartAsync(On with { Newsletter = On.Newsletter with { ConfirmSignup = true } });
		await site.AddEmailAsync("One");
		await site.SignUpAsync("a@test.com", "never@test.com");
		await site.SendAsync();
		site.SubjectsFor("a@test.com").Should().Equal("confirm");
		site.Mail.Messages[0].Headers.Should().BeNull();

		// signing up over and over floods nobody
		await site.SignUpAsync("a@test.com");
		(await site.SendAsync()).Attempts.Should().Be(0);

		var token = site.Mail.LatestTokenFor("a@test.com")!;
		for (var i = 0; i < 2; i++)
			(await ConfirmAsync(token)).Should().BeTrue();
		(await ConfirmAsync("unknown")).Should().BeFalse();
		await site.SendAsync();
		site.SubjectsFor("a@test.com").Should().Equal("confirm", "One");

		await site.PassAsync(TimeSpan.FromDays(8));
		await site.SendAsync();
		(await site.DbAsync(db => db.NewsletterSubscribers.Select(s => s.Email).ToListAsync(Ct))).Should().Equal("a@test.com");

		async Task<bool> ConfirmAsync(string value) =>
			(await (await site.Client.PostAsJsonAsync($"{Public}/confirm", new NewsletterTokenRequest(value), Ct))
				.Content.ReadFromJsonAsync<NewsletterTokenResult>(Ct))!.Found;
	}

	[Fact]
	public async Task Unsubscribe_ByLinkOrMailClient_DeletesTheAddress()
	{
		await using var site = await StartAsync();
		await site.SignUpAsync("a@test.com");
		var token = (await site.SubscriberAsync("a@test.com")).Token;

		var page = await site.Client.GetAsync($"{Public}/unsubscribe?token={token}", Ct);
		page.StatusCode.Should().Be(HttpStatusCode.Redirect);
		page.Headers.Location!.ToString().Should().Be($"/newsletter-unsubscribe?token={token}");
		(await site.DbAsync(db => db.NewsletterSubscribers.CountAsync(Ct))).Should().Be(1, "link scanners open links");

		var form = new FormUrlEncodedContent(new Dictionary<string, string> { ["List-Unsubscribe"] = "One-Click" });
		var gone = await site.Client.PostAsync($"{Public}/unsubscribe?token={token}", form, Ct);
		(await gone.Content.ReadFromJsonAsync<NewsletterTokenResult>(Ct))!.Found.Should().BeTrue();
		(await site.DbAsync(db => db.NewsletterSubscribers.CountAsync(Ct))).Should().Be(0);
		var again = await site.Client.PostAsync($"{Public}/unsubscribe?token={token}", null, Ct);
		(await again.Content.ReadFromJsonAsync<NewsletterTokenResult>(Ct))!.Found.Should().BeFalse();
	}

	[Fact]
	public async Task Admin_EditsTestsAndSearches()
	{
		await using var site = await StartAsync();
		var id = await site.AddEmailAsync("One");
		(await site.RequestAsync(HttpMethod.Put, $"{Admin}/emails/{id}", EmailJson("Uno"))).StatusCode.Should().Be(HttpStatusCode.OK);
		(await site.RequestAsync(HttpMethod.Put, $"{Admin}/emails/{Guid.NewGuid()}", EmailJson("x"))).StatusCode.Should().Be(HttpStatusCode.NotFound);
		(await site.RequestAsync(HttpMethod.Post, $"{Admin}/emails", EmailJson(" "))).StatusCode.Should().Be(HttpStatusCode.BadRequest);
		(await site.RequestAsync(HttpMethod.Post, $"{Admin}/emails", new JsonObject { ["subject"] = "x", ["body"] = null }))
			.StatusCode.Should().Be(HttpStatusCode.BadRequest);
		(await site.RequestAsync(HttpMethod.Put, $"{Admin}/settings", new JsonObject { ["intervalDays"] = -1, ["postEmails"] = true }))
			.StatusCode.Should().Be(HttpStatusCode.BadRequest);
		await SaveSettingsAsync(site, 0.5, postEmails: false);

		var overview = (await (await site.RequestAsync(HttpMethod.Get, Admin)).Content.ReadFromJsonAsync<NewsletterOverview>(Ct))!;
		overview.Emails.Select(e => e.Subject).Should().Equal("Uno");
		overview.Settings.Should().Be(new NewsletterSettingsDto(0.5, false));

		(await site.RequestAsync(HttpMethod.Post, $"{Admin}/emails/{id}/test")).StatusCode.Should().Be(HttpStatusCode.OK);
		site.Mail.Messages.Single().Subject.Should().Be("[Test] Uno");

		await site.SignUpAsync("anna@test.com", "ben@test.com");
		var found = (await (await site.RequestAsync(HttpMethod.Get, $"{Admin}/subscribers?search=ANN"))
			.Content.ReadFromJsonAsync<NewsletterSubscriberPage>(Ct))!;
		found.Total.Should().Be(1);
		found.Items.Single().NextEmailId.Should().Be(id);
		(await site.RequestAsync(HttpMethod.Delete, $"{Admin}/subscribers/{found.Items[0].Id}")).StatusCode.Should().Be(HttpStatusCode.NoContent);
	}

	[Fact]
	public async Task Export_ListsEverySubscriber_WithoutFormulas()
	{
		await using var site = await StartAsync();
		await site.SignUpAsync("old@test.com", "=1+1@test.com", "refused@test.com", "new@müller.test");
		await site.DbAsync(async db =>
		{
			var day = new DateTimeOffset(2026, 5, 1, 12, 0, 0, TimeSpan.Zero);
			foreach (var (email, i) in new[] { "old@test.com", "=1+1@test.com", "refused@test.com", "new@müller.test" }.Select((e, i) => (e, i)))
				await db.NewsletterSubscribers.Where(s => s.Email == email).ExecuteUpdateAsync(set => set
					.SetProperty(s => s.CreatedAt, day.AddDays(i)).SetProperty(s => s.Lang, "en"), Ct);
			await db.NewsletterSubscribers.Where(s => s.Email == "old@test.com")
				.ExecuteUpdateAsync(set => set.SetProperty(s => s.ConfirmedAt, (DateTimeOffset?)null), Ct);
			return await db.NewsletterSubscribers.Where(s => s.Email == "refused@test.com")
				.ExecuteUpdateAsync(set => set.SetProperty(s => s.RejectedSince, day), Ct);
		});

		var response = await site.RequestAsync(HttpMethod.Get, $"{Admin}/subscribers/export", count: true);
		response.StatusCode.Should().Be(HttpStatusCode.OK);
		response.Content.Headers.ContentType!.MediaType.Should().Be("text/csv");
		site.Counter.Count.Should().Be(2, "account, list: " + site.Counter.Log);
		Encoding.UTF8.GetString(await response.Content.ReadAsByteArrayAsync(Ct)).Should().Be(string.Join("\r\n",
			"\uFEFFemail,language,signed_up,status",
			"new@müller.test,en,2026-05-04,active",
			"refused@test.com,en,2026-05-03,refused",
			"'=1+1@test.com,en,2026-05-02,active",
			"old@test.com,en,2026-05-01,unconfirmed",
			""));
	}

	[Fact]
	public async Task Budgets()
	{
		await using var site = await StartAsync();
		await site.AddEmailAsync("One");
		await site.RequestAsync(HttpMethod.Get, Admin);

		var signup = new JsonObject { ["email"] = "a@test.com" };
		await site.RequestAsync(HttpMethod.Post, $"{Public}/subscribe", signup, count: true);
		site.Counter.Count.Should().Be(1, site.Counter.Log);
		await site.RequestAsync(HttpMethod.Post, $"{Public}/subscribe", signup, count: true);
		site.Counter.Count.Should().Be(1, "a known address costs the same");
		await site.RequestAsync(HttpMethod.Get, Admin, count: true);
		site.Counter.Count.Should().Be(2, "account, count: " + site.Counter.Log);
		await site.RequestAsync(HttpMethod.Get, $"{Admin}/subscribers", count: true);
		site.Counter.Count.Should().Be(3, "account, count, page: " + site.Counter.Log);

		// site config + posts for the email come from PublicCache
		await site.Client.GetAsync("/api/public/state", Ct);
		await site.SignUpAsync([.. Enumerable.Range(0, 30).Select(i => $"r{i}@test.com")]);
		(await site.SendAsync(count: true)).Attempts.Should().Be(31);
		site.Counter.Count.Should().Be(3, "due, results, next due: " + site.Counter.Log);
		await site.SendAsync(count: true);
		site.Counter.Count.Should().Be(2, "nothing due: " + site.Counter.Log);

		foreach (var i in Enumerable.Range(0, 5))
			site.Mail.Refused[$"r{i}@test.com"] = 0;
		await site.DbAsync(db => db.NewsletterSubscribers.Where(s => s.Email.StartsWith("r")).ExecuteUpdateAsync(set => set
			.SetProperty(s => s.DueAt, DateTimeOffset.UtcNow).SetProperty(s => s.Received, Array.Empty<Guid>())
			.SetProperty(s => s.LastSeriesAt, (DateTimeOffset?)null)
			.SetProperty(s => s.RejectedSince, DateTimeOffset.UtcNow.AddDays(-4)), Ct));
		(await site.SendAsync(count: true)).Attempts.Should().Be(30);
		site.Counter.Count.Should().Be(4, "due, last sent (once for all refused), results, next due: " + site.Counter.Log);
	}

	[Fact]
	public async Task Worker_SendsRightAfterTheSignup()
	{
		await using var site = await StartAsync(worker: true);
		await site.AddEmailAsync("Welcome");
		await site.SignUpAsync("a@test.com");
		var deadline = DateTime.UtcNow.AddSeconds(10);
		while (site.Mail.Messages.Count == 0 && DateTime.UtcNow < deadline)
			await Task.Delay(25, Ct);
		site.SubjectsFor("a@test.com").Should().Equal("Welcome");
	}

	[Fact]
	public async Task Screens_ExistOnlyWithTheNewsletterOn()
	{
		PublicScreens.On(CmsConfig.Default).Should().BeEmpty();
		PublicScreens.On(CmsConfig.Default with { Newsletter = On.Newsletter }).Should().Equal(PublicScreens.Newsletter);
		await using var site = await StartAsync(ApiFactory.Cms);
		(await site.Client.GetAsync("/api/public/html/newsletter-unsubscribe", Ct)).StatusCode.Should().Be(HttpStatusCode.NotFound);
	}
}
