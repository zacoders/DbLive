
namespace DbLive.Deployers.Testing;

internal enum AssertType
{
	None,
	Rows,
	RowsWithSchema,
	RowsUnordered,
	RowsWithSchemaUnordered,
	HasRows,
	RowCount,
	Empty,
	SingleRow
}
