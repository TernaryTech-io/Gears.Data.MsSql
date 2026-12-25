using Microsoft.Extensions.Logging;

namespace Gears.Data.MsSql;

/// <summary>
/// Creates SQL Server data sources.
/// </summary>
public class MsSqlDataSourceFactory : EFCoreDataSourceFactory
{
    /// <summary>
    /// Initializes a new instance of the <see cref="MsSqlDataSourceFactory"/> class.
    /// </summary>
    /// <param name="sp">The service provider used to resolve dependencies.</param>
    /// <param name="options">The SQL Server provider options.</param>
    /// <param name="logFactory">The logger factory used to create loggers.</param>
    public MsSqlDataSourceFactory(IServiceProvider sp, MsSqlDataSourceOptions options, ILoggerFactory logFactory) : base(sp, options, logFactory)
    {
    }
}
