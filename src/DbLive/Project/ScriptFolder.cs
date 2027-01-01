namespace DbLive.Project;

/// <summary>
/// A project folder, for the names of its files. Not <see cref="ProjectFolder"/>, whose values the <c>dblive</c> tables store.
/// </summary>
internal enum ScriptFolder
{
	Migrations,
	Code,
	Tests,
	BeforeDeploy,
	AfterDeploy
}
