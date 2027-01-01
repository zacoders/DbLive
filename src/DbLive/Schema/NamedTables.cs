using System.Text;
using System.Text.RegularExpressions;

namespace DbLive.Schema;

/// <summary>
/// The tables that a script names, as text for an error message. The author of the data of a migration test writes it for a schema that
/// no file of the project has: the sum of all migrations before the tested one.
/// </summary>
internal static class NamedTables
{
	internal const int MaxDescribedTables = 10;
	internal const int MaxListedTables = 50;

	/// <summary>
	/// The columns, the foreign keys and the checks of the tables that <paramref name="sql"/> names, in the order of the script. When it
	/// names none (a typo, a table that does not exist yet), the names of all tables.
	/// The script is not parsed: a word equal to the name of a table counts, also in a comment. A table too much does not hurt.
	/// </summary>
	public static string Describe(SchemaSnapshot snapshot, string sql)
	{
		SchemaObject[] tables = [.. snapshot.Objects.Where(o => o.Type == SchemaObjectType.Table)];

		if (tables.Length == 0)
		{
			return "The database has no tables yet.";
		}

		string text = WithoutQuotes(sql);

		SchemaObject[] namedTables =
		[
			.. tables
				.Select(table => (Table: table, Index: IndexOf(text, table)))
				.Where(t => t.Index >= 0)
				.OrderBy(t => t.Index)
				.Select(t => t.Table)
		];

		if (namedTables.Length == 0)
		{
			return "It names no table that exists. The tables: " + List(tables, MaxListedTables);
		}

		StringBuilder result = new("The tables it names:");

		foreach (SchemaObject table in namedTables.Take(MaxDescribedTables))
		{
			_ = result.AppendLine().Append(table.Name);

			foreach (string line in GetLines(snapshot, table))
			{
				_ = result.AppendLine().Append("  ").Append(line);
			}
		}

		if (namedTables.Length > MaxDescribedTables)
		{
			_ = result.AppendLine().Append("and ").Append(List(namedTables[MaxDescribedTables..], MaxListedTables));
		}

		return result.ToString();
	}

	private static string List(SchemaObject[] tables, int max) =>
		string.Join(", ", tables.Select(t => t.Name).Order(StringComparer.OrdinalIgnoreCase).Take(max)) + (tables.Length > max ? ", ..." : "");

	private static IEnumerable<string> GetLines(SchemaSnapshot snapshot, SchemaObject table)
	{
		SchemaObject[] parts = [.. snapshot.Objects.Where(o => o.Parent == table.Name)];

		// the name of a column is "schema.table.column".
		return
		[
			.. parts.Where(o => o.Type == SchemaObjectType.Column).Select(o => $"{GetOwnName(o)} {o.Definition}"),
			.. parts.Where(o => o.Type == SchemaObjectType.ForeignKey).Select(o => GetConstraint(o, "foreign key")),
			.. parts.Where(o => o.Type == SchemaObjectType.CheckConstraint).Select(o => GetConstraint(o, "check"))
		];
	}

	private static string GetConstraint(SchemaObject constraint, string type)
	{
		// the definition of a foreign key has its type on PostgreSQL only.
		string definition = constraint.Definition.StartsWith(type, StringComparison.OrdinalIgnoreCase)
			? constraint.Definition
			: $"{type} {constraint.Definition}";

		// a constraint named by SQL Server has its definition in place of the name: "dbo.Person check ([Age]>(0))".
		return GetOwnName(constraint) is string name ? $"constraint {name} {definition}" : definition;
	}

	private static string? GetOwnName(SchemaObject obj) =>
		obj.Name.StartsWith($"{obj.Parent}.", StringComparison.Ordinal) ? obj.Name[(obj.Parent!.Length + 1)..] : null;

	/// <summary>
	/// Where the script names the table, with its schema (<c>dbo.Person</c>) or without it; -1 when it does not.
	/// </summary>
	private static int IndexOf(string text, SchemaObject table)
	{
		string schema = WithoutQuotes(table.Parent ?? "");
		string name = WithoutQuotes(GetOwnName(table) ?? table.Name);

		// not a part of a longer name, and not the column "p.Person" or the table of another schema.
		Match match = Regex.Match(
			text,
			$@"(?<![\w.])(?:{Regex.Escape(schema)}\s*\.\s*)?{Regex.Escape(name)}(?!\w)",
			RegexOptions.IgnoreCase | RegexOptions.CultureInvariant
		);

		return match.Success ? match.Index : -1;
	}

	private static string WithoutQuotes(string sql) => sql.Replace("[", "").Replace("]", "").Replace("\"", "");
}
