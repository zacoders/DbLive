// Test classes run in parallel, each on its own database; the SQL tests of a class run one at a time.
// With MethodLevel, which "dotnet new mstest" writes, they would run in parallel on one database and fail with deadlocks.
[assembly: Parallelize(Scope = ExecutionScope.ClassLevel)]
