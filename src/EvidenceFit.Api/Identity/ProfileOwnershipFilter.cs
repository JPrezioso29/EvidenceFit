using EvidenceFit.Infrastructure.Stores;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace EvidenceFit.Api.Identity;

/// <summary>
/// The one place that stops an account from reaching another account's data. Registered globally in
/// Program.cs, it runs before every controller action: if the route has a <c>{userId}</c> (a profile id), the
/// profile must exist and belong to the signed-in account, or the request ends with 404.
///
/// 404 rather than 403 on purpose: a 403 would confirm that someone else's profile id exists.
/// Because this is global, a new endpoint under /api/profiles/{userId}/... is protected without anyone
/// remembering to add a check.
/// </summary>
public sealed class ProfileOwnershipFilter(IProfileStore profiles) : IAsyncActionFilter
{
    public const string RouteKey = "userId";

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        if (context.RouteData.Values.TryGetValue(RouteKey, out var raw) && raw is string profileId)
        {
            var accountId = context.HttpContext.User.AccountId();
            var profile = accountId is null ? null : await profiles.GetAsync(profileId, context.HttpContext.RequestAborted);
            if (profile is null || profile.OwnerId != accountId)
            {
                context.Result = new NotFoundObjectResult(new ProblemDetails
                {
                    Status = StatusCodes.Status404NotFound,
                    Title = "Profile not found",
                });
                return;
            }
        }

        await next();
    }
}
