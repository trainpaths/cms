using Microsoft.EntityFrameworkCore;
using api_backend.Models.Auth;
using api_backend.Models.Auth.JWT;
using api_backend.Models.Backup;
using api_backend.Models.Dto;
using api_backend.Models.Media;
using api_backend.Models.Menus;
using api_backend.Models.Newsletter;
using api_backend.Models.Pages;
using api_backend.Models.Rendering;
using api_backend.Models.Site;
using api_backend.Services.Pages;
using System.Text.Json;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace api_backend;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
	public DbSet<Customer> Customers => Set<Customer>();
	public DbSet<Staff> Staff => Set<Staff>();
	public DbSet<Role> Roles => Set<Role>();
	public DbSet<StaffRole> StaffRoles => Set<StaffRole>();
	public DbSet<StaffRecoveryCode> StaffRecoveryCodes => Set<StaffRecoveryCode>();
	public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
	public DbSet<VerificationToken> VerificationTokens => Set<VerificationToken>();
	public DbSet<Page> Pages => Set<Page>();
	public DbSet<MediaAsset> MediaAssets => Set<MediaAsset>();
	public DbSet<SiteConfig> SiteConfig => Set<SiteConfig>();
	public DbSet<Tag> Tags => Set<Tag>();
	public DbSet<PageTag> PageTags => Set<PageTag>();
	public DbSet<Menu> Menus => Set<Menu>();
	public DbSet<RenderedPage> RenderedPages => Set<RenderedPage>();
	public DbSet<BackupSettings> BackupSettings => Set<BackupSettings>();
	public DbSet<NewsletterEmail> NewsletterEmails => Set<NewsletterEmail>();
	public DbSet<NewsletterSubscriber> NewsletterSubscribers => Set<NewsletterSubscriber>();
	public DbSet<NewsletterSettings> NewsletterSettings => Set<NewsletterSettings>();

	protected override void OnModelCreating(ModelBuilder b)
	{
		base.OnModelCreating(b);

		b.Entity<Customer>(e =>
		{
			e.ToTable("customers");
			e.HasKey(x => x.Id);
			e.HasIndex(x => x.Email).IsUnique();
			e.Property(x => x.Email).HasMaxLength(256).IsRequired();
			e.Property(x => x.PasswordHash).IsRequired();
			e.Property(x => x.DisplayName).HasMaxLength(128);
		});

		b.Entity<Staff>(e =>
		{
			e.ToTable("staff");
			e.HasKey(x => x.Id);
			e.HasIndex(x => x.Email).IsUnique();
			e.Property(x => x.Email).HasMaxLength(256).IsRequired();
			e.Property(x => x.PasswordHash).IsRequired();
			e.Property(x => x.DisplayName).HasMaxLength(128);
			e.Property(x => x.OrganizationId).HasMaxLength(128);
			e.HasIndex(x => x.OrganizationId);
		});

		b.Entity<Role>(e =>
		{
			e.ToTable("roles");
			e.HasKey(x => x.Id);
			e.HasIndex(x => x.Name).IsUnique();
			e.Property(x => x.Name).HasMaxLength(64).IsRequired();
			e.Property(x => x.Description).HasMaxLength(256);
		});

		b.Entity<StaffRole>(e =>
		{
			e.ToTable("staff" +
				"_roles");
			e.HasKey(x => new { x.StaffId, x.RoleId });
			e.HasOne(x => x.Staff)
				.WithMany(s => s.StaffRoles)
				.HasForeignKey(x => x.StaffId)
				.OnDelete(DeleteBehavior.Cascade);
			e.HasOne(x => x.Role)
				.WithMany(r => r.StaffRoles)
				.HasForeignKey(x => x.RoleId)
				.OnDelete(DeleteBehavior.Cascade);
		});

		b.Entity<StaffRecoveryCode>(e =>
		{
			e.ToTable("staff_recovery_codes");
			e.HasKey(x => x.Id);
			e.Property(x => x.CodeHash).HasMaxLength(64).IsRequired();
			e.HasOne(x => x.Staff).WithMany(s => s.RecoveryCodes).HasForeignKey(x => x.StaffId).OnDelete(DeleteBehavior.Cascade);
		});

		b.Entity<RefreshToken>(e =>
		{
			e.ToTable("refresh_tokens", t =>
				t.HasCheckConstraint(
					"ck_refresh_token_single_owner",
					"(\"CustomerId\" IS NOT NULL AND \"StaffId\" IS NULL) OR " +
					"(\"CustomerId\" IS NULL AND \"StaffId\" IS NOT NULL)"));
			e.HasKey(x => x.Id);
			e.HasIndex(x => x.TokenHash).IsUnique();
			e.Property(x => x.TokenHash).IsRequired();
			e.Ignore(x => x.IsActive);
			
			e.HasIndex(x => x.ExpiresAt); 

			e.HasOne(x => x.Customer)
				.WithMany(c => c.RefreshTokens)
				.HasForeignKey(x => x.CustomerId)
				.OnDelete(DeleteBehavior.Cascade);

			e.HasOne(x => x.Staff)
				.WithMany(s => s.RefreshTokens)
				.HasForeignKey(x => x.StaffId)
				.OnDelete(DeleteBehavior.Cascade);
		});

		b.Entity<VerificationToken>(e =>
		{
			e.ToTable("verification_tokens", t =>
				t.HasCheckConstraint(
					"ck_verification_token_single_owner",
					"(\"CustomerId\" IS NOT NULL AND \"StaffId\" IS NULL) OR " +
					"(\"CustomerId\" IS NULL AND \"StaffId\" IS NOT NULL)"));
			e.HasKey(x => x.Id);
			e.HasIndex(x => x.TokenHash).IsUnique();
			e.Property(x => x.TokenHash).IsRequired();
			e.Ignore(x => x.IsActive);
			
			e.HasIndex(x => x.ExpiresAt);

			e.HasOne(x => x.Customer)
				.WithMany(c => c.VerificationTokens)
				.HasForeignKey(x => x.CustomerId)
				.OnDelete(DeleteBehavior.Cascade);

			e.HasOne(x => x.Staff)
				.WithMany()
				.HasForeignKey(x => x.StaffId)
				.OnDelete(DeleteBehavior.Cascade);
		});

		b.Entity<Page>(e =>
		{
			e.ToTable("pages");
			e.HasKey(x => x.Id);
			e.Property(x => x.Title).HasMaxLength(200).IsRequired();
			e.Property(x => x.Slug).HasMaxLength(100).IsRequired();
			e.HasIndex(x => x.Slug).IsUnique();
			e.Property(x => x.MetaTitle).HasMaxLength(PageTexts.MaxMetaTitleLength).IsRequired().HasDefaultValue("");
			e.Property(x => x.MetaDescription).HasMaxLength(PageTexts.MaxMetaDescriptionLength).IsRequired()
				.HasDefaultValue("");
			e.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
			e.HasIndex(x => x.Status);
			// post lists: published posts newest first
			e.Property(x => x.Kind).HasConversion<string>().HasMaxLength(16).HasDefaultValue(PageKind.Page);
			e.HasIndex(x => new { x.Kind, x.Status, x.PublishedAt });

			// Stored as jsonb through a value converter (JsonColumn below) instead of Npgsql dynamic JSON,
			// so the InMemory test provider still works.
			e.Property(x => x.Blocks).HasJson().IsRequired();
			e.Property(x => x.Translations).HasJson().IsRequired()
				.HasDefaultValueSql("'{}'::jsonb");

			// published snapshot (null title/blocks = never published)
			e.Property(x => x.PublishedTitle).HasMaxLength(200);
			e.Property(x => x.PublishedMetaTitle).HasMaxLength(PageTexts.MaxMetaTitleLength).IsRequired()
				.HasDefaultValue("");
			e.Property(x => x.PublishedMetaDescription).HasMaxLength(PageTexts.MaxMetaDescriptionLength).IsRequired()
				.HasDefaultValue("");
			e.Property(x => x.PublishedBlocks).HasNullableJson();
			e.Property(x => x.PublishedTranslations).HasJson().IsRequired()
				.HasDefaultValueSql("'{}'::jsonb");
			e.Property(x => x.PublishedExcerpts).HasNullableJson();
			e.Property(x => x.ExternalUrl).HasMaxLength(ExternalLinks.MaxLength);
			e.Property(x => x.PublishedExternalUrl).HasMaxLength(ExternalLinks.MaxLength);
			// instance page fields: working copy + snapshot
			e.Property(x => x.Fields).HasJson().IsRequired().HasDefaultValueSql("'{}'::jsonb");
			e.Property(x => x.PublishedFields).HasJson().IsRequired().HasDefaultValueSql("'{}'::jsonb");

			e.HasOne(x => x.CreatedBy)
				.WithMany()
				.HasForeignKey(x => x.CreatedById)
				.OnDelete(DeleteBehavior.SetNull);
			e.HasOne(x => x.UpdatedBy)
				.WithMany()
				.HasForeignKey(x => x.UpdatedById)
				.OnDelete(DeleteBehavior.SetNull);
		});

		b.Entity<Tag>(e =>
		{
			e.ToTable("tags");
			e.HasKey(x => x.Id);
			e.Property(x => x.Name).HasMaxLength(TagLimits.MaxLength).IsRequired();
			e.HasIndex(x => x.Name).IsUnique();
		});

		b.Entity<PageTag>(e =>
		{
			e.ToTable("page_tags");
			e.HasKey(x => new { x.PageId, x.TagId });
			e.HasIndex(x => x.TagId);
			e.HasOne(x => x.Page).WithMany(p => p.PageTags).HasForeignKey(x => x.PageId).OnDelete(DeleteBehavior.Cascade);
			e.HasOne(x => x.Tag).WithMany(t => t.PageTags).HasForeignKey(x => x.TagId).OnDelete(DeleteBehavior.Cascade);
		});

		b.Entity<Menu>(e =>
		{
			e.ToTable("menus");
			e.HasKey(x => x.Id);
			e.Property(x => x.Handle).HasMaxLength(MenuLimits.MaxHandleLength).IsRequired();
			e.HasIndex(x => x.Handle).IsUnique();
			e.Property(x => x.Items).HasJson().IsRequired();
			e.HasOne(x => x.UpdatedBy).WithMany().HasForeignKey(x => x.UpdatedById).OnDelete(DeleteBehavior.SetNull);
		});

		b.Entity<MediaAsset>(e =>
		{
			e.ToTable("media_assets");
			e.HasKey(x => x.Id);
			e.Property(x => x.StorageKey).HasMaxLength(64).IsRequired();
			e.HasIndex(x => x.StorageKey).IsUnique();
			e.Property(x => x.FileName).HasMaxLength(255).IsRequired();
			e.Property(x => x.ContentType).HasMaxLength(64).IsRequired();
			e.Property(x => x.Alt).HasMaxLength(MediaLimits.MaxAltLength).IsRequired();
			// rows from before the columns existed: no variants, version 0 = still to do
			e.PrimitiveCollection(x => x.VariantWidths).HasDefaultValueSql("'{}'").IsRequired();
			e.Property(x => x.VariantsVersion).HasDefaultValue(0);
			e.HasIndex(x => x.CreatedAt);
			e.HasOne(x => x.CreatedBy)
				.WithMany()
				.HasForeignKey(x => x.CreatedById)
				.OnDelete(DeleteBehavior.SetNull);
		});

		b.Entity<SiteConfig>(e =>
		{
			e.ToTable("site_config");
			e.HasKey(x => x.Id);
			e.Property(x => x.Id).ValueGeneratedNever();
			e.Property(x => x.Values).HasJson().IsRequired();
			// deleting the media just clears the slot
			e.HasOne(x => x.Logo).WithMany().HasForeignKey(x => x.LogoMediaId).OnDelete(DeleteBehavior.SetNull);
			e.HasOne(x => x.ShareImage).WithMany().HasForeignKey(x => x.ShareImageMediaId).OnDelete(DeleteBehavior.SetNull);
			e.HasOne(x => x.Icon).WithMany().HasForeignKey(x => x.IconMediaId).OnDelete(DeleteBehavior.SetNull);
			e.HasOne(x => x.UpdatedBy).WithMany().HasForeignKey(x => x.UpdatedById).OnDelete(DeleteBehavior.SetNull);
		});

		b.Entity<RenderedPage>(e =>
		{
			e.ToTable("rendered_pages");
			e.HasKey(x => new { x.PageId, x.Lang });
			e.Property(x => x.Lang).HasMaxLength(3);
			e.Property(x => x.Html).IsRequired();
			e.Property(x => x.Title).HasMaxLength(200).IsRequired();
			e.Property(x => x.Slug).HasMaxLength(100).IsRequired();
			e.Property(x => x.RendererVersion).HasMaxLength(64).IsRequired();
			e.HasOne(x => x.Page).WithMany().HasForeignKey(x => x.PageId).OnDelete(DeleteBehavior.Cascade);
		});

		b.Entity<BackupSettings>(e =>
		{
			e.ToTable(BackupTables.Settings);
			e.HasKey(x => x.Id);
			e.Property(x => x.Id).ValueGeneratedNever();
			e.Property(x => x.Interval).HasConversion<string>().HasMaxLength(16);
			e.Property(x => x.Weekday).HasConversion<string>().HasMaxLength(16);
			e.Property(x => x.LastError).HasMaxLength(2000);
		});

		// raw SQL in Services/Newsletter/NewsletterSql.cs names these tables and columns
		b.Entity<NewsletterEmail>(e =>
		{
			e.ToTable("newsletter_emails");
			e.HasKey(x => x.Id);
			e.Property(x => x.Subject).HasMaxLength(NewsletterLimits.MaxSubjectLength).IsRequired();
			e.Property(x => x.Body).HasNullableJson().IsRequired();
		});

		b.Entity<NewsletterSubscriber>(e =>
		{
			e.ToTable("newsletter_subscribers");
			e.HasKey(x => x.Id);
			e.Property(x => x.Email).HasMaxLength(NewsletterLimits.MaxEmailLength).IsRequired();
			e.HasIndex(x => x.Email).IsUnique();
			e.Property(x => x.Token).HasMaxLength(NewsletterLimits.MaxTokenLength).IsRequired();
			e.HasIndex(x => x.Token).IsUnique();
			e.Property(x => x.Lang).HasMaxLength(3).IsRequired();
			e.PrimitiveCollection(x => x.Received).HasDefaultValueSql("'{}'").IsRequired();
			e.PrimitiveCollection(x => x.PendingPosts).HasDefaultValueSql("'{}'").IsRequired();
			// the worker's only question: who is due
			e.HasIndex(x => x.DueAt);
			// admin list, newest first
			e.HasIndex(x => x.CreatedAt);
		});

		b.Entity<NewsletterSettings>(e =>
		{
			e.ToTable("newsletter_settings");
			e.HasKey(x => x.Id);
			e.Property(x => x.Id).ValueGeneratedNever();
		});

		// Stable GUIDs → deterministic migrations.
		var superAdminId = Guid.Parse("11111111-1111-1111-1111-111111111111");
		var staffId = Guid.Parse("22222222-2222-2222-2222-222222222222");
		b.Entity<Role>().HasData(
			new Role { Id = superAdminId, Name = "super_admin", Description = "Full administrative access." },
			new Role { Id = staffId, Name = "staff", Description = "Default staff member." }
		);
	}
}

