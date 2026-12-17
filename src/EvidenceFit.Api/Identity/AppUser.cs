using System.Security.Claims;
using EvidenceFit.Core.Evidence;

namespace EvidenceFit.Api.Identity;

/// <summary>
/// A sign-in account (MongoDB collection <c>users</c>). One account can own several training profiles
/// (<see cref="Core.Training.UserProfile.OwnerId"/>). ASP.NET Core Identity reads and writes this class through
/// <see cref="MongoUserStore"/>; application code never sets the password hash or security stamp directly.
/// </summary>
public sealed class AppUser
{
    public string Id { get; set; } = Ids.New();

    /// <summary>The sign-in name. Always equal to <see cref="Email"/>.</summary>
    public string UserName { get; set; } = "";
    public string NormalizedUserName { get; set; } = "";
    public string Email { get; set; } = "";
    public string NormalizedEmail { get; set; } = "";

    /// <summary>Always false: the app sends no email (no paid email service), so addresses are not confirmed.</summary>
    public bool EmailConfirmed { get; set; }

    /// <summary>PBKDF2 hash produced by Identity's password hasher. The password itself is never stored.</summary>
    public string? PasswordHash { get; set; }

    /// <summary>Changes whenever credentials change (for example a new password), which signs out other sessions.</summary>
    public string SecurityStamp { get; set; } = Guid.NewGuid().ToString("N");

    /// <summary>Optimistic concurrency: an update only succeeds if nobody else changed the account meanwhile.</summary>
    public string ConcurrencyStamp { get; set; } = Guid.NewGuid().ToString("N");

    /// <summary>Role names from <see cref="AppRoles"/>. Admin is granted from configuration; see <see cref="AdminRoleSync"/>.</summary>
    public List<string> Roles { get; set; } = [];

    // Lockout after repeated wrong passwords (limits are set in AuthSetup).
    public int AccessFailedCount { get; set; }
    public DateTime? LockoutEndUtc { get; set; }
    public bool LockoutEnabled { get; set; } = true;

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}

/// <summary>The roles the app knows. Only one so far.</summary>
public static class AppRoles
{
    /// <summary>Developer access: evidence management on the Developer page and /api/admin.</summary>
    public const string Admin = "Admin";

    public static readonly IReadOnlyList<string> All = [Admin];
}

public static class ClaimsPrincipalExtensions
{
    /// <summary>The signed-in account's id, or null when nobody is signed in.</summary>
    public static string? AccountId(this ClaimsPrincipal user) =>
        user.Identity?.IsAuthenticated == true ? user.FindFirstValue(ClaimTypes.NameIdentifier) : null;
}
