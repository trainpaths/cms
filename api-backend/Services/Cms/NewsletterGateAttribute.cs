using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace api_backend.Services.Cms;

/// <summary>
/// 404 for every action of the controller unless the instance config enables the newsletter; a filter for the same
/// reason as <see cref="PublicAuthGateAttribute"/>.
/// </summary>
[AttributeUsage(AttributeTargets.Class)]
public sealed class NewsletterGateAttribute : Attribute, IResourceFilter
{
	public void OnResourceExecuting(ResourceExecutingContext context)
	{
		if (!context.HttpContext.RequestServices.GetRequiredService<CmsConfig>().Newsletter.Enabled)
			context.Result = new NotFoundResult();
	}

	public void OnResourceExecuted(ResourceExecutedContext context) { }
}
