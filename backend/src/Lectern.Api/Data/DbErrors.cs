using Microsoft.EntityFrameworkCore;
using MySqlConnector;

namespace Lectern.Api.Data;

public static class DbErrors
{
    /// <summary>A unique index or primary key refused the write, usually because a concurrent request got there first.</summary>
    public static bool IsDuplicateKey(DbUpdateException error) =>
        error.InnerException is MySqlException { ErrorCode: MySqlErrorCode.DuplicateKeyEntry };
}
