using Microsoft.EntityFrameworkCore;

namespace SlineBook.Application.Common;

internal static class DbErrors
{
    /// <summary>PostgreSQL unique_violation (23505), read without referencing Npgsql from Application.</summary>
    public static bool IsUniqueViolation(DbUpdateException ex) =>
        ex.InnerException?.GetType().GetProperty("SqlState")?.GetValue(ex.InnerException) as string == "23505";
}
