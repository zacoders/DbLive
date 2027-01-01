using DbLive.Tool;

CommandLineTool tool = new(
	scriptsPath: "/scripts",
	connectionString: Environment.GetEnvironmentVariable(CommandLineTool.ConnectionVariable),
	Console.Out,
	Console.Error
);

return await tool.RunAsync(args).ConfigureAwait(false);
