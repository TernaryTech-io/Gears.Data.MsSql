# Gears.Data.MsSql

Microsoft SQL Server provider for Gears.Framework, built on Entity Framework Core (`Microsoft.EntityFrameworkCore.SqlServer`).

## Usage

Derive a data source and a provider for your record interface:

```csharp
public class CustomerDb : MsSqlDataSource<CustomerDb, ICustomerRecord>
{
    public CustomerDb(DatabaseSettings settings, DbContextOptions options, ILogger logger)
        : base(settings, options, logger) { }
}

[DataSourceProvider(DataSourceProvider.MsSql)]
public class CustomerProvider : MsSqlDataSourceProvider<CustomerDb, ICustomerRecord>
{
    public CustomerProvider(ILogger<CustomerProvider> logger, MsSqlDataSourceFactory factory)
        : base(logger, factory) { }
}
```

Then register them:

```csharp
services.UseMsSqlDataSource<ICustomerRecord>(s => s
    .UseConnection("Server=.;Database=Shop;Integrated Security=True")
    .UseSchema("sales"));

// or from appsettings.json (TernaryData:DataSources:Customers):
services.UseMsSqlDataSource<ICustomerRecord>(configuration, "Customers");
```

`UseSqlServer` is applied for you with the settings' connection string, `ExecutionTimeout` (command timeout), `MaxBatchSize` and `Migrations.Assembly`. Pass a final `options => ...` argument to add logging, interceptors or other `DbContextOptionsBuilder` configuration. See the [Gears.Framework data guide](https://github.com/TernaryTech-io/Gears.Framework/blob/main/docs/gears-data.md) for every setting.

`ICustomerRecord` is your record interface (extending `IRecord`). Concrete record types implementing it are discovered and mapped automatically from the `Db*` attributes in Gears.Framework when `AutoConfigure` is on.

## Mapping

- `Id` is the primary key, stored as `varbinary(12)`. Other `Key` properties are stored the same way, and `Version` is stored as JSON.
- `[DbTable("Name", Schema = "sales")]` sets the table and schema. Without them, the table is the type name (with `Naming.TableCasing` applied) in `Settings.Schema`, or `dbo`.
- `[DbHasOne]` / `[DbHasMany]` become foreign-key (or many-to-many) relationships. `RelationType` picks `WithOne`/`WithMany`, and `RelatedProperty` names the inverse navigation. On net10.0, `[DbHasMany(StoreAsCollection = true)]` stores the collection inline instead.
- `[DbOwnsOne]` / `[DbOwnsMany]` are EF owned types, table-split into the owner's table.
- The `[DbVersion]` property is the SQL Server `rowversion`.

### Indexes

`[DbIndex]` creates single or composite (`GroupId`) indexes with `Unique`, `IsDecendng`, `Name` and `FilterSql`. Use `[MsSqlIndex]` instead for SQL Server options:

```csharp
[MsSqlIndex(Unique = true, FillFactor = 90, CreatedOnline = true, SortInTempDb = true)]
public string Email { get; set; }
```

`UseCompression` is applied by the script generator only.

## Building the database

`MsSqlDataSourceBuilder<TData>` creates and deletes the database, creates tables, and manages EF Core migrations (`CreateMigration`, `ApplyMigrations`, `ListMigrations`, `DeleteMigration`, `GenerateMigrationScript`). `CreateTables` creates only the tables that don't exist yet (with their schemas, indexes and foreign keys), so it's safe to call repeatedly and on a database another data source shares; `UpdateDatabase`/`UpdateTables` do the same, or apply migrations when they're enabled. `DeleteTables` drops only this data source's tables. `DeleteSchema` drops this data source's tables, then each schema they used that is now empty, except `dbo` and any listed in `Protection.ProtectedSchemas`. With `Mode = ExistingDatabase`, nothing is ever dropped.

For early development, `MsSqlScriptGenerator.SqlTableGenerator` generates CREATE and ALTER TABLE scripts straight from the attributes. `GenerateCreateOrAlterScript<T>(connection)` inspects the live table and emits whichever is needed.

## Part of Gears.Framework

This library is one piece of [Gears.Framework](https://github.com/TernaryTech-io/Gears.Framework), a framework that simplifies working with data from multiple sources (files, databases and APIs) behind one CRUD-style API (`Fetch`, `Insert`, `Update`, `Upsert`, `Delete`, `AsQueryable`) with attribute-driven auto-configuration.

Targets `net10.0`. Early and actively evolving; APIs may change.

## License

See [LICENSE](https://github.com/TernaryTech-io/Gears.Data.MsSql/blob/main/LICENSE).
