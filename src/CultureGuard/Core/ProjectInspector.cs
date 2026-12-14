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

    public static string ResolveProjectFile(string inputPath)
    {
        string fullPath = Path.GetFullPath(inputPath);

        if (Directory.Exists(fullPath))
        {
            string[] csprojFiles = Directory.GetFiles(fullPath, "*.csproj", SearchOption.TopDirectoryOnly);
            if (csprojFiles.Length == 0)
            {
                throw new CultureGuardException(
                    CultureGuardErrorCode.ProjectNotFound,
                    $"Klasörde .csproj dosyası bulunamadı: '{fullPath}'.");
            }

            if (csprojFiles.Length > 1)
            {
                throw new CultureGuardException(
                    CultureGuardErrorCode.InvalidArguments,
                    $"Klasörde birden fazla .csproj dosyası bulundu ({csprojFiles.Length}). Lütfen doğrudan .csproj yolunu verin.");
            }

            return csprojFiles[0];
        }

        if (!File.Exists(fullPath))
        {
            throw new CultureGuardException(
                CultureGuardErrorCode.ProjectNotFound,
                $"Proje dosyası bulunamadı: '{fullPath}'.");
        }

        if (!fullPath.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase))
        {
            throw new CultureGuardException(
                CultureGuardErrorCode.InvalidArguments,
                $"Yalnızca .csproj dosyası desteklenir: '{fullPath}'.");
        }

        return fullPath;
    }

    public async Task<ProjectMetadata> InspectAsync(CliOptions options, CancellationToken cancellationToken = default)
    {
        string projectPath = ResolveProjectFile(options.ProjectPath);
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
                Timeout: TimeSpan.FromSeconds(options.TimeoutSeconds)),
            cancellationToken);

        if (result.ExitCode != 0)
        {
            throw new CultureGuardException(
                CultureGuardErrorCode.RunnerError,
                $"MSBuild proje özellikleri okunamadı (çıkış kodu {result.ExitCode}): '{projectPath}'.",
                CombineOutput(result.StandardOutput, result.StandardError));
        }

        MsBuildEvaluationResult evaluation = ParseMsBuildEvaluationJson(result.StandardOutput);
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
                    $"Proje birden fazla hedef framework içeriyor ({targetFrameworks}). Tek hedef framework seçmek için '--framework <tfm>' kullanın.");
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
                $"Projenin TargetFramework özelliği çözümlenemedi: '{projectPath}'.");
        }

        string outputType = props.GetValueOrDefault("OutputType", string.Empty).Trim();
        (TestRunnerKind runnerKind, TestFrameworkKind frameworkKind, bool usesMtp) = ClassifyRunner(
            projectPath,
            targetFramework,
            props,
            evaluation.PackageReferences);

        string targetPath = props.GetValueOrDefault("TargetPath", string.Empty).Trim();
        if (string.IsNullOrEmpty(targetPath))
        {
            throw new CultureGuardException(
                CultureGuardErrorCode.RunnerError,
                $"Projenin TargetPath özelliği boş döndü: '{projectPath}'.");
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
        IReadOnlySet<string> packageReferences)
    {
        string usingSdk = props.GetValueOrDefault("UsingMicrosoftNETSdk", string.Empty).Trim();
        if (string.Equals(usingSdk, "false", StringComparison.OrdinalIgnoreCase))
        {
            throw new CultureGuardException(
                CultureGuardErrorCode.UnsupportedRunner,
                $"Yalnız SDK tabanlı .NET projeleri desteklenir: '{projectPath}'.");
        }

        bool hasXunitV3 = packageReferences.Contains("xunit.v3")
            || packageReferences.Contains("xunit.v3.core")
            || packageReferences.Contains("xunit.v3.mtp-v1")
            || packageReferences.Contains("xunit.v3.mtp-v2");

        bool usesMtp = IsTrue(props, "UseMicrosoftTestingPlatformRunner")
            || IsTrue(props, "EnableMSTestRunner")
            || IsTrue(props, "EnableNUnitRunner")
            // xunit.v3 sets IsTestingPlatformApplication even for its standalone CLI.
            || (IsTrue(props, "IsTestingPlatformApplication") && !hasXunitV3);

        if (usesMtp)
        {
            throw new CultureGuardException(
                CultureGuardErrorCode.UnsupportedRunner,
                "Hedef projede Microsoft.Testing.Platform çalıştırıcısı etkin. CultureGuard yalnızca xUnit v3 yerel CLI ve Microsoft.NET.Test.Sdk tabanlı klasik VSTest çalıştırıcısını destekler.");
        }

        string outputType = props.GetValueOrDefault("OutputType", string.Empty).Trim();
        bool isExe = string.Equals(outputType, "Exe", StringComparison.OrdinalIgnoreCase);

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
                    $"xUnit v3 test projesi çalıştırılabilir değil (OutputType='{outputType}', beklenen='Exe').",
                    "xUnit v3 yerel CLI çalıştırıcısı '<OutputType>Exe</OutputType>' gerektirir.");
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
                    $"Klasik VSTest çalıştırıcısı için Microsoft.NET.Test.Sdk paketi gereklidir: '{projectPath}'.",
                    "xUnit v2, NUnit ve MSTest projelerinin Microsoft.NET.Test.Sdk kullanarak SDK tabanlı net8.0+ VSTest hedeflemesi gerekir.");
            }

            string tfIdentifier = props.GetValueOrDefault("TargetFrameworkIdentifier", string.Empty).Trim();
            string tfVersion = props.GetValueOrDefault("TargetFrameworkVersion", string.Empty).Trim();

            if (!IsSupportedVsTestTargetFramework(targetFramework, tfIdentifier, tfVersion))
            {
                throw new CultureGuardException(
                    CultureGuardErrorCode.UnsupportedRunner,
                    $"Klasik VSTest desteği yalnızca SDK tabanlı net8.0 ve üstü hedefler için desteklenir (mevcut hedef: '{targetFramework}').",
                    "net48 / netstandard / net6.0 / net7.0 hedefleri bu çalıştırıcıda desteklenmez.");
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
            $"Hedef proje desteklenen bir test projesi değil (OutputType='{outputType}', TargetFramework='{targetFramework}').",
            "CultureGuard, xUnit v3 yerel CLI (<OutputType>Exe</OutputType>) veya SDK tabanlı net8.0+ Microsoft.NET.Test.Sdk kullanan klasik VSTest (xUnit v2, NUnit, MSTest) projelerini destekler.");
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
        if (options.NoBuild)
        {
            if (!File.Exists(metadata.TargetPath))
            {
                throw new CultureGuardException(
                    CultureGuardErrorCode.BuildFailed,
                    $"--no-build verildi ancak derlenmiş test derlemesi bulunamadı: '{metadata.TargetPath}'.");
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
                Timeout: TimeSpan.FromSeconds(Math.Max(options.TimeoutSeconds, 180))),
            cancellationToken);

        if (result.ExitCode != 0)
        {
            throw new CultureGuardException(
                CultureGuardErrorCode.BuildFailed,
                $"Test projesi derlenemedi (çıkış kodu {result.ExitCode}): '{metadata.ProjectPath}'.",
                CombineOutput(result.StandardOutput, result.StandardError));
        }

        if (!File.Exists(metadata.TargetPath))
        {
            throw new CultureGuardException(
                CultureGuardErrorCode.BuildFailed,
                $"Derleme tamamlandı ancak TargetPath bulunamadı: '{metadata.TargetPath}'.");
        }
    }

    internal static Dictionary<string, string> ParseMsBuildPropertiesJson(string stdout) =>
        ParseMsBuildEvaluationJson(stdout).Properties;

    internal static MsBuildEvaluationResult ParseMsBuildEvaluationJson(string stdout)
    {
        int start = stdout.IndexOf('{');
        int end = stdout.LastIndexOf('}');
        if (start < 0 || end <= start)
        {
            throw new CultureGuardException(
                CultureGuardErrorCode.RunnerError,
                "MSBuild özellik çıktısı JSON biçiminde ayrıştırılamadı.",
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
                    "MSBuild JSON çıktısında 'Properties' nesnesi bulunamadı.",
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

            if (hasItems
                && itemsElement.TryGetProperty("PackageReference", out JsonElement pkgArray)
                && pkgArray.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement item in pkgArray.EnumerateArray())
                {
                    if (item.ValueKind == JsonValueKind.Object
                        && item.TryGetProperty("Identity", out JsonElement identityEl))
                    {
                        string? identity = identityEl.GetString()?.Trim();
                        if (!string.IsNullOrWhiteSpace(identity))
                        {
                            packages.Add(identity);
                        }
                    }
                }
            }

            return new MsBuildEvaluationResult(dict, packages, hasItems);
        }
        catch (JsonException ex)
        {
            throw new CultureGuardException(
                CultureGuardErrorCode.RunnerError,
                "MSBuild JSON çıktısı geçersiz.",
                ex.Message,
                ex);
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
