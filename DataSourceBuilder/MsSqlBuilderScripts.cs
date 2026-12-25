namespace Gears.Data.MsSql;

/// <summary>
/// Raw SQL used by <see cref="MsSqlDataSourceBuilder{TData}"/>.
/// </summary>
internal class MsSqlBuilderScripts
{
    /// <summary>
    /// Drops every constraint and table in schema <c>{0}</c>, then the EF migrations history table.
    /// </summary>
    internal const string DropSchemaScript = @"DECLARE @SchemaName SYSNAME = '{0}';
DECLARE @DropConstraints NVARCHAR(MAX) = '';
DECLARE @DropTables NVARCHAR(MAX) = '';
-- Generate DROP CONSTRAINT statements
SELECT @DropConstraints +=
   'ALTER TABLE ' + QUOTENAME(TABLE_SCHEMA) + '.' + QUOTENAME(TABLE_NAME) +
   ' DROP CONSTRAINT ' + QUOTENAME(CONSTRAINT_NAME) + ';' + CHAR(13)
FROM INFORMATION_SCHEMA.TABLE_CONSTRAINTS
WHERE TABLE_SCHEMA = @SchemaName ORDER BY CONSTRAINT_TYPE ASC;
-- Execute constraint drops
EXEC sp_executesql @DropConstraints;
-- Generate DROP TABLE statements
SELECT @DropTables +=
   'DROP TABLE ' + QUOTENAME(TABLE_SCHEMA) + '.' + QUOTENAME(TABLE_NAME) + ';' + CHAR(13)
FROM INFORMATION_SCHEMA.TABLES
WHERE TABLE_TYPE = 'BASE TABLE'
 AND TABLE_SCHEMA = @SchemaName;
-- Execute table drops
EXEC sp_executesql @DropTables;
BEGIN TRY
	DROP TABLE [dbo].[__EFMigrationsHistory]
END TRY
BEGIN CATCH
END CATCH;";
}
