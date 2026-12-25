using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Gears.Data.MsSql;

/// <summary>
/// The base data source provider for SQL Server data sources.
/// </summary>
/// <typeparam name="TData">The SQL Server data source type operations are delegated to.</typeparam>
/// <typeparam name="TRecord">The record interface (or base type) served by this provider.</typeparam>
[DataSourceProvider(DataSourceProvider.MsSql)]
public abstract class MsSqlDataSourceProvider<TData, TRecord> : DataSourceProvider<TData, TRecord, Key>
    where TRecord : IRecord
    where TData : DbContext, IDatabaseSource<TRecord, Key>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="MsSqlDataSourceProvider{TData, TRecord}"/> class.
    /// </summary>
    /// <param name="logger">The logger used by the provider.</param>
    /// <param name="contextFactory">The factory used to open data source instances.</param>
    public MsSqlDataSourceProvider(ILogger logger, MsSqlDataSourceFactory contextFactory) : base(logger, contextFactory)
    {
    }
    public override IFileStore OpenFileStore()
    {
        return ProviderFactory.OpenFileStore(typeof(MsSqlFileStore));
    }
}
