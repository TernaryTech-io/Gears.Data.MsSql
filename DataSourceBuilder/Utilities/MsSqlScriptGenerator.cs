using System.ComponentModel.DataAnnotations;
using System.Data;
using System.Data.Common;
using System.Reflection;
using System.Text;
using Gears.Data.Conversion.Extensions;

namespace Gears.Data.MsSql.DataSourceBuilder;

/// <summary>
/// Generates SQL Server CREATE/ALTER TABLE and index scripts from a record's <c>Db*</c>
/// attributes, as a lightweight alternative to EF Core migrations during early development.
/// The schema defaults to <c>dbo</c>; <see cref="MsSqlIndexAttribute"/> options are applied to
/// indexes. Relationships and owned types are not emitted.
/// </summary>
public class MsSqlScriptGenerator
{
    private const string DefaultSchema = "dbo";

    /// <summary>
    /// The table and index script generators.
    /// </summary>
    public static class SqlTableGenerator
    {
        /// <summary>
        /// Generates a comprehensive CREATE TABLE script with indexes, driven entirely by
        /// this record type's Db* attributes.
        /// </summary>
        public static string GenerateCompleteScript<T>(SqlGenerationOptions? options = null)
            where T : class, IRecord
        {
            options ??= new SqlGenerationOptions();

            var sql = new StringBuilder();
            sql.AppendLine(GenerateCreateTableScript<T>(options));

            if (options.GenerateIndexes)
            {
                foreach (var indexScript in GenerateIndexScripts<T>(options))
                {
                    sql.AppendLine();
                    sql.AppendLine(indexScript);
                }
            }

            return sql.ToString();
        }

        /// <summary>
        /// Inspects the live database via <paramref name="connection"/> and generates either a
        /// CREATE TABLE script (table does not exist yet) or an ALTER TABLE script (table
        /// exists and needs to catch up to the current record definition).
        /// </summary>
        public static string GenerateCreateOrAlterScript<T>(DbConnection connection, SqlGenerationOptions? options = null)
            where T : class, IRecord
        {
            options ??= new SqlGenerationOptions();
            var (schemaName, tableName) = ResolveTableName(typeof(T), options);

            return TableExists(connection, schemaName, tableName)
                ? GenerateAlterTableScript<T>(connection, options)
                : GenerateCompleteScript<T>(options);
        }

