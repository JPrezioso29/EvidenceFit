using EvidenceFit.Infrastructure.Mongo;
using Microsoft.AspNetCore.Identity;
using MongoDB.Driver;

namespace EvidenceFit.Api.Identity;

/// <summary>
/// Stores ASP.NET Core Identity accounts in MongoDB. Identity ships with an Entity Framework store only, so this
/// class implements the store interfaces it needs. It is deliberately dumb: every method reads or writes one
/// field, and all security logic (hashing, lockout counting, validation) stays inside Identity's UserManager
/// and SignInManager, which are well tested.
/// </summary>
public sealed class MongoUserStore(MongoContext db, IdentityErrorDescriber errors) :
    IUserPasswordStore<AppUser>,
    IUserEmailStore<AppUser>,
    IUserSecurityStampStore<AppUser>,
    IUserLockoutStore<AppUser>,
    IUserRoleStore<AppUser>
{
    public const string CollectionName = "users";

    private IMongoCollection<AppUser> Users => db.Database.GetCollection<AppUser>(CollectionName);

    /// <summary>Unique indexes are the last line of defense against two accounts with the same email.</summary>
    public static async Task EnsureIndexesAsync(MongoContext db, CancellationToken ct)
    {
        var users = db.Database.GetCollection<AppUser>(CollectionName);
        await users.Indexes.CreateManyAsync(
        [
            new CreateIndexModel<AppUser>(Builders<AppUser>.IndexKeys.Ascending(u => u.NormalizedUserName),
                new CreateIndexOptions { Unique = true, Name = "normalizedUserName_unique" }),
            new CreateIndexModel<AppUser>(Builders<AppUser>.IndexKeys.Ascending(u => u.NormalizedEmail),
                new CreateIndexOptions { Unique = true, Name = "normalizedEmail_unique" }),
        ], ct);
    }

    // ----- IUserStore -----

    public async Task<IdentityResult> CreateAsync(AppUser user, CancellationToken ct)
    {
        try
        {
            await Users.InsertOneAsync(user, cancellationToken: ct);
            return IdentityResult.Success;
        }
        catch (MongoWriteException e) when (e.WriteError.Category == ServerErrorCategory.DuplicateKey)
        {
            return IdentityResult.Failed(errors.DuplicateEmail(user.Email));
        }
    }

    public async Task<IdentityResult> UpdateAsync(AppUser user, CancellationToken ct)
    {
        var expected = user.ConcurrencyStamp;
        user.ConcurrencyStamp = Guid.NewGuid().ToString("N");
        var result = await Users.ReplaceOneAsync(u => u.Id == user.Id && u.ConcurrencyStamp == expected, user, cancellationToken: ct);
        return result.MatchedCount == 1 ? IdentityResult.Success : IdentityResult.Failed(errors.ConcurrencyFailure());
    }

    public async Task<IdentityResult> DeleteAsync(AppUser user, CancellationToken ct)
    {
        await Users.DeleteOneAsync(u => u.Id == user.Id, ct);
        return IdentityResult.Success;
    }

    public async Task<AppUser?> FindByIdAsync(string userId, CancellationToken ct) =>
        await Users.Find(u => u.Id == userId).FirstOrDefaultAsync(ct);

    public async Task<AppUser?> FindByNameAsync(string normalizedUserName, CancellationToken ct) =>
        await Users.Find(u => u.NormalizedUserName == normalizedUserName).FirstOrDefaultAsync(ct);

    public Task<string> GetUserIdAsync(AppUser user, CancellationToken ct) => Task.FromResult(user.Id);
    public Task<string?> GetUserNameAsync(AppUser user, CancellationToken ct) => Task.FromResult<string?>(user.UserName);
    public Task SetUserNameAsync(AppUser user, string? userName, CancellationToken ct) { user.UserName = userName ?? ""; return Task.CompletedTask; }
    public Task<string?> GetNormalizedUserNameAsync(AppUser user, CancellationToken ct) => Task.FromResult<string?>(user.NormalizedUserName);
    public Task SetNormalizedUserNameAsync(AppUser user, string? name, CancellationToken ct) { user.NormalizedUserName = name ?? ""; return Task.CompletedTask; }

    // ----- IUserPasswordStore -----

    public Task SetPasswordHashAsync(AppUser user, string? hash, CancellationToken ct) { user.PasswordHash = hash; return Task.CompletedTask; }
    public Task<string?> GetPasswordHashAsync(AppUser user, CancellationToken ct) => Task.FromResult(user.PasswordHash);
    public Task<bool> HasPasswordAsync(AppUser user, CancellationToken ct) => Task.FromResult(user.PasswordHash is not null);

    // ----- IUserEmailStore -----

    public Task SetEmailAsync(AppUser user, string? email, CancellationToken ct) { user.Email = email ?? ""; return Task.CompletedTask; }
    public Task<string?> GetEmailAsync(AppUser user, CancellationToken ct) => Task.FromResult<string?>(user.Email);
    public Task<bool> GetEmailConfirmedAsync(AppUser user, CancellationToken ct) => Task.FromResult(user.EmailConfirmed);
    public Task SetEmailConfirmedAsync(AppUser user, bool confirmed, CancellationToken ct) { user.EmailConfirmed = confirmed; return Task.CompletedTask; }

    public async Task<AppUser?> FindByEmailAsync(string normalizedEmail, CancellationToken ct) =>
        await Users.Find(u => u.NormalizedEmail == normalizedEmail).FirstOrDefaultAsync(ct);

    public Task<string?> GetNormalizedEmailAsync(AppUser user, CancellationToken ct) => Task.FromResult<string?>(user.NormalizedEmail);
    public Task SetNormalizedEmailAsync(AppUser user, string? email, CancellationToken ct) { user.NormalizedEmail = email ?? ""; return Task.CompletedTask; }

    // ----- IUserSecurityStampStore -----

    public Task SetSecurityStampAsync(AppUser user, string stamp, CancellationToken ct) { user.SecurityStamp = stamp; return Task.CompletedTask; }
    public Task<string?> GetSecurityStampAsync(AppUser user, CancellationToken ct) => Task.FromResult<string?>(user.SecurityStamp);

    // ----- IUserLockoutStore -----

    public Task<DateTimeOffset?> GetLockoutEndDateAsync(AppUser user, CancellationToken ct) =>
        Task.FromResult(user.LockoutEndUtc is { } end ? new DateTimeOffset(DateTime.SpecifyKind(end, DateTimeKind.Utc)) : (DateTimeOffset?)null);

    public Task SetLockoutEndDateAsync(AppUser user, DateTimeOffset? end, CancellationToken ct) { user.LockoutEndUtc = end?.UtcDateTime; return Task.CompletedTask; }
    public Task<int> IncrementAccessFailedCountAsync(AppUser user, CancellationToken ct) => Task.FromResult(++user.AccessFailedCount);
    public Task ResetAccessFailedCountAsync(AppUser user, CancellationToken ct) { user.AccessFailedCount = 0; return Task.CompletedTask; }
    public Task<int> GetAccessFailedCountAsync(AppUser user, CancellationToken ct) => Task.FromResult(user.AccessFailedCount);
    public Task<bool> GetLockoutEnabledAsync(AppUser user, CancellationToken ct) => Task.FromResult(user.LockoutEnabled);
    public Task SetLockoutEnabledAsync(AppUser user, bool enabled, CancellationToken ct) { user.LockoutEnabled = enabled; return Task.CompletedTask; }

    // ----- IUserRoleStore -----
    // Identity passes NORMALIZED role names ("ADMIN") here; the account stores the canonical name ("Admin").

    private static string Canonical(string normalizedRole) =>
        AppRoles.All.FirstOrDefault(r => string.Equals(r, normalizedRole, StringComparison.OrdinalIgnoreCase))
        ?? throw new InvalidOperationException($"Unknown role '{normalizedRole}'. Add it to AppRoles first.");

    public Task AddToRoleAsync(AppUser user, string roleName, CancellationToken ct)
    {
        var role = Canonical(roleName);
        if (!user.Roles.Contains(role)) user.Roles.Add(role);
        return Task.CompletedTask;
    }

    public Task RemoveFromRoleAsync(AppUser user, string roleName, CancellationToken ct)
    {
        user.Roles.Remove(Canonical(roleName));
        return Task.CompletedTask;
    }

    public Task<IList<string>> GetRolesAsync(AppUser user, CancellationToken ct) => Task.FromResult<IList<string>>(user.Roles.ToList());

    public Task<bool> IsInRoleAsync(AppUser user, string roleName, CancellationToken ct) =>
        Task.FromResult(user.Roles.Contains(Canonical(roleName)));

    public async Task<IList<AppUser>> GetUsersInRoleAsync(string roleName, CancellationToken ct)
    {
        var role = Canonical(roleName);
        return await Users.Find(u => u.Roles.Contains(role)).ToListAsync(ct);
    }

    public void Dispose() { }
}
