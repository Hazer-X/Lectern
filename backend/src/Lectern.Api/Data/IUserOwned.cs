namespace Lectern.Api.Data;

/// <summary>
/// Marks an entity that belongs to one user. Every such entity gets the user-isolation query filter
/// (see <see cref="LecternDbContext"/>), so queries only ever see the current user's rows.
/// </summary>
public interface IUserOwned
{
    Guid UserId { get; }
}
