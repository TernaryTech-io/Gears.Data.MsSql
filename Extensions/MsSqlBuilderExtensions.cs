using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using System.Reflection;

namespace Gears.Data.MsSql;

/// <summary>
/// Registration helpers for the SQL Server provider. Each overload registers the data source,
/// provider, factory and builder for a record interface; they differ only in where the settings
/// come from (configured in code, an instance, or configuration).
/// </summary>
/// <remarks>
/// The <see cref="DbContextOptionsBuilder"/> is first configured by <see cref="ApplyDefaults"/>
/// (<c>UseSqlServer</c> with the settings' timeout, batch size and migrations assembly); the
/// optional provider action runs afterwards to add to or override it.
/// </remarks>
public static class MsSqlBuilderExtensions
{
    #region Configured in code
    /// <summary>Registers a SQL Server data source for <typeparamref name="TInterface"/>, configuring its settings in code.</summary>
    /// <typeparam name="TInterface">The record interface served by the data source.</typeparam>
    /// <param name="services">The service collection.</param>
    /// <param name="configureSettings">Configures the data source's settings.</param>
    /// <param name="configureProvider">Optionally adds to or overrides the <see cref="DbContextOptionsBuilder"/>.</param>
    /// <returns>The same service collection, for chaining.</returns>
    /// <exception cref="TernaryDataSettingsException">The settings have validation errors.</exception>
    public static IServiceCollection UseMsSqlDataSource<TInterface>(this IServiceCollection services,
        Action<DatabaseSettings> configureSettings, Action<DatabaseSettings, DbContextOptionsBuilder>? configureProvider = null)
        where TInterface : class, IRecord
        => services.UseMsSqlDataSource(typeof(TInterface), DependenctInjectionExtentions.CreateSettings(configureSettings), configureProvider);

    /// <inheritdoc cref="UseMsSqlDataSource{TInterface}(IServiceCollection, Action{DatabaseSettings}, Action{DatabaseSettings, DbContextOptionsBuilder}?)"/>
    public static IServiceCollection UseMsSqlDataSource<TInterface>(this IServiceCollection services,
        Action<DatabaseSettings> configureSettings, Action<DbContextOptionsBuilder> configureOptions)
        where TInterface : class, IRecord
        => services.UseMsSqlDataSource<TInterface>(configureSettings, DependenctInjectionExtentions.Adapt(configureOptions));

    /// <inheritdoc cref="UseMsSqlDataSource{TInterface}(IServiceCollection, Action{DatabaseSettings}, Action{DatabaseSettings, DbContextOptionsBuilder}?)"/>
    public static IServiceCollection UseMsSqlDataSource(this IServiceCollection services, Type interfaceType,
        Action<DatabaseSettings> configureSettings, Action<DatabaseSettings, DbContextOptionsBuilder>? configureProvider = null)
        => services.UseMsSqlDataSource(interfaceType, DependenctInjectionExtentions.CreateSettings(configureSettings), configureProvider);
    #endregion

    #region Settings instance
    /// <summary>Registers a SQL Server data source for <typeparamref name="TInterface"/> using existing settings.</summary>
    /// <typeparam name="TInterface">The record interface served by the data source.</typeparam>
    /// <param name="services">The service collection.</param>
    /// <param name="settings">The data source's settings.</param>
    /// <param name="configureProvider">Optionally adds to or overrides the <see cref="DbContextOptionsBuilder"/>.</param>
    /// <returns>The same service collection, for chaining.</returns>
    /// <exception cref="TernaryDataSettingsException">The settings have validation errors.</exception>
    public static IServiceCollection UseMsSqlDataSource<TInterface>(this IServiceCollection services,
        DatabaseSettings settings, Action<DatabaseSettings, DbContextOptionsBuilder>? configureProvider = null)
        where TInterface : class, IRecord
        => services.UseMsSqlDataSource(typeof(TInterface), settings, configureProvider);

    /// <inheritdoc cref="UseMsSqlDataSource{TInterface}(IServiceCollection, DatabaseSettings, Action{DatabaseSettings, DbContextOptionsBuilder}?)"/>
    public static IServiceCollection UseMsSqlDataSource<TInterface>(this IServiceCollection services,
        DatabaseSettings settings, Action<DbContextOptionsBuilder> configureOptions)
        where TInterface : class, IRecord
        => services.UseMsSqlDataSource(typeof(TInterface), settings, DependenctInjectionExtentions.Adapt(configureOptions));

