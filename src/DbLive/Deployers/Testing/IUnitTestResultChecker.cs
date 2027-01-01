namespace DbLive.Deployers.Testing;

internal interface IUnitTestResultChecker
{
	/// <summary>
	/// Checks the result sets of a test that ran without an error.
	/// </summary>
	/// <exception cref="InvalidAssertException">The assert or the expected error of the test is missing or not valid.</exception>
	ValidationResult ValidateTestResult(List<SqlResult> multiResult);

	/// <summary>
	/// Checks the error of a test against the error that it expects. Null when the test expects none: the error fails the test.
	/// </summary>
	/// <param name="exception">The error, with <see cref="DbLiveSqlException.TestError"/>.</param>
	/// <param name="provider">The dialect of the line that the message suggests.</param>
	ValidationResult? ValidateTestError(DbLiveSqlException exception, DbProvider provider);
}
