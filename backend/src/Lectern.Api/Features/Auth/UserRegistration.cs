using Lectern.Api.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Lectern.Api.Features.Auth;

public abstract record RegistrationResult
{
    public sealed record Created(AppUser User, bool IsAdmin) : RegistrationResult;

    public sealed record Closed : RegistrationResult;

    public sealed record Invalid(IEnumerable<IdentityError> Errors) : RegistrationResult;
}

/// <summary>
/// Creates accounts for both password sign-up and single sign-on. Registration is open for the first user (who
/// becomes admin) and afterwards only when <see cref="AuthOptions.RegistrationEnabled"/> is set.
/// </summary>
public sealed class UserRegistration(
    LecternDbContext db, UserManager<AppUser> users, RoleManager<IdentityRole<Guid>> roles, IOptions<AuthOptions> options)
{
    // One registration at a time, so two simultaneous first sign-ups can't both become admin
    // (Lectern runs as a single Api instance).
    private static readonly SemaphoreSlim RegistrationLock = new(1, 1);

    public async Task<bool> IsOpenAsync(CancellationToken cancellationToken) =>
        options.Value.RegistrationEnabled || !await users.Users.AnyAsync(cancellationToken);

    /// <summary>
    /// Creates the user, adds its credential (a password or an external login) and, for the first user, the admin
    /// role, all in one transaction.
    /// </summary>
    public async Task<RegistrationResult> RegisterAsync(
        string userName, Func<AppUser, Task<IdentityResult>> addCredential, CancellationToken cancellationToken)
    {
        await RegistrationLock.WaitAsync(cancellationToken);
        try
        {
            var isFirstUser = !await users.Users.AnyAsync(cancellationToken);
            if (!isFirstUser && !options.Value.RegistrationEnabled)
            {
                return new RegistrationResult.Closed();
            }

            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            var user = new AppUser { UserName = userName };
            var created = await users.CreateAsync(user);
            var credential = created.Succeeded ? await addCredential(user) : created;
            if (!credential.Succeeded)
            {
                return new RegistrationResult.Invalid(credential.Errors);
            }

            // Leaving without a commit rolls the whole registration back.
            if (isFirstUser && await MakeAdminAsync(user) is { Succeeded: false } adminResult)
            {
                return new RegistrationResult.Invalid(adminResult.Errors);
            }

            await transaction.CommitAsync(cancellationToken);
            return new RegistrationResult.Created(user, isFirstUser);
        }
        finally
        {
            RegistrationLock.Release();
        }
    }

    private async Task<IdentityResult> MakeAdminAsync(AppUser user)
    {
        if (!await roles.RoleExistsAsync(AuthSetup.AdminRole)
            && await roles.CreateAsync(new IdentityRole<Guid>(AuthSetup.AdminRole)) is { Succeeded: false } roleResult)
        {
            return roleResult;
        }

        return await users.AddToRoleAsync(user, AuthSetup.AdminRole);
    }
}
