namespace Gears.Data.MsSql;

/// <summary>
/// A <see cref="DbIndexAttribute"/> with SQL Server specific index options. When grouping
/// properties into one index, the options may be set on any one of the group's attributes.
/// </summary>
public class MsSqlIndexAttribute : DbIndexAttribute
{
    private int _fillFactor;
    private bool _clustered;
    private bool _sortInTempdb;
    private bool _createdOnline;
    private bool _useCompression;

    /// <summary>
    /// Create the index with page compression (<c>DATA_COMPRESSION = PAGE</c>). Applied by
    /// the script generator only.
    /// </summary>
    public bool UseCompression
    {
        get => _useCompression;
        set => _useCompression = value;
    }

    /// <summary>
    /// Build the index online (<c>ONLINE = ON</c>), keeping the table available during creation.
    /// </summary>
    public bool CreatedOnline
    {
        get => _createdOnline;
        set => _createdOnline = value;
    }

    /// <summary>
    /// Make the index clustered.
    /// </summary>
    public bool IsClustered
    {
        get => _clustered;
        set => _clustered = value;
    }

    /// <summary>
    /// Store intermediate sort results in tempdb (<c>SORT_IN_TEMPDB = ON</c>).
    /// </summary>
    public bool SortInTempDb
    {
        get => _sortInTempdb;
        set => _sortInTempdb = value;
    }

    /// <summary>
    /// The percentage (1-100) of each leaf page to fill when building the index. <c>0</c> (the
    /// default) leaves it to SQL Server.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is less than 1.</exception>
    public int FillFactor
    {
        get => _fillFactor;
        set
        {
            if (value < 1)
                throw new ArgumentOutOfRangeException(nameof(value));
            _fillFactor = value;
        }
    }
}