        /// <summary>
        /// Generates CREATE TABLE script from the record's Db* attributes.
        /// </summary>
        public static string GenerateCreateTableScript<T>(SqlGenerationOptions? options = null)
            where T : class, IRecord
        {
            var entityType = typeof(T);
            options ??= new SqlGenerationOptions();

            var (schemaName, tableName) = ResolveTableName(entityType, options);

            var sql = new StringBuilder();

            if (options.IncludeComments)
            {
                sql.AppendLine($"-- Table: [{schemaName}].[{tableName}]");
                sql.AppendLine($"-- Generated from: {entityType.FullName}");
                sql.AppendLine($"-- Generated on: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
                sql.AppendLine();
            }

            if (options.DropIfExists)
            {
                sql.AppendLine($"IF OBJECT_ID(N'[{schemaName}].[{tableName}]', N'U') IS NOT NULL");
                sql.AppendLine($"    DROP TABLE [{schemaName}].[{tableName}];");
                sql.AppendLine();
            }

            sql.AppendLine($"CREATE TABLE [{schemaName}].[{tableName}] (");

            var properties = GetMappedProperties(entityType);
            var columnDefinitions = properties.Select(p => GenerateColumnDefinition(p, options)).ToList();

            sql.AppendLine(string.Join(",\n", columnDefinitions.Select(c => $"    {c}")));
            sql.AppendLine($",\n    CONSTRAINT [PK_{tableName}] PRIMARY KEY CLUSTERED ([{GetColumnName(properties.First(IsPrimaryKeyProperty))}])");

            sql.AppendLine(");");

            return sql.ToString();
        }

        /// <summary>
        /// Generates ALTER TABLE/INDEX statements to bring an existing table in line with the
        /// record's current Db* attributes: adds missing columns, and - when
        /// <see cref="SqlGenerationOptions.AllowDestructiveChanges"/> is set (the default,
        /// since this generator targets early development rather than production migrations) -
        /// drops columns no longer on the record, widens/narrows changed columns in place, and
        /// drops and recreates every index so the end state always matches the model.
        /// </summary>
        public static string GenerateAlterTableScript<T>(DbConnection connection, SqlGenerationOptions? options = null)
            where T : class, IRecord
        {
            var entityType = typeof(T);
            options ??= new SqlGenerationOptions();
            var (schemaName, tableName) = ResolveTableName(entityType, options);

            var snapshot = GetTableSnapshot(connection, schemaName, tableName)
                ?? throw new InvalidOperationException(
                    $"Table [{schemaName}].[{tableName}] does not exist; use GenerateCreateTableScript instead.");

            var properties = GetMappedProperties(entityType);
            var targetColumns = properties.ToDictionary(GetColumnName, p => p, StringComparer.OrdinalIgnoreCase);

            var sql = new StringBuilder();
            if (options.IncludeComments)
            {
                sql.AppendLine($"-- Altering table [{schemaName}].[{tableName}]");
                sql.AppendLine();
            }

            foreach (var (columnName, property) in targetColumns)
            {
                var existingColumn = snapshot.Columns.FirstOrDefault(c => string.Equals(c.Name, columnName, StringComparison.OrdinalIgnoreCase));
                if (existingColumn == null)
                {
                    sql.AppendLine($"ALTER TABLE [{schemaName}].[{tableName}] ADD {GenerateColumnDefinition(property, options)};");
                    continue;
                }

                if (!options.AllowDestructiveChanges)
                    continue;

                var targetType = GetSqlTypeBaseName(property);
                var targetNullable = IsNullableColumn(property);
                if (!string.Equals(existingColumn.SqlTypeBaseName, targetType, StringComparison.OrdinalIgnoreCase)
                    || existingColumn.IsNullable != targetNullable)
                {
                    sql.AppendLine($"ALTER TABLE [{schemaName}].[{tableName}] ALTER COLUMN {GenerateColumnDefinition(property, options)};");
                }
            }

            if (options.AllowDestructiveChanges)
            {
                foreach (var existingColumn in snapshot.Columns)
                {
                    if (!targetColumns.ContainsKey(existingColumn.Name))
                        sql.AppendLine($"ALTER TABLE [{schemaName}].[{tableName}] DROP COLUMN [{existingColumn.Name}];");
                }
            }

            if (options.GenerateIndexes)
            {
                if (options.AllowDestructiveChanges)
                {
                    foreach (var existingIndexName in snapshot.IndexNames)
                        sql.AppendLine($"DROP INDEX [{existingIndexName}] ON [{schemaName}].[{tableName}];");
                }

                foreach (var index in GetIndexDefinitions(entityType, tableName))
                    sql.AppendLine(GenerateIndexScript(index, schemaName, tableName));
            }

            return sql.ToString();
        }

        /// <summary>
        /// Enhanced column definition generation driven by <see cref="DbColumnAttribute"/>.
        /// The <c>Id</c> property is always the primary key (varbinary(12), NOT NULL) - it is
        /// generated application-side via <c>KeyValueGenerator</c>, not by the database, which
        /// mirrors the convention <c>EFCoreDataSource.ConfigureKey</c> hard-codes for
        /// every provider.
        /// </summary>
        private static string GenerateColumnDefinition(PropertyInfo property, SqlGenerationOptions options)
        {
            var isPrimaryKey = IsPrimaryKeyProperty(property);
            var columnName = GetColumnName(property);
            var sqlType = GetSqlType(property);

            var parts = new List<string> { $"[{columnName}]", sqlType };

            parts.Add(isPrimaryKey || !IsNullableColumn(property) ? "NOT NULL" : "NULL");

            if (options.IncludeComments)
            {
                var summary = GetPropertySummary(property);
                if (!string.IsNullOrEmpty(summary))
                    return $"{string.Join(" ", parts)} -- {summary}";
            }

            return string.Join(" ", parts);
        }

        /// <summary>
        /// Generates CREATE INDEX statements from <see cref="DbIndexAttribute"/>/
        /// <see cref="MsSqlIndexAttribute"/>, grouped by <c>GroupId</c> exactly like
        /// <c>MsSqlDataSource.BuildIndexes</c> does for the EF model.
        /// </summary>
        private static List<string> GenerateIndexScripts<T>(SqlGenerationOptions options)
        {
            var entityType = typeof(T);
            var (schemaName, tableName) = ResolveTableName(entityType, options);
            return GetIndexDefinitions(entityType, tableName)
                .Select(idx => GenerateIndexScript(idx, schemaName, tableName))
                .ToList();
        }

        private static List<IndexDefinition> GetIndexDefinitions(Type entityType, string tableName)
        {
            var indexedProperties = GetMappedProperties(entityType)
                .Where(p => p.GetCustomAttribute<DbIndexAttribute>() != null)
                .ToList();

            var definitions = new List<IndexDefinition>();

            var individual = indexedProperties.Where(p => p.GetCustomAttribute<DbIndexAttribute>()!.GroupId < 0);
            foreach (var property in individual)
                definitions.Add(BuildIndexDefinition(new[] { property }, tableName));

            var groups = indexedProperties.Where(p => p.GetCustomAttribute<DbIndexAttribute>()!.GroupId >= 0)
                .GroupBy(p => p.GetCustomAttribute<DbIndexAttribute>()!.GroupId);
            foreach (var group in groups)
                definitions.Add(BuildIndexDefinition(group, tableName));

            return definitions;
        }

        private static IndexDefinition BuildIndexDefinition(IEnumerable<PropertyInfo> group, string tableName)
        {
            var properties = group.ToList();
            var columns = properties.Select(GetColumnName).ToArray();
            var indexAttributes = properties.Select(p => p.GetCustomAttribute<DbIndexAttribute>()!).ToList();
            var MsSqlAttributes = properties.Select(p => p.GetCustomAttribute<MsSqlIndexAttribute>()).ToList();

            var name = indexAttributes.FirstOrDefault(a => !string.IsNullOrEmpty(a.Name))?.Name;
            var filterSql = indexAttributes.FirstOrDefault(a => a.IsFiltered)?.FilterSql;
            var fillFactor = MsSqlAttributes.FirstOrDefault(a => a?.FillFactor > 0)?.FillFactor ?? 0;

            return new IndexDefinition(
                Name: !string.IsNullOrEmpty(name) ? name : $"IX_{tableName}_{string.Join('_', columns)}",
                Columns: columns,
                Unique: indexAttributes.Any(a => a.Unique),
                Descending: indexAttributes.Any(a => a.IsDecendng),
                Clustered: MsSqlAttributes.Any(a => a?.IsClustered == true),
                SortInTempDb: MsSqlAttributes.Any(a => a?.SortInTempDb == true),
                CreatedOnline: MsSqlAttributes.Any(a => a?.CreatedOnline == true),
                UseCompression: MsSqlAttributes.Any(a => a?.UseCompression == true),
                FillFactor: fillFactor,
                FilterSql: filterSql);
        }

        private static string GenerateIndexScript(IndexDefinition index, string schemaName, string tableName)
        {
            var sql = new StringBuilder("CREATE ");
            if (index.Unique)
                sql.Append("UNIQUE ");
            sql.Append(index.Clustered ? "CLUSTERED " : "NONCLUSTERED ");
            sql.Append($"INDEX [{index.Name}] ON [{schemaName}].[{tableName}] (");
            sql.Append(string.Join(", ", index.Columns.Select(c => index.Descending ? $"[{c}] DESC" : $"[{c}]")));
            sql.Append(')');

            if (!string.IsNullOrEmpty(index.FilterSql))
                sql.Append($" WHERE {index.FilterSql}");

            var withOptions = new List<string>();
            if (index.SortInTempDb)
                withOptions.Add("SORT_IN_TEMPDB = ON");
            if (index.CreatedOnline)
                withOptions.Add("ONLINE = ON");
            if (index.UseCompression)
                withOptions.Add("DATA_COMPRESSION = PAGE");
            if (index.FillFactor > 0)
                withOptions.Add($"FILLFACTOR = {index.FillFactor}");
            if (withOptions.Count > 0)
                sql.Append($" WITH ({string.Join(", ", withOptions)})");

            sql.Append(';');
            return sql.ToString();
        }

        /// <summary>
        /// Extracts property summary from XML documentation comments
        /// </summary>
        private static string? GetPropertySummary(PropertyInfo property)
        {
            // This is a simplified version - you could use reflection to read XML docs
            // or implement a more sophisticated documentation reader
            return null;
        }

        /// <summary>
        /// Gets all properties that should be mapped to database columns: not ignored
        /// (<see cref="DbIgnoreAttribute"/>), not a navigation
        /// handled by <see cref="DbHasOneAttribute"/>/<see cref="DbHasManyAttribute"/>/
        /// <see cref="DbOwnsOneAttribute"/>/<see cref="DbOwnsManyAttribute"/> - this generator
        /// does not yet emit foreign keys or owned-type table splitting for those, same as the
        /// rest of the record's scalar columns the EF model builder would map.
        /// </summary>
        private static PropertyInfo[] GetMappedProperties(Type entityType)
        {
            return entityType.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(p => p.CanRead && p.CanWrite)
                .Where(p => !p.Ignore())
                .Where(p => !HasRelationshipAttribute(p))
                .Where(IsScalarColumnType)
                .OrderBy(p => IsPrimaryKeyProperty(p) ? 0 : 1)
                .ThenBy(p =>
                {
                    var order = p.GetCustomAttribute<DbColumnAttribute>()?.Order ?? -1;
                    return order < 0 ? int.MaxValue : order;
                })
                .ToArray();
        }

        private static bool HasRelationshipAttribute(PropertyInfo property)
            => property.GetCustomAttribute<DbHasOneAttribute>() != null
            || property.GetCustomAttribute<DbHasManyAttribute>() != null
            || property.GetCustomAttribute<DbOwnsOneAttribute>() != null
            || property.GetCustomAttribute<DbOwnsManyAttribute>() != null;

        private static bool IsScalarColumnType(PropertyInfo property)
        {
            var underlyingType = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
            if (underlyingType.IsEnum || underlyingType.IsPrimitive)
                return true;
            if (property.GetCustomAttribute<DbHasConversionAttribute>() != null)
                return true;
            return underlyingType == typeof(string)
                || underlyingType == typeof(byte[])
                || underlyingType == typeof(Key)
                || underlyingType == typeof(Guid)
                || underlyingType == typeof(decimal)
                || underlyingType == typeof(DateTime)
                || underlyingType == typeof(DateOnly)
                || underlyingType == typeof(TimeOnly)
                || underlyingType == typeof(TimeSpan);
        }

        private static bool IsPrimaryKeyProperty(PropertyInfo property)
            => property.Name == nameof(IRecord.Id) && property.PropertyType == typeof(Key);

        private static string GetColumnName(PropertyInfo property)
            => property.GetCustomAttribute<DbColumnAttribute>()?.Name?.ToSnakeCase() ?? property.Name;

        private static bool IsNullableColumn(PropertyInfo property)
        {
            if (IsPrimaryKeyProperty(property))
                return false;
            if (property.GetCustomAttribute<RequiredAttribute>() != null)
                return false;
            return IsNullableType(property.PropertyType);
        }

        private static (string Schema, string Table) ResolveTableName(Type entityType, SqlGenerationOptions options)
        {
            var tableAttribute = entityType.GetCustomAttribute<DbTableAttribute>();
            var tableName = options.TableName ?? tableAttribute?.Name ?? entityType.Name;
            var schemaName = options.SchemaName ?? tableAttribute?.Schema ?? DefaultSchema;
            return (schemaName, tableName);
        }

        /// <summary>
        /// Enhanced SQL type mapping with better precision handling. Honors an explicit
        /// <see cref="DbColumnAttribute.TypeName"/> first, then <see cref="DbHasConversionAttribute.ConvertToType"/>
        /// when the property has a value conversion, falling back to the property's own type.
        /// </summary>
        private static string GetSqlType(PropertyInfo property)
        {
            var columnAttribute = property.GetCustomAttribute<DbColumnAttribute>();
            if (!string.IsNullOrEmpty(columnAttribute?.TypeName))
                return columnAttribute.TypeName;

            if (IsPrimaryKeyProperty(property))
                return "varbinary(12)";

            var conversion = property.GetCustomAttribute<DbHasConversionAttribute>();
            var propertyType = conversion?.ConvertToType ?? property.PropertyType;
            var underlyingType = Nullable.GetUnderlyingType(propertyType) ?? propertyType;

            if (underlyingType == typeof(Key))
                return "varbinary(12)";

            switch (Type.GetTypeCode(underlyingType))
            {
                case TypeCode.Boolean:
                    return "bit";
                case TypeCode.Byte:
                    return "tinyint";
                case TypeCode.Int16:
                    return "smallint";
                case TypeCode.Int32:
                    return "int";
                case TypeCode.Int64:
                    return "bigint";
                case TypeCode.Single:
                    return "real";
                case TypeCode.Double:
                    return "float";
                case TypeCode.Decimal:
                    return "decimal(18,2)";
                case TypeCode.DateTime:
                    return "datetime2(7)";
                case TypeCode.String:
                    var maxLength = property.GetCustomAttribute<MaxLengthAttribute>()?.Length ?? 255;
                    return maxLength > 4000 ? "nvarchar(max)" : $"nvarchar({maxLength})";
                default:
                    break;
            }

            if (underlyingType == typeof(Guid))
                return "uniqueidentifier";
            if (underlyingType == typeof(byte[]))
                return "varbinary(max)";
            if (underlyingType == typeof(DateOnly))
                return "date";
            if (underlyingType == typeof(TimeOnly) || underlyingType == typeof(TimeSpan))
                return "time(7)";
            if (underlyingType.IsEnum)
                return "int";

            // Default fallback
            return "nvarchar(255)";
        }

        /// <summary>
        /// The leading type identifier (e.g. "nvarchar" out of "nvarchar(100)"), used to compare
        /// a target column definition against INFORMATION_SCHEMA.COLUMNS.DATA_TYPE, which never
        /// includes the length/precision suffix.
        /// </summary>
        private static string GetSqlTypeBaseName(PropertyInfo property)
        {
            var sqlType = GetSqlType(property);
            var parenIndex = sqlType.IndexOf('(');
            return parenIndex < 0 ? sqlType : sqlType[..parenIndex];
        }

        /// <summary>
        /// Determines if a type is nullable
        /// </summary>
        private static bool IsNullableType(Type type)
        {
            return !type.IsValueType || Nullable.GetUnderlyingType(type) != null;
        }

        private static bool TableExists(DbConnection connection, string schema, string table)
        {
            var wasClosed = connection.State != ConnectionState.Open;
            if (wasClosed)
                connection.Open();
            try
            {
                using var command = connection.CreateCommand();
                command.CommandText = "SELECT COUNT(*) FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_SCHEMA = @schema AND TABLE_NAME = @table";
                AddParameter(command, "@schema", schema);
                AddParameter(command, "@table", table);
                return Convert.ToInt32(command.ExecuteScalar()) > 0;
            }
            finally
            {
                if (wasClosed)
                    connection.Close();
            }
        }

        private static TableSnapshot? GetTableSnapshot(DbConnection connection, string schema, string table)
        {
            var wasClosed = connection.State != ConnectionState.Open;
            if (wasClosed)
                connection.Open();
            try
            {
                if (!TableExists(connection, schema, table))
                    return null;

                var columns = new List<ColumnSnapshot>();
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = "SELECT COLUMN_NAME, DATA_TYPE, IS_NULLABLE FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA = @schema AND TABLE_NAME = @table";
                    AddParameter(command, "@schema", schema);
                    AddParameter(command, "@table", table);
                    using var reader = command.ExecuteReader();
                    while (reader.Read())
                    {
                        columns.Add(new ColumnSnapshot(
                            Name: reader.GetString(0),
                            SqlTypeBaseName: reader.GetString(1),
                            IsNullable: string.Equals(reader.GetString(2), "YES", StringComparison.OrdinalIgnoreCase)));
                    }
                }

                var indexNames = new List<string>();
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = @"SELECT i.name FROM sys.indexes i
JOIN sys.tables t ON i.object_id = t.object_id
JOIN sys.schemas s ON t.schema_id = s.schema_id
WHERE s.name = @schema AND t.name = @table AND i.is_primary_key = 0 AND i.name IS NOT NULL";
                    AddParameter(command, "@schema", schema);
                    AddParameter(command, "@table", table);
                    using var reader = command.ExecuteReader();
                    while (reader.Read())
                        indexNames.Add(reader.GetString(0));
                }

                return new TableSnapshot(columns, indexNames);
            }
            finally
            {
                if (wasClosed)
                    connection.Close();
            }
        }

        private static void AddParameter(DbCommand command, string name, string value)
        {
            var parameter = command.CreateParameter();
            parameter.ParameterName = name;
            parameter.Value = value;
            command.Parameters.Add(parameter);
        }

        private record IndexDefinition(
            string Name,
            string[] Columns,
            bool Unique,
            bool Descending,
            bool Clustered,
            bool SortInTempDb,
            bool CreatedOnline,
            bool UseCompression,
            int FillFactor,
            string? FilterSql);

        private record ColumnSnapshot(string Name, string SqlTypeBaseName, bool IsNullable);

        private record TableSnapshot(List<ColumnSnapshot> Columns, List<string> IndexNames);
    }

    
}
