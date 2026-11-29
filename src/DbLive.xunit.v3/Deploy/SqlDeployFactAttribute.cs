using System.Runtime.CompilerServices;
using Xunit;

namespace DbLive.xunit;

/// <summary>
/// Marks the deployment test of a project: a test without parameters that calls <see cref="DeploymentTest.DeployAsync"/>.
/// </summary>
/// <param name="sourceFilePath">Provided by the compiler: the file of the test method. Do not pass a value.</param>
/// <param name="sourceLineNumber">Provided by the compiler: the line of the test method. Do not pass a value.</param>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
public sealed class SqlDeployFactAttribute(
		[CallerFilePath] string? sourceFilePath = null,
		[CallerLineNumber] int sourceLineNumber = -1
	)
	: FactAttribute(sourceFilePath, sourceLineNumber)
{
}