/// <summary>
/// jsonb columns (block trees, translations, menu items, site config): System.Text.Json, camelCase like the API and the
/// frontend's shapes. Change tracking compares and snapshots the values by their JSON.
/// </summary>
file static class JsonColumn
{
	private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

	/// <summary>Required value; a stored JSON <c>null</c> reads as an empty one.</summary>
	public static PropertyBuilder<T> HasJson<T>(this PropertyBuilder<T> property) where T : class, new() =>
		property.HasColumnType("jsonb").HasConversion(v => ToJson(v), v => FromJson<T>(v) ?? new T(), Comparer<T>());

	/// <summary>Nullable value (<c>null</c> column = none).</summary>
	public static PropertyBuilder<T?> HasNullableJson<T>(this PropertyBuilder<T?> property) where T : class =>
		property.HasColumnType("jsonb").HasConversion(v => ToJson(v), v => FromJson<T>(v), Comparer<T?>());

	private static string ToJson<T>(T value) => JsonSerializer.Serialize(value, Json);

	private static T? FromJson<T>(string json) where T : class => JsonSerializer.Deserialize<T>(json, Json);

	private static ValueComparer<T> Comparer<T>() => new(
		(a, b) => ToJson(a) == ToJson(b),
		v => ToJson(v).GetHashCode(),
		v => JsonSerializer.Deserialize<T>(ToJson(v), Json)!);
}
