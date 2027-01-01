using DbLive.xunit.SqlTest;
using System.Runtime.CompilerServices;
using Xunit;
using Xunit.v3;

namespace DbLive.xunit;

/// <summary>
/// Attribute that is applied to a method to indicate that it is a fact that should be run by the test runner: one test case per
/// SQL test of the project, named by its relative path. The method takes the relative path as its only parameter. The SQL project
/// is the one of the fixture of the test class: its <c>IClassFixture&lt;T&gt;</c> where <c>T</c> derives from
/// <see cref="DbLiveTestFixture"/>. Discovery creates that fixture to read the SQL tests from the project assembly of its fixture
/// builder, so it needs a public parameterless constructor.
/// <para>
/// The tests of the migrations (<c>Migrations/007.phones-moved.test.sql</c>) are test cases too. Each runs in a new database of its own,
/// from the fixture builder of the fixture.
/// </para>
/// </summary>
/// <example>
/// <code>
/// public class SqlTests(ITestOutputHelper output, MyDbTestFixture fixture) : IClassFixture&lt;MyDbTestFixture&gt;
/// {
///     [SqlFact]
///     public async Task Sql(string testFileRelativePath)
///     {
///         TestRunResult result = await fixture.Tester.RunTestAsync(output.WriteLine, testFileRelativePath);
///         Assert.True(result.IsSuccess, result.ErrorMessage);
///     }
/// }
/// </code>
/// </example>
/// <param name="sourceFilePath">Provided by the compiler: the file of the test method. Do not pass a value.</param>
/// <param name="sourceLineNumber">Provided by the compiler: the line of the test method. Do not pass a value.</param>
[XunitTestCaseDiscoverer(typeof(SqlFactDiscoverer))]
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
public sealed class SqlFactAttribute(
		[CallerFilePath] string? sourceFilePath = null,
		[CallerLineNumber] int sourceLineNumber = -1
	)
	: FactAttribute(sourceFilePath, sourceLineNumber)
{
}
