// RaskValidation's registrations (a type's field rules, its store rules, the validator sources) are process-wide,
// and these tests register them. xUnit runs test CLASSES in parallel by default, so one class's registration could
// land underneath another's — a flake that reads as a broken validator rather than a broken test. The suite is
// small; serialising it costs nothing worth measuring.
[assembly: Xunit.v3.Parallelization(Mode = Xunit.Sdk.ParallelMode.None)]
