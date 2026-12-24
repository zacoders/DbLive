namespace DbLive;


internal sealed record SqlColumn
{
	internal SqlColumn(string columnName, string dataType)
	{
		ColumnName = columnName;
		DataType = dataType;
	}

	public string ColumnName { get; }

	public string DataType { get; }

	/// <summary>False for "" and "?column?", the SQL Server and PostgreSQL names of a column without a name.</summary>
	public bool HasName => ColumnName is not ("" or "?column?");

	public override string ToString() =>
		$"{(string.IsNullOrWhiteSpace(ColumnName) ? "noname" : ColumnName)}: {DataType}";
}