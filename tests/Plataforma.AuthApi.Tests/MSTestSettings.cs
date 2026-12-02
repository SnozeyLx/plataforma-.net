// Every test builds its own in-memory database, so methods can run in parallel.
[assembly: Parallelize(Scope = ExecutionScope.MethodLevel)]
