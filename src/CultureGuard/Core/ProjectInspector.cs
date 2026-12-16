using System.Globalization;
using System.Text.Json;
using CultureGuard.Cli;
using CultureGuard.Models;

namespace CultureGuard.Core;

public sealed class ProjectInspector
{
    private readonly IProcessRunner _processRunner;

    internal sealed record MsBuildEvaluationResult(
        Dictionary<string, string> Properties,
        HashSet<string> PackageReferences,
        bool HasItemsSection);

    public ProjectInspector(IProcessRunner processRunner)
    {
        _processRunner = processRunner;
    }

    public static string ResolveProjectFile(string inputPath, CliLanguage language = CliLanguage.En)
    {
        string fullPath = Path.GetFullPath(inputPath);

        if (Directory.Exists(fullPath))
        {
            string[] csprojFiles = Directory.GetFiles(fullPath, "*.csproj", SearchOption.TopDirectoryOnly);
            if (csprojFiles.Length == 0)
            {
                throw new CultureGuardException(
                    CultureGuardErrorCode.ProjectNotFound,
                    CliMessages.NoCsprojInDirectory(language, fullPath));
            }

            if (csprojFiles.Length > 1)
            {
                throw new CultureGuardException(
                    CultureGuardErrorCode.InvalidArguments,
                    CliMessages.MultipleCsprojInDirectory(language, csprojFiles.Length));
            }

            return csprojFiles[0];
        }

        if (!File.Exists(fullPath))
        {
            throw new CultureGuardException(
                CultureGuardErrorCode.ProjectNotFound,
                CliMessages.ProjectFileNotFound(language, fullPath));
        }

        if (!fullPath.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase))
        {
            throw new CultureGuardException(
                CultureGuardErrorCode.InvalidArguments,
                CliMessages.OnlyCsprojSupported(language, fullPath));
        }

