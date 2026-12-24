using System.Globalization;

namespace DbLive.Deployers.Testing;

internal static class AssertTypeExtensions
{
	static Dictionary<AssertType, string> assertTypesMap = new()
	{
		{AssertType.Rows, "rows" },
		{AssertType.RowsWithSchema, "rows-with-schema" },
		{AssertType.RowsUnordered, "rows-unordered" },
		{AssertType.RowsWithSchemaUnordered, "rows-with-schema-unordered" },
		{AssertType.HasRows, "has-rows" },
		{AssertType.RowCount, "row-count" },
		{AssertType.Empty, "empty" },
		{AssertType.SingleRow, "single-row" },
		{AssertType.NoError, "no-error" }
	};

	static Dictionary<string, AssertType> reverseAssertTypesMap =
		assertTypesMap.ToDictionary(i => i.Value, i => i.Key);

	public static AssertInfo ToAssertInfo(this string assertDefinition)
	{
		if (assertDefinition.TryParseAssertInfo(out AssertInfo? assertInfo))
		{
			return assertInfo;
		}

		if (assertDefinition.Contains("row-count", StringComparison.OrdinalIgnoreCase))
		{
			throw new InvalidAssertException("Please use row-count=[Number] to assert row count. Example: row-count=10.");
		}

		if (assertDefinition.Trim().Equals(ExpectedError.Value, StringComparison.OrdinalIgnoreCase))
		{
			throw new InvalidAssertException($"'{assertDefinition}' is not an assert. A test states the error it expects before the act: {ExpectedError.Example}.");
		}

		throw new InvalidAssertException($"Unknown assert type {assertDefinition}. Supported values: {SupportedAssertTypes()}");
	}

	public static bool TryParseAssertInfo(this string assertDefinition, [NotNullWhen(true)] out AssertInfo? assertInfo)
	{
		string definition = assertDefinition.Trim().ToLowerInvariant();

		// bare "row-count" has no number, it is parsed below as "row-count=N"
		if (reverseAssertTypesMap.TryGetValue(definition, out AssertType value) && value != AssertType.RowCount)
		{
			assertInfo = value switch
			{
				AssertType.Empty => new AssertInfo { AssertType = AssertType.RowCount, RowCount = 0 },
				AssertType.SingleRow => new AssertInfo { AssertType = AssertType.RowCount, RowCount = 1 },
				_ => new AssertInfo { AssertType = value }
			};
			return true;
		}

		// N is digits only, with spaces around: not a sign (a negative count is never met), not the separators of a culture.
		string[] parts = definition.Split('=', 2);
		if (parts.Length == 2
			&& parts[0].Trim() == "row-count"
			&& int.TryParse(parts[1], NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite, CultureInfo.InvariantCulture, out int rowCount))
		{
			assertInfo = new AssertInfo { AssertType = AssertType.RowCount, RowCount = rowCount };
			return true;
		}

		assertInfo = null;
		return false;
	}

	// row-count only with its number.
	private static string SupportedAssertTypes() =>
		string.Join(", ", assertTypesMap.Select(i => i.Key == AssertType.RowCount ? "row-count=N" : i.Value));
}