using api_backend.Services.Cms;

namespace api_backend.Services.Rendering;

/// <summary>
/// Customer screens of the public site (auth flows + account pages under <c>user/</c>): rendered by the public app like
/// pages, but kept in memory (<see cref="RenderStatus.Screens"/>) and only with <c>publicAuth</c>; plus the newsletter's. Paths without the
/// leading slash = the <c>slug</c> of their <see cref="RenderState"/>. Mirrors <c>SCREENS</c> in
/// <c>frontend/src/public/screens/index.ts</c> and <c>frontend/server/screens.js</c>.
/// </summary>
public static class PublicScreens
{
	public static readonly IReadOnlyList<string> All =
	[
		"login", "register", "forgot-password", "reset-password", "verify-email", "user/profile", "user/password",
	];

	/// <summary>Links in newsletter emails lead here; only with the newsletter on.</summary>
	public static readonly IReadOnlyList<string> Newsletter = ["newsletter-confirm", "newsletter-unsubscribe"];

	public static bool Contains(string path) => All.Contains(path) || Newsletter.Contains(path);

	/// <summary>The screens this site has.</summary>
	public static IEnumerable<string> On(CmsConfig cms) =>
		[.. cms.PublicAuth ? All : [], .. cms.Newsletter.Enabled ? Newsletter : []];
}
