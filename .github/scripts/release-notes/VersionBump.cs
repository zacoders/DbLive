enum Bump { Patch = 1, Minor, Major }

/// <summary>The part of the version that the next release raises, and the closed tasks that need it.</summary>
record VersionBump(Bump Bump, string Why)
{
	public string Name => Bump.ToString().ToLowerInvariant();

	/// <summary>
	/// The closed tasks decide the version: major for a breaking change, minor for a feature with a note, patch otherwise.
	/// </summary>
	public static VersionBump NeededBy(List<ClosedTask> tasks)
	{
		var breaking = tasks.Where(t => t.Breaking).ToList();
		var features = tasks.Where(t => t.IsListed && t.Type == "feature").ToList();
		return breaking.Count > 0 ? new(Bump.Major, $"breaking: {Ids(breaking)}")
			: features.Count > 0 ? new(Bump.Minor, $"features: {Ids(features)}")
			: tasks.Count > 0 ? new(Bump.Patch, "no breaking change and no feature")
			: new(Bump.Patch, "no closed task");
	}

	/// <summary>The version after the previous release.</summary>
	public string Next(string previous)
	{
		var version = Version.Parse(previous);
		return Bump switch
		{
			Bump.Major => $"{version.Major + 1}.0.0",
			Bump.Minor => $"{version.Major}.{version.Minor + 1}.0",
			_ => $"{version.Major}.{version.Minor}.{version.Build + 1}",
		};
	}

	static string Ids(IEnumerable<ClosedTask> tasks) => string.Join(", ", tasks.Select(t => t.Id));
}
