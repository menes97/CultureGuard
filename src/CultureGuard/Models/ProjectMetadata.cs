using System.Text.Json.Serialization;

namespace CultureGuard.Models;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum TestRunnerKind
{
    XunitV3Cli,
    VsTest,
    MicrosoftTestingPlatform
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum TestFrameworkKind
{
    XunitV3,
    XunitV2,
    NUnit,
    MSTest,
    VsTestGeneric,
    TUnit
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
