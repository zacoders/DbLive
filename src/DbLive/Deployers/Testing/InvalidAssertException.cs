namespace DbLive.Deployers.Testing;

/// <summary>
/// The assert of a test file is missing or not valid: no assert result set, one without rows, more than one, an unknown assert value,
/// or a result set after an assert that compares no rows. Or its <c>expect</c> result set is not valid, and the test ran without an error.
/// The test fails with the message, and <see cref="TestRunResult.Exception"/> holds it.
/// </summary>
[ExcludeFromCodeCoverage]
internal sealed class InvalidAssertException(string message) : Exception(message);