        return fullPath;
    }

    public async Task<ProjectMetadata> InspectAsync(CliOptions options, CancellationToken cancellationToken = default)
    {
        CliLanguage language = options.Language;
        string projectPath = ResolveProjectFile(options.ProjectPath, language);
        string projectDir = Path.GetDirectoryName(projectPath)!;

        List<string> args =
        [
            "msbuild",
            projectPath,
            "-nologo",
            "-getProperty:TargetPath",
            "-getProperty:TargetFramework",
            "-getProperty:TargetFrameworks",
            "-getProperty:TargetFrameworkIdentifier",
            "-getProperty:TargetFrameworkVersion",
            "-getProperty:OutputType",
            "-getProperty:UseMicrosoftTestingPlatformRunner",
            "-getProperty:EnableMSTestRunner",
            "-getProperty:EnableNUnitRunner",
            "-getProperty:IsTestProject",
            "-getProperty:IsTestingPlatformApplication",
            "-getProperty:UsingMicrosoftNETSdk",
            "-getProperty:AssemblyName",
            "-getItem:PackageReference",
            "-getItem:GlobalPackageReference",
            $"-p:Configuration={options.Configuration}"
        ];

        if (!string.IsNullOrWhiteSpace(options.TargetFramework))
        {
            args.Add($"-p:TargetFramework={options.TargetFramework}");
        }

        ProcessRunResult result = await _processRunner.RunAsync(
            new ProcessRunRequest(
                FileName: "dotnet",
                Arguments: args,
                WorkingDirectory: projectDir,
                Timeout: TimeSpan.FromSeconds(options.TimeoutSeconds),
                Language: language),
            cancellationToken);

        if (result.ExitCode != 0)
        {
            string combined = CombineOutput(result.StandardOutput, result.StandardError);
            if (SdkResolutionDiagnostics.TryFormatFriendlyError(
                projectPath,
                result.ExitCode,
                combined,
                language,
                out string sdkMessage,
                out string sdkDetails))
            {
                throw new CultureGuardException(
                    CultureGuardErrorCode.RunnerError,
                    sdkMessage,
                    sdkDetails);
            }

            throw new CultureGuardException(
                CultureGuardErrorCode.RunnerError,
                CliMessages.MsBuildEvaluationFailed(language, result.ExitCode, projectPath),
                combined);
        }

        MsBuildEvaluationResult evaluation = ParseMsBuildEvaluationJson(result.StandardOutput, language);
        Dictionary<string, string> props = evaluation.Properties;

        string targetFrameworks = props.GetValueOrDefault("TargetFrameworks", string.Empty).Trim();
        string targetFramework = props.GetValueOrDefault("TargetFramework", string.Empty).Trim();

        if (!string.IsNullOrEmpty(targetFrameworks))
        {
            string[] tfms = targetFrameworks.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (tfms.Length > 1 && string.IsNullOrWhiteSpace(options.TargetFramework))
            {
                throw new CultureGuardException(
                    CultureGuardErrorCode.MultipleTargetFrameworks,
                    CliMessages.MultipleTargetFrameworks(language, targetFrameworks));
            }

            if (string.IsNullOrEmpty(targetFramework) && tfms.Length == 1)
            {
                targetFramework = tfms[0];
            }
        }

        if (string.IsNullOrEmpty(targetFramework))
        {
            throw new CultureGuardException(
                CultureGuardErrorCode.MultipleTargetFrameworks,
                CliMessages.TargetFrameworkUnresolved(language, projectPath));
        }

        string outputType = props.GetValueOrDefault("OutputType", string.Empty).Trim();
        (TestRunnerKind runnerKind, TestFrameworkKind frameworkKind, bool usesMtp) = ClassifyRunner(
            projectPath,
            targetFramework,
            props,
            evaluation.PackageReferences,
            language);

        string targetPath = props.GetValueOrDefault("TargetPath", string.Empty).Trim();
        if (string.IsNullOrEmpty(targetPath))
        {
            throw new CultureGuardException(
                CultureGuardErrorCode.RunnerError,
                CliMessages.TargetPathEmpty(language, projectPath));
        }

        string assemblyName = props.GetValueOrDefault("AssemblyName", Path.GetFileNameWithoutExtension(targetPath)).Trim();

        return new ProjectMetadata(
            ProjectPath: projectPath,
            AssemblyName: assemblyName,
            TargetFramework: targetFramework,
            TargetPath: targetPath,
            OutputType: outputType,
            UsesMicrosoftTestingPlatformRunner: usesMtp,
            RunnerKind: runnerKind,
            FrameworkKind: frameworkKind);
    }

    internal static (TestRunnerKind RunnerKind, TestFrameworkKind FrameworkKind, bool UsesMtp) ClassifyRunner(
        string projectPath,
        string targetFramework,
        IReadOnlyDictionary<string, string> props,
        IReadOnlySet<string> packageReferences,
        CliLanguage language = CliLanguage.En)
    {
        string usingSdk = props.GetValueOrDefault("UsingMicrosoftNETSdk", string.Empty).Trim();
        if (string.Equals(usingSdk, "false", StringComparison.OrdinalIgnoreCase))
        {
            throw new CultureGuardException(
                CultureGuardErrorCode.UnsupportedRunner,
                CliMessages.OnlySdkProjectsSupported(language, projectPath));
        }

        bool hasXunitV3 = packageReferences.Contains("xunit.v3")
            || packageReferences.Contains("xunit.v3.core")
            || packageReferences.Contains("xunit.v3.mtp-v1")
            || packageReferences.Contains("xunit.v3.mtp-v2");

        bool hasTUnit = packageReferences.Contains("TUnit")
            || packageReferences.Contains("TUnit.Engine");

        string outputType = props.GetValueOrDefault("OutputType", string.Empty).Trim();
        bool isExe = string.Equals(outputType, "Exe", StringComparison.OrdinalIgnoreCase);

        bool enableMsTestRunner = IsTrue(props, "EnableMSTestRunner");
        bool enableNUnitRunner = IsTrue(props, "EnableNUnitRunner");

        // Native TUnit Microsoft.Testing.Platform runner (net8.0+, OutputType=Exe).
        if (hasTUnit && !hasXunitV3 && !enableMsTestRunner && !enableNUnitRunner)
        {
            if (!isExe)
            {
                throw new CultureGuardException(
                    CultureGuardErrorCode.UnsupportedRunner,
                    CliMessages.TUnitNotExecutable(language, outputType),
                    CliMessages.TUnitNotExecutableDetails(language));
            }

            string tfIdentifier = props.GetValueOrDefault("TargetFrameworkIdentifier", string.Empty).Trim();
            string tfVersion = props.GetValueOrDefault("TargetFrameworkVersion", string.Empty).Trim();

            if (!IsSupportedVsTestTargetFramework(targetFramework, tfIdentifier, tfVersion))
            {
                throw new CultureGuardException(
                    CultureGuardErrorCode.UnsupportedRunner,
                    CliMessages.TUnitUnsupportedTargetFramework(language, targetFramework),
                    CliMessages.TUnitUnsupportedTargetFrameworkDetails(language));
            }

            return (TestRunnerKind.MicrosoftTestingPlatform, TestFrameworkKind.TUnit, true);
        }

        bool usesMtp = IsTrue(props, "UseMicrosoftTestingPlatformRunner")
            || enableMsTestRunner
            || enableNUnitRunner
            // xunit.v3 sets IsTestingPlatformApplication even for its standalone CLI.
            || (IsTrue(props, "IsTestingPlatformApplication") && !hasXunitV3);

        if (usesMtp)
        {
            throw new CultureGuardException(
                CultureGuardErrorCode.UnsupportedRunner,
                CliMessages.MtpRunnerUnsupported(language));
        }

        bool hasXunitV2 = !hasXunitV3 && (packageReferences.Contains("xunit") || packageReferences.Contains("xunit.core"));
        bool hasNUnit = packageReferences.Contains("NUnit") || packageReferences.Contains("NUnit3TestAdapter");
        bool hasMSTest = packageReferences.Contains("MSTest")
            || packageReferences.Contains("MSTest.TestFramework")
            || packageReferences.Contains("MSTest.TestAdapter");

        bool isTestProject = IsTrue(props, "IsTestProject");
        bool hasTestSdk = packageReferences.Contains("Microsoft.NET.Test.Sdk")
            || packageReferences.Contains("MSTest")
            || isTestProject;

        // xUnit v3 keeps using its native in-process CLI runner.
        if (hasXunitV3)
        {
            if (!isExe)
            {
                throw new CultureGuardException(
                    CultureGuardErrorCode.UnsupportedRunner,
                    CliMessages.XunitV3NotExecutable(language, outputType),
                    CliMessages.XunitV3NotExecutableDetails(language));
            }

            return (TestRunnerKind.XunitV3Cli, TestFrameworkKind.XunitV3, false);
        }

        // Classic VSTest projects (xUnit v2, NUnit, MSTest, or generic Microsoft.NET.Test.Sdk suites on net8.0+).
        if (hasXunitV2 || hasNUnit || hasMSTest || hasTestSdk)
        {
            if (!hasTestSdk)
            {
                throw new CultureGuardException(
                    CultureGuardErrorCode.UnsupportedRunner,
                    CliMessages.VsTestMissingTestSdk(language, projectPath),
                    CliMessages.VsTestMissingTestSdkDetails(language));
            }

            string tfIdentifier = props.GetValueOrDefault("TargetFrameworkIdentifier", string.Empty).Trim();
            string tfVersion = props.GetValueOrDefault("TargetFrameworkVersion", string.Empty).Trim();

            if (!IsSupportedVsTestTargetFramework(targetFramework, tfIdentifier, tfVersion))
            {
                throw new CultureGuardException(
                    CultureGuardErrorCode.UnsupportedRunner,
                    CliMessages.VsTestUnsupportedTargetFramework(language, targetFramework),
                    CliMessages.VsTestUnsupportedTargetFrameworkDetails(language));
            }

            TestFrameworkKind frameworkKind = hasXunitV2
                ? TestFrameworkKind.XunitV2
                : hasNUnit
                    ? TestFrameworkKind.NUnit
                    : hasMSTest
                        ? TestFrameworkKind.MSTest
                        : TestFrameworkKind.VsTestGeneric;

            return (TestRunnerKind.VsTest, frameworkKind, false);
        }

        // Backward compatibility for xUnit v3 projects where PackageReference is transitive or omitted in unit-test mocks.
        if (isExe)
        {
            return (TestRunnerKind.XunitV3Cli, TestFrameworkKind.XunitV3, false);
        }

        throw new CultureGuardException(
            CultureGuardErrorCode.UnsupportedRunner,
            CliMessages.UnsupportedTestProject(language, outputType, targetFramework),
            CliMessages.UnsupportedTestProjectDetails(language));
    }

    internal static bool IsSupportedVsTestTargetFramework(
        string targetFramework,
        string? targetFrameworkIdentifier,
        string? targetFrameworkVersion)
    {
        if (!string.IsNullOrWhiteSpace(targetFrameworkIdentifier)
            && !string.Equals(targetFrameworkIdentifier, ".NETCoreApp", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (TryParseVersionMajor(targetFrameworkVersion, out int propMajor))
        {
            return propMajor >= 8;
        }

        if (string.IsNullOrWhiteSpace(targetFramework))
        {
            return false;
        }

        string tfm = targetFramework.Trim();
        int dashIndex = tfm.IndexOf('-');
        string baseTfm = dashIndex > 0 ? tfm[..dashIndex] : tfm;

        if (!baseTfm.StartsWith("net", StringComparison.OrdinalIgnoreCase)
            || baseTfm.StartsWith("netstandard", StringComparison.OrdinalIgnoreCase)
            || baseTfm.StartsWith("netcoreapp", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        string versionPart = baseTfm[3..];
        int dotIndex = versionPart.IndexOf('.');
        if (dotIndex <= 0)
        {
            // Legacy .NET Framework TFMs such as net48, net472 have no dot.
            return false;
        }

        return int.TryParse(versionPart[..dotIndex], NumberStyles.Integer, CultureInfo.InvariantCulture, out int major)
            && major >= 8;
    }

    private static bool TryParseVersionMajor(string? rawVersion, out int major)
    {
        major = 0;
        if (string.IsNullOrWhiteSpace(rawVersion))
        {
            return false;
        }

        string trimmed = rawVersion.Trim();
        if (trimmed.StartsWith('v') || trimmed.StartsWith('V'))
        {
            trimmed = trimmed[1..];
        }

        int dotIndex = trimmed.IndexOf('.');
        string majorPart = dotIndex > 0 ? trimmed[..dotIndex] : trimmed;
        return int.TryParse(majorPart, NumberStyles.Integer, CultureInfo.InvariantCulture, out major);
    }

    private static bool IsTrue(IReadOnlyDictionary<string, string> props, string name) =>
        props.TryGetValue(name, out string? value)
        && string.Equals(value.Trim(), "true", StringComparison.OrdinalIgnoreCase);

    public async Task BuildAsync(ProjectMetadata metadata, CliOptions options, CancellationToken cancellationToken = default)
    {
        CliLanguage language = options.Language;
        if (options.NoBuild)
        {
            if (!File.Exists(metadata.TargetPath))
            {
                throw new CultureGuardException(
                    CultureGuardErrorCode.BuildFailed,
                    CliMessages.NoBuildMissingTargetAssembly(language, metadata.TargetPath));
            }
            return;
        }

        string projectDir = Path.GetDirectoryName(metadata.ProjectPath)!;
        List<string> args =
        [
            "build",
            metadata.ProjectPath,
            "-c",
            options.Configuration,
            "--nologo"
        ];

        if (!string.IsNullOrWhiteSpace(options.TargetFramework))
        {
            args.Add("-f");
            args.Add(options.TargetFramework);
        }

        ProcessRunResult result = await _processRunner.RunAsync(
            new ProcessRunRequest(
                FileName: "dotnet",
                Arguments: args,
                WorkingDirectory: projectDir,
                Timeout: TimeSpan.FromSeconds(Math.Max(options.TimeoutSeconds, 180)),
                Language: language),
            cancellationToken);

        if (result.ExitCode != 0)
        {
            string combined = CombineOutput(result.StandardOutput, result.StandardError);
            if (SdkResolutionDiagnostics.TryFormatFriendlyError(
                metadata.ProjectPath,
                result.ExitCode,
                combined,
                language,
                out string sdkMessage,
                out string sdkDetails))
            {
                throw new CultureGuardException(
                    CultureGuardErrorCode.BuildFailed,
                    sdkMessage,
                    sdkDetails);
            }

            throw new CultureGuardException(
                CultureGuardErrorCode.BuildFailed,
                CliMessages.BuildFailed(language, result.ExitCode, metadata.ProjectPath),
                combined);
        }

        if (!File.Exists(metadata.TargetPath))
        {
            throw new CultureGuardException(
                CultureGuardErrorCode.BuildFailed,
                CliMessages.BuildMissingTargetPath(language, metadata.TargetPath));
        }
    }

    internal static Dictionary<string, string> ParseMsBuildPropertiesJson(string stdout, CliLanguage language = CliLanguage.En) =>
        ParseMsBuildEvaluationJson(stdout, language).Properties;

    internal static MsBuildEvaluationResult ParseMsBuildEvaluationJson(string stdout, CliLanguage language = CliLanguage.En)
    {
        int start = stdout.IndexOf('{');
        int end = stdout.LastIndexOf('}');
        if (start < 0 || end <= start)
        {
            throw new CultureGuardException(
                CultureGuardErrorCode.RunnerError,
                CliMessages.MsBuildJsonParseFailed(language),
                stdout);
        }

        string json = stdout[start..(end + 1)];
        try
        {
            using JsonDocument doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("Properties", out JsonElement propsElement)
                || propsElement.ValueKind != JsonValueKind.Object)
            {
                throw new CultureGuardException(
                    CultureGuardErrorCode.RunnerError,
                    CliMessages.MsBuildJsonMissingProperties(language),
                    json);
            }

            Dictionary<string, string> dict = new(StringComparer.OrdinalIgnoreCase);
            foreach (JsonProperty prop in propsElement.EnumerateObject())
            {
                dict[prop.Name] = prop.Value.GetString() ?? string.Empty;
            }

            HashSet<string> packages = new(StringComparer.OrdinalIgnoreCase);
            bool hasItems = doc.RootElement.TryGetProperty("Items", out JsonElement itemsElement)
                && itemsElement.ValueKind == JsonValueKind.Object;

            if (hasItems)
            {
                ReadItemIdentities(itemsElement, "PackageReference", packages);
                ReadItemIdentities(itemsElement, "GlobalPackageReference", packages);
            }

            return new MsBuildEvaluationResult(dict, packages, hasItems);
        }
        catch (JsonException ex)
        {
            throw new CultureGuardException(
                CultureGuardErrorCode.RunnerError,
                CliMessages.MsBuildJsonInvalid(language),
                ex.Message,
                ex);
        }
    }

    private static void ReadItemIdentities(JsonElement itemsElement, string itemGroupName, HashSet<string> destination)
    {
        if (!itemsElement.TryGetProperty(itemGroupName, out JsonElement itemArray)
            || itemArray.ValueKind != JsonValueKind.Array)
        {
            return;
        }

        foreach (JsonElement item in itemArray.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.Object
                && item.TryGetProperty("Identity", out JsonElement identityEl))
            {
                string? identity = identityEl.GetString()?.Trim();
                if (!string.IsNullOrWhiteSpace(identity))
                {
                    destination.Add(identity);
                }
            }
        }
    }

    private static string CombineOutput(string stdout, string stderr)
    {
        List<string> parts = [];
        if (!string.IsNullOrWhiteSpace(stdout))
        {
            parts.Add(stdout.Trim());
        }
        if (!string.IsNullOrWhiteSpace(stderr))
        {
            parts.Add(stderr.Trim());
        }
        return string.Join(Environment.NewLine, parts);
    }
}
