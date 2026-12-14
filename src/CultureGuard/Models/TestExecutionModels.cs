using System.Text.Json.Serialization;

namespace CultureGuard.Models;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum TestOutcome
{
    Pass,
    Fail,
    Skip,
    NotRun
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum TestCategory
{
    PassedEverywhere,
    CultureDependent,
    AlwaysFailing,
    Skipped,
    InconsistentOnRerun,
    AmbiguousMatch
}

public sealed record ParsedTestResult(
    string? UniqueId,
    string DisplayName,
    string TypeName,
    string MethodName,
    string? Parameters,
    TestOutcome Outcome,
    double DurationSeconds,
    string? ExceptionType,
    string? FailureMessage,
    string? StackTrace,
    string? Expected,
    string? Actual,
    string? SkipReason,
    string? Output)
{
    public string FullyQualifiedMethodName =>
        string.IsNullOrWhiteSpace(TypeName)
            ? MethodName
            : $"{TypeName}.{MethodName}";
}

public sealed record ParsedAssemblyReport(
    string AssemblyName,
    int Total,
    int Passed,
    int Failed,
    int Skipped,
    int Errors,
    double TimeSeconds,
    IReadOnlyList<string> AssemblyErrors,
    IReadOnlyList<ParsedTestResult> Tests);

public sealed record CultureRunResult(
    string Culture,
    int PassNumber,
    string CommandLine,
    int ExitCode,
    double ElapsedSeconds,
    int Total,
    int Passed,
    int Failed,
    int Skipped,
    int Errors,
    IReadOnlyList<ParsedTestResult> Tests);

public sealed record CultureTestOutcome(
    string Culture,
    TestOutcome Pass1Outcome,
    TestOutcome? Pass2Outcome,
    double DurationSeconds,
    string? ExceptionType,
    string? FailureMessage,
    string? Expected,
    string? Actual,
    string? SkipReason,
    string? Output,
    string? Pass2FailureMessage,
    string? Pass2Expected,
    string? Pass2Actual);

public sealed record TestComparisonResult(
    string MatchKey,
    string? TestId,
    string DisplayName,
    string TypeName,
    string MethodName,
    string FullyQualifiedMethodName,
    string? Parameters,
    TestCategory Category,
    IReadOnlyList<string> PassingCultures,
    IReadOnlyList<string> FailingCultures,
    IReadOnlyList<string> SkippedCultures,
    IReadOnlyList<string> NotRunCultures,
    IReadOnlyList<string> InconsistentCultures,
    IReadOnlyDictionary<string, CultureTestOutcome> ResultsByCulture,
    IReadOnlyDictionary<string, string> RerunCommands);

public sealed record ReportSummary(
    int TotalTests,
    int PassedEverywhere,
    int CultureDependent,
    int AlwaysFailing,
    int Skipped,
    int InconsistentOnRerun,
    int AmbiguousMatch,
    int ComparisonEntries);

public sealed record CultureRunSummary(
    string Culture,
    int PassNumber,
    string CommandLine,
    int ExitCode,
    double ElapsedSeconds,
    int Total,
    int Passed,
    int Failed,
    int Skipped,
    int Errors);

public sealed record CultureGuardReport(
    string SchemaVersion,
    string ToolVersion,
    DateTimeOffset TimestampUtc,
    string ProjectPath,
    string TargetFramework,
    string TargetAssemblyPath,
    string Configuration,
    IReadOnlyList<string> Cultures,
    bool RerunEnabled,
    ReportSummary Summary,
    IReadOnlyList<CultureRunSummary> CultureRuns,
    IReadOnlyList<TestComparisonResult> Tests,
    TestRunnerKind RunnerKind = TestRunnerKind.XunitV3Cli,
    TestFrameworkKind FrameworkKind = TestFrameworkKind.XunitV3);
