using System.Text.Json.Serialization;

namespace CultureGuard.Models;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum TestRunnerKind
{
    XunitV3Cli,
    VsTest
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum TestFrameworkKind
{
    XunitV3,
    XunitV2,
    NUnit,
    MSTest,
    VsTestGeneric
}

public sealed record ProjectMetadata(
    string ProjectPath,
    string AssemblyName,
    string TargetFramework,
    string TargetPath,
    string OutputType,
    bool UsesMicrosoftTestingPlatformRunner,
    TestRunnerKind RunnerKind = TestRunnerKind.XunitV3Cli,
    TestFrameworkKind FrameworkKind = TestFrameworkKind.XunitV3);
