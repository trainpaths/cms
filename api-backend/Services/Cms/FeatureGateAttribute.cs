using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace api_backend.Services.Cms;

/// <summary>
/// 404 for every action of the controller unless the instance config switches the feature on. A filter, not a removed
/// controller: the endpoints stay in the OpenAPI contract, which is generated without an instance config. [Authorize]
/// still runs first (middleware), so authenticated endpoints answer 401 to anonymous callers.
/// </summary>
[AttributeUsage(AttributeTargets.Class)]
public abstract class FeatureGateAttribute : Attribute, IResourceFilter
{
	protected abstract bool IsOn(CmsConfig cms);

	public void OnResourceExecuting(ResourceExecutingContext context)
	{
		if (!IsOn(context.HttpContext.RequestServices.GetRequiredService<CmsConfig>()))
			context.Result = new NotFoundResult();
	}

	public void OnResourceExecuted(ResourceExecutedContext context) { }
}

/// <summary>Customer accounts (<see cref="CmsConfig.PublicAuth"/>).</summary>
public sealed class PublicAuthGateAttribute : FeatureGateAttribute
{
	protected override bool IsOn(CmsConfig cms) => cms.PublicAuth;
}

/// <summary>The newsletter (<c>newsletter.enabled</c>).</summary>
public sealed class NewsletterGateAttribute : FeatureGateAttribute
{
	protected override bool IsOn(CmsConfig cms) => cms.Newsletter.Enabled;
}
