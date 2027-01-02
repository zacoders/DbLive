/// <summary>The command line of release-notes.cs, described at the top of that file.</summary>
record Options(bool Release, string? Output)
{
	public static Options Parse(string[] args)
	{
		bool release = false;
		string? output = null;
		for (int i = 0; i < args.Length; i++)
		{
			string Value() => i + 1 < args.Length ? args[++i] : throw new ArgumentException($"{args[i]} needs a value.");
			switch (args[i])
			{
				case "--release": release = true; break;
				case "--output": output = Value(); break;
				default: throw new ArgumentException($"Unknown argument '{args[i]}'.");
			}
		}
		return new Options(release, output);
	}
}
