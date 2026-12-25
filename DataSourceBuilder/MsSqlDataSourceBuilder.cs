using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Gears.Data.MsSql;

/// <summary>
/// Creates, deletes and migrates the SQL Server database behind a data source.
/// </summary>
/// <typeparam name="TData">The SQL Server data source type.</typeparam>
[DataSourceProvider(DataSourceProvider.MsSql)]
public class MsSqlDataSourceBuilder<TData> : EFCoreDataSourceBuilder<TData>
        where TData : DbContext, IDatabaseSource
{
    /// <summary>
    /// Initializes a new instance of the <see cref="MsSqlDataSourceBuilder{TData}"/> class.
    /// </summary>
    /// <param name="logger">The logger used by the builder.</param>
    /// <param name="contextFactory">The factory used to open data source instances.</param>
    public MsSqlDataSourceBuilder(ILogger<MsSqlDataSourceBuilder<TData>> logger, MsSqlDataSourceFactory contextFactory)
        : base(logger, contextFactory)
    {
    }

}
