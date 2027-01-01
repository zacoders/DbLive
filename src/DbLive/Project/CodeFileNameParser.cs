using static DbLive.Project.ScriptFileNameParser;

namespace DbLive.Project;

/// <summary>
/// The names of the <c>.sql</c> files of the Code folder: <c>GetUser.sql</c>, <c>GetUser.breaking.sql</c>, <c>GetUser.test.sql</c>,
/// <c>setup.test.sql</c>, <c>breaking.sql</c>.
/// </summary>
/// <remarks>
/// A name may have dots here, <c>&lt;schema&gt;.&lt;object&gt;.sql</c>, so not every unknown part can be an error. The words of
/// <see cref="_firstWords"/> and <see cref="_lastWords"/> are. The short forms of DbLive 2 are among them: without the error an upgrade
/// would deploy the breaking script <c>GetUser.b.sql</c> as code and drop the old procedure with the release.
/// </remarks>
internal static class CodeFileNameParser
{
	/// <summary>The words that a name does not start with: the type is the last part.</summary>
	private static readonly HashSet<string> _firstWords = new(StringComparer.OrdinalIgnoreCase) { "breaking", "test", "tests", "t" };

	/// <summary>The words that a name does not end with: short forms, other names of a test, types that the Code folder does not have.</summary>
	private static readonly HashSet<string> _lastWords = new(StringComparer.OrdinalIgnoreCase)
	{
		"b", "t", "tests", "spec", "setup", "undo", "migration"
	};

	private static readonly HashSet<string> _testWords = new(StringComparer.OrdinalIgnoreCase) { "test", "tests", "t", "spec" };

	public static ScriptFile Parse(string relativePath)
	{
		string[] parts = GetParts(relativePath);
		string last = parts[^1];

		if (parts.Length == 1)
		{
			return Is(last, "breaking") ? File(ScriptFileType.Breaking)
				: _firstWords.Contains(last) || _lastWords.Contains(last) ? FindProblem(relativePath, parts)
				: File(ScriptFileType.CodeObject);
		}

		if (_firstWords.Contains(parts[0]) || _lastWords.Contains(last))
		{
			return FindProblem(relativePath, parts);
		}

		return File(
			Is(last, "breaking") ? ScriptFileType.Breaking
			: IsTestSetup(parts) ? ScriptFileType.TestSetup
			: Is(last, "test") ? ScriptFileType.Test
			: ScriptFileType.CodeObject
		);

		ScriptFile File(ScriptFileType type) => new() { Folder = ScriptFolder.Code, RelativePath = relativePath, Type = type };
	}

	private static ScriptFile FindProblem(string relativePath, string[] parts)
	{
		string last = parts[^1];

		// a file of the Code folder has the name of its object by convention only, so a code object can take any other name.
		string codeObject = parts.Length == 1
			? " If the file creates an object of the database, give it another name: it does not have to be the name of the object."
			: $" If the file creates an object of the database, name it '{GetCodeObjectName(parts)}'.";

		if (Is(last, "undo"))
		{
			return Problem(ScriptFileType.CodeObject, null, $"DbLive has no undo scripts and never runs one: delete the file.{codeObject}");
		}

		if (Is(last, "migration"))
		{
			return Problem(
				ScriptFileType.CodeObject,
				null,
				$"a migration is in the Migrations folder, '<version>.<name>.sql'. Move the file there.{codeObject}"
			);
		}

		// the name without the words of a type at its start and its end. A file with one part has nothing but a type.
		int nameStart = parts.TakeWhile(_firstWords.Contains).Count();
		bool isTypeFirst = nameStart > 0;
		bool isTypeLast = nameStart < parts.Length && (_lastWords.Contains(last) || Is(last, "breaking") || Is(last, "test"));
		string name = string.Join('.', parts[nameStart..(isTypeLast ? ^1 : ^0)]);

		if (Is(last, "setup") || (Is(name, "setup") && (_testWords.Contains(last) || _testWords.Contains(parts[0]))))
		{
			return Problem(
				ScriptFileType.TestSetup,
				"setup.test.sql",
				$"the data of the tests of a folder is one file for all of them, 'setup.test.sql'.{codeObject}"
			);
		}

		bool isBreaking = Is(last, "b") || Is(last, "breaking") || (!isTypeLast && Is(parts[0], "breaking"));

		// "test.GetUser.breaking.sql": the last part is a valid type, so the first one belongs to the name.
		if (isTypeFirst && isTypeLast && name.Length > 0 && isBreaking != Is(parts[0], "breaking"))
		{
			name = $"{parts[0]}-{name}";
		}

		if (isBreaking)
		{
			// "test.breaking.sql": a breaking script or a test, and of which object?
			if (name.Length == 0 && _testWords.Overlaps(parts))
			{
				return Problem(
					ScriptFileType.Breaking,
					null,
					"the name has two types and no object: a breaking script is '<object>.breaking.sql', a test '<object>.test.sql'."
				);
			}

			string breakingName = name.Length == 0 ? "breaking.sql" : $"{name}.breaking.sql";
			return Problem(ScriptFileType.Breaking, breakingName, $"a breaking script is '{breakingName}'.{codeObject}");
		}

		return name.Length == 0
			? Problem(
				ScriptFileType.Test,
				null,
				$"a test has the name of its object, '<object>.test.sql', and the data of the tests of a folder is 'setup.test.sql'.{codeObject}"
			)
			: Problem(ScriptFileType.Test, $"{name}.test.sql", $"a test is '{name}.test.sql'.{codeObject}");

		ScriptFile Problem(ScriptFileType type, string? newFileName, string problem) => new()
		{
			Folder = ScriptFolder.Code,
			RelativePath = relativePath,
			Type = type,
			NewFileName = newFileName,
			Problem = problem
		};
	}

	/// <summary>
	/// The name that makes the file a code object: <c>test-GetUser.sql</c> for the object <c>GetUser</c> of the schema <c>test</c>,
	/// <c>dbo-setup.sql</c> for the object <c>setup</c>.
	/// </summary>
	private static string GetCodeObjectName(string[] parts)
	{
		if (_firstWords.Contains(parts[0]))
		{
			parts = [$"{parts[0]}-{parts[1]}", .. parts[2..]];
		}

		string last = parts[^1];
		bool endsWithType = parts.Length > 1 && (_lastWords.Contains(last) || Is(last, "breaking") || Is(last, "test"));

		return $"{(endsWithType ? JoinLastTwo(parts) : string.Join('.', parts))}.sql";
	}
}
