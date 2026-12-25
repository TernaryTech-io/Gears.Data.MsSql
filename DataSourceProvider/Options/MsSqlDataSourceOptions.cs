using Microsoft.EntityFrameworkCore;

namespace Gears.Data.MsSql;

/// <summary>
/// SQL Server provider options: database settings plus the action that configures the
/// <see cref="DbContextOptionsBuilder"/> (e.g. calling <c>UseSqlServer</c>).
/// </summary>
public class MsSqlDataSourceOptions : EntityFrameworkProviderOptions<DbContextOptionsBuilder>
{
}
