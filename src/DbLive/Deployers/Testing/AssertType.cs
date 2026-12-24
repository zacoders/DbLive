
namespace DbLive.Deployers.Testing;

internal enum AssertType
{
	Rows,
	RowsWithSchema,
	RowsUnordered,
	RowsWithSchemaUnordered,
	HasRows,
	RowCount,
	Empty,
	SingleRow,
	NoError
}