    /// <inheritdoc cref="UseMsSqlDataSource{TInterface}(IServiceCollection, DatabaseSettings, Action{DatabaseSettings, DbContextOptionsBuilder}?)"/>
    public static IServiceCollection UseMsSqlDataSource(this IServiceCollection services, Type interfaceType,
        DatabaseSettings settings, Action<DatabaseSettings, DbContextOptionsBuilder>? configureProvider = null)
        => services.AddDataSource<MsSqlDataSourceOptions, DbContextOptionsBuilder>(
            interfaceType, DataSourceProvider.MsSql, settings, ApplyDefaults, configureProvider);
    #endregion

    #region Configuration
    /// <summary>
    /// Registers a SQL Server data source for <typeparamref name="TInterface"/> using the settings
    /// named <paramref name="name"/> in the <c>TernaryData:DataSources</c> configuration section.
    /// </summary>
    /// <typeparam name="TInterface">The record interface served by the data source.</typeparam>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">The configuration root (or the <c>TernaryData</c> section).</param>
    /// <param name="name">The data source's name under <c>DataSources</c>.</param>
    /// <param name="configureProvider">Optionally adds to or overrides the <see cref="DbContextOptionsBuilder"/>.</param>
    /// <returns>The same service collection, for chaining.</returns>
    /// <exception cref="KeyNotFoundException">No data source has that name.</exception>
    /// <exception cref="TernaryDataSettingsException">The settings have validation errors.</exception>
    public static IServiceCollection UseMsSqlDataSource<TInterface>(this IServiceCollection services,
        IConfiguration configuration, string name, Action<DatabaseSettings, DbContextOptionsBuilder>? configureProvider = null)
        where TInterface : class, IRecord
        => services.UseMsSqlDataSource(typeof(TInterface), DependenctInjectionExtentions.ReadSettings(configuration, name), configureProvider);

    /// <inheritdoc cref="UseMsSqlDataSource{TInterface}(IServiceCollection, IConfiguration, string, Action{DatabaseSettings, DbContextOptionsBuilder}?)"/>
    public static IServiceCollection UseMsSqlDataSource<TInterface>(this IServiceCollection services,
        IConfiguration configuration, string name, Action<DbContextOptionsBuilder> configureOptions)
        where TInterface : class, IRecord
        => services.UseMsSqlDataSource<TInterface>(configuration, name, DependenctInjectionExtentions.Adapt(configureOptions));

    /// <inheritdoc cref="UseMsSqlDataSource{TInterface}(IServiceCollection, IConfiguration, string, Action{DatabaseSettings, DbContextOptionsBuilder}?)"/>
    public static IServiceCollection UseMsSqlDataSource(this IServiceCollection services, Type interfaceType,
        IConfiguration configuration, string name, Action<DatabaseSettings, DbContextOptionsBuilder>? configureProvider = null)
        => services.UseMsSqlDataSource(interfaceType, DependenctInjectionExtentions.ReadSettings(configuration, name), configureProvider);
    #endregion

    /// <summary>
    /// Applies the settings to a <see cref="DbContextOptionsBuilder"/>: <c>UseSqlServer</c> with the
    /// connection string, command timeout, max batch size and migrations assembly.
    /// </summary>
    public static void ApplyDefaults(DatabaseSettings settings, DbContextOptionsBuilder options)
    {
        options.UseSqlServer(settings.ConnectionString, sql =>
        {
            sql.CommandTimeout(settings.ExecutionTimeout);
            sql.MaxBatchSize(settings.MaxBatchSize);
            if (!string.IsNullOrWhiteSpace(settings.Migrations.Assembly))
                sql.MigrationsAssembly(settings.Migrations.Assembly);
        });
    }

    /// <summary>
    /// Gets the property's <see cref="MsSqlIndexAttribute"/>, or <see langword="null"/> if it has
    /// none (including when it only has a plain <see cref="DbIndexAttribute"/>).
    /// </summary>
    public static MsSqlIndexAttribute? Index(this PropertyInfo _this)
        => _this.GetCustomAttribute<MsSqlIndexAttribute>();
}
