using DbLive.Testing;
using Xunit.Sdk;
using Xunit.v3;

namespace DbLive.xunit.SqlTest;

/// <summary>
/// The discoverer of <see cref="SqlFactAttribute"/>: one test case per SQL test of the project of the class fixture, named by its
/// relative path, with the <c>.sql</c> file as its source for "Go to source".
/// </summary>
internal sealed class SqlFactDiscoverer : IXunitTestCaseDiscoverer
{
	private const string AttributeName = "SqlFact";

	public ValueTask<IReadOnlyCollection<IXunitTestCase>> Discover(
		ITestFrameworkDiscoveryOptions discoveryOptions,
		IXunitTestMethod testMethod,
		IFactAttribute factAttribute
	)
	{
		ArgumentNullException.ThrowIfNull(testMethod);
		ArgumentNullException.ThrowIfNull(factAttribute);

		// xUnit collects the T of every IClassFixture<T> of the class, also of its base classes.
		Type[] fixtureTypes = [.. testMethod.TestClass.ClassFixtureTypes.Where(typeof(DbLiveTestFixture).IsAssignableFrom)];

		string? problem = fixtureTypes switch
		{
			[] => $"the test class {testMethod.TestClass.TestClassName} has no IClassFixture<T> where T derives from {nameof(DbLiveTestFixture)}",
			[_, _, ..] => $"the test class {testMethod.TestClass.TestClassName} has more than one IClassFixture<T> where T derives from "
				+ $"{nameof(DbLiveTestFixture)}: {string.Join(", ", fixtureTypes.Select(t => t.FullName))}; keep one, its project gives the SQL tests",
			// Activator.CreateInstance and the cast below need both: without the check it throws MissingMethodException,
			// "Exception during discovery" without the fix.
			[Type type] when type.IsAbstract => $"the fixture {type.FullName} is abstract",
			[Type type] when type.GetConstructor(Type.EmptyTypes) is null => $"the fixture {type.FullName} has no public parameterless constructor",
			_ => null
		};

		if (problem is not null)
		{
			return new([ErrorTestCase(testMethod, factAttribute, problem)]);
		}

		// an exception here (an error of the project) is not caught: xUnit turns it into a failing test,
		// "Exception during discovery", with the exception.
		var fixture = (DbLiveTestFixture)Activator.CreateInstance(fixtureTypes[0])!;

		IXunitTestCase[] testCases =
		[
			.. DbLiveSqlTests.Get(fixture.GetProjectAssembly()).Select(test => new XunitTestCase(
				testMethod,
				testCaseDisplayName: test.RelativePath,
				uniqueID: UniqueIDGenerator.ForTestCase(testMethod.UniqueID, testMethodGenericTypes: null, testMethodArguments: [test.RelativePath]),
				@explicit: factAttribute.Explicit,
				skipExceptions: factAttribute.SkipExceptions,
				skipReason: factAttribute.Skip,
				skipType: factAttribute.SkipType,
				skipUnless: factAttribute.SkipUnless,
				skipWhen: factAttribute.SkipWhen,
				traits: CopyTraits(testMethod.Traits),
				testMethodArguments: [test.RelativePath],
				// SourceFilePath is null without the ProjectDir metadata: "Go to source" opens the test method then.
				sourceFilePath: test.SourceFilePath ?? factAttribute.SourceFilePath,
				sourceLineNumber: test.SourceFilePath is null ? factAttribute.SourceLineNumber : 1,
				timeout: factAttribute.Timeout
			))
		];

		return new(testCases);
	}

	private static ExecutionErrorTestCase ErrorTestCase(IXunitTestMethod testMethod, IFactAttribute factAttribute, string problem)
	{
		string errorMessage = $$"""
			Invalid fixture for {{AttributeName}}: {{problem}}.

			The test class of a {{AttributeName}} test takes its fixture as IClassFixture<T>, where T is a public class that derives from {{nameof(DbLiveTestFixture)}}, is not abstract and has a public parameterless constructor. Discovery creates the fixture to read the SQL tests of its project.

			Example:

			public class MyTestFixture()
				: {{nameof(DbLiveTestFixture)}}(new MsSqlContainerFixtureBuilder(typeof(MyDbMarker).Assembly), dropDatabaseOnComplete: true);

			public class SqlTests(ITestOutputHelper output, MyTestFixture fixture)
				: IClassFixture<MyTestFixture>
			{
				[{{AttributeName}}]
				public async Task Sql(string testFileRelativePath)
				{
					...
				}
			}
			""";

		return new ExecutionErrorTestCase(
			testMethod,
			testCaseDisplayName: $"{testMethod.TestClass.TestClassName}.{testMethod.MethodName}",
			uniqueID: UniqueIDGenerator.ForTestCase(testMethod.UniqueID, testMethodGenericTypes: null, testMethodArguments: null),
			sourceFilePath: factAttribute.SourceFilePath,
			sourceLineNumber: factAttribute.SourceLineNumber,
			errorMessage
		);
	}

	// the traits of the method and its class, in the type the constructor of XunitTestCase takes; a copy for every test case,
	// which keeps the dictionary it is given.
	private static Dictionary<string, HashSet<string>> CopyTraits(IReadOnlyDictionary<string, IReadOnlyCollection<string>> traits)
		=> traits.ToDictionary(t => t.Key, t => new HashSet<string>(t.Value, StringComparer.OrdinalIgnoreCase), StringComparer.OrdinalIgnoreCase);
}
