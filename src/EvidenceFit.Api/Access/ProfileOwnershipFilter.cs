using EvidenceFit.Infrastructure.Stores;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace EvidenceFit.Api.Access;

/// <summary>
/// Runs before every controller action: if the route has a <c>{userId}</c> (a profile id), the profile must exist
/// and belong to the caller (always the device's owner, <c>LocalOwner.Id</c>, since there are no accounts), or the
/// request ends with 404. Registered globally in EvidenceFitApp.cs, so an endpoint under
/// /api/profiles/{userId}/... gets a clean 404 for an unknown profile without its own check. Kept as the one
/// ownership check in case several owners ever share a data file again (for example, a future sync feature).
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
