using System.Text.Json;
using System.Xml.Linq;
using CultureGuard.Cli;
using CultureGuard.Core;
using CultureGuard.Models;
using Xunit;

namespace CultureGuard.Tests;

public sealed class LocalizationAndPackagingTests
{
    private sealed class AsyncOnlyWriter : StringWriter
    {
        public override void WriteLine(string? value) =>
            throw new InvalidOperationException("Synchronous output is not supported.");

        public override async Task WriteLineAsync(string? value)
        {
            await Task.Yield();
            base.WriteLine(value);
        }
    }

    [Theory]
    [InlineData("--version", 0)]
    [InlineData("--help", 0)]
    [InlineData("--unknown", 2)]
    public async Task ProgramRun_WritesToAsyncOnlyStreams(string argument, int expectedExit)
    {
        using var stdout = new AsyncOnlyWriter();
        using var stderr = new AsyncOnlyWriter();
        int exit = await Program.RunAsync([argument], stdout, stderr, new FakeSimpleRunner(),
            TestContext.Current.CancellationToken);

        Assert.Equal(expectedExit, exit);
        Assert.NotEmpty((exit == 0 ? stdout : stderr).ToString());
        Assert.Empty((exit == 0 ? stderr : stdout).ToString());
    }

    private sealed class FailingRunner(Exception failure) : IProcessRunner
    {
        public Task<ProcessRunResult> RunAsync(ProcessRunRequest request, CancellationToken cancellationToken = default)
            => Task.FromException<ProcessRunResult>(failure);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ProgramRun_ReportsRunnerErrorsToAsyncStderr(bool knownError)
    {
        Exception failure = knownError
            ? new CultureGuardException(CultureGuardErrorCode.RunnerError, "Runner failed", "Missing SDK")
            : new IOException("Pipe closed");
        string project = Path.Combine(FindCultureGuardRoot(), "src", "CultureGuard", "CultureGuard.csproj");
        using var stdout = new AsyncOnlyWriter();
        using var stderr = new AsyncOnlyWriter();
        int exit = await Program.RunAsync([project], stdout, stderr, new FailingRunner(failure),
            TestContext.Current.CancellationToken);

        Assert.Equal(2, exit);
        Assert.Empty(stdout.ToString());
        Assert.Contains(knownError ? "[CultureGuard:RunnerError]" : "[CultureGuard:UnexpectedError]", stderr.ToString());
        Assert.Contains(knownError ? "Missing SDK" : "Pipe closed", stderr.ToString());
    }

    private static string FindCultureGuardRoot()
    {
        DirectoryInfo? dir = new(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "CultureGuard.sln")))
            {
                return dir.FullName;
            }
            dir = dir.Parent;
        }

        throw new InvalidOperationException("Could not locate CultureGuard.sln root directory.");
    }

    [Fact]
    public async Task ProgramRun_HelpAndVersion_RespectDefaultEnglishAndTurkishFlag()
    {
        FakeSimpleRunner runner = new();

        StringWriter enHelpOut = new();
        StringWriter enHelpErr = new();
        int enExit = await Program.RunAsync(["--help"], enHelpOut, enHelpErr, runner, TestContext.Current.CancellationToken);
        Assert.Equal(0, enExit);
        Assert.Equal(string.Empty, enHelpErr.ToString());
        Assert.Contains("Usage:", enHelpOut.ToString());
        Assert.Contains("--lang <en|tr>", enHelpOut.ToString());

        StringWriter trHelpOut = new();
        StringWriter trHelpErr = new();
        int trExit = await Program.RunAsync(["--lang", "tr", "--help"], trHelpOut, trHelpErr, runner, TestContext.Current.CancellationToken);
        Assert.Equal(0, trExit);
        Assert.Equal(string.Empty, trHelpErr.ToString());
        Assert.Contains("Kullanım:", trHelpOut.ToString());
        Assert.Contains("--lang <en|tr>", trHelpOut.ToString());

        StringWriter versionOut = new();
        StringWriter versionErr = new();
        int verExit = await Program.RunAsync(["--version"], versionOut, versionErr, runner, TestContext.Current.CancellationToken);
        Assert.Equal(0, verExit);
        Assert.Equal($"CultureGuard {CliParser.ToolVersion}", versionOut.ToString().Trim());
        Assert.Equal("0.6.0-preview.1", CliParser.ToolVersion);
    }

    [Fact]
    public async Task ProgramRun_EnglishDefaultAndTurkishLang_PreserveCulturesAndJsonContract()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"cg-lang-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        string fakeCsproj = Path.Combine(tempDir, "FakeLang.csproj");
        string fakeDll = Path.Combine(tempDir, "FakeLang.dll");
        string enJsonPath = Path.Combine(tempDir, "en.json");
        string trJsonPath = Path.Combine(tempDir, "tr.json");
        await File.WriteAllTextAsync(fakeCsproj, "<Project />", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(fakeDll, "stub", TestContext.Current.CancellationToken);

        try
        {
            FakePassingXunitRunner runner = new(fakeDll);

            using var jsonOut = new AsyncOnlyWriter();
            using var jsonErr = new AsyncOnlyWriter();
            int jsonExit = await Program.RunAsync([fakeCsproj, "--no-build", "--json", "-"],
                jsonOut, jsonErr, runner, TestContext.Current.CancellationToken);
            Assert.Equal(0, jsonExit);
            Assert.Empty(jsonErr.ToString());
            using var stdoutReport = JsonDocument.Parse(jsonOut.ToString());
            Assert.Equal(ResultAnalyzer.ReportSchemaVersion, stdoutReport.RootElement.GetProperty("schemaVersion").GetString());

            StringWriter enOut = new();
            StringWriter enErr = new();
            int enExit = await Program.RunAsync(
                [fakeCsproj, "--no-build", "--json", enJsonPath],
                enOut,
                enErr,
                runner,
                TestContext.Current.CancellationToken);

            Assert.Equal(0, enExit);
            Assert.Equal(string.Empty, enErr.ToString());
            string enConsole = enOut.ToString();
            Assert.Contains("Multi-Culture Test Report", enConsole);
            Assert.Contains("Summary", enConsole);
            Assert.Contains("Culture Runs", enConsole);
            Assert.Contains("JSON report written:", enConsole);

            StringWriter trOut = new();
            StringWriter trErr = new();
            int trExit = await Program.RunAsync(
                [fakeCsproj, "--no-build", "--lang", "tr", "--json", trJsonPath],
                trOut,
                trErr,
                runner,
                TestContext.Current.CancellationToken);

            Assert.Equal(0, trExit);
            Assert.Equal(string.Empty, trErr.ToString());
            string trConsole = trOut.ToString();
            Assert.Contains("Çoklu Kültür Test Raporu", trConsole);
            Assert.Contains("Özet", trConsole);
            Assert.Contains("Kültür Koşuları", trConsole);
            Assert.Contains("JSON raporu yazıldı:", trConsole);

            using JsonDocument enDoc = JsonDocument.Parse(await File.ReadAllTextAsync(enJsonPath, TestContext.Current.CancellationToken));
            using JsonDocument trDoc = JsonDocument.Parse(await File.ReadAllTextAsync(trJsonPath, TestContext.Current.CancellationToken));

            Assert.Equal(ResultAnalyzer.ReportSchemaVersion, enDoc.RootElement.GetProperty("schemaVersion").GetString());
            Assert.Equal(ResultAnalyzer.ReportSchemaVersion, trDoc.RootElement.GetProperty("schemaVersion").GetString());
            Assert.Equal(CliParser.ToolVersion, enDoc.RootElement.GetProperty("toolVersion").GetString());
            Assert.Equal(CliParser.ToolVersion, trDoc.RootElement.GetProperty("toolVersion").GetString());

            string[] enCultures = enDoc.RootElement.GetProperty("cultures").EnumerateArray().Select(e => e.GetString() ?? string.Empty).ToArray();
            string[] trCultures = trDoc.RootElement.GetProperty("cultures").EnumerateArray().Select(e => e.GetString() ?? string.Empty).ToArray();
            Assert.Equal<string>(["en-US", "tr-TR", "de-DE", "ar-SA", "th-TH"], enCultures);
            Assert.Equal(enCultures, trCultures);

            Assert.Equal(
                enDoc.RootElement.GetProperty("summary").GetRawText(),
                trDoc.RootElement.GetProperty("summary").GetRawText());
            Assert.Equal(
                enDoc.RootElement.GetProperty("tests").GetRawText(),
                trDoc.RootElement.GetProperty("tests").GetRawText());
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public async Task ProgramRun_InvalidArgumentsErrors_RespectLanguageSelection()
    {
        FakeSimpleRunner runner = new();

        StringWriter enOut = new();
        StringWriter enErr = new();
        int enExit = await Program.RunAsync(["--unknown"], enOut, enErr, runner, TestContext.Current.CancellationToken);
        Assert.Equal(2, enExit);
        Assert.Contains("[CultureGuard:InvalidArguments] Unknown option:", enErr.ToString());

        StringWriter trOut = new();
        StringWriter trErr = new();
        int trExit = await Program.RunAsync(["--unknown", "--lang", "tr"], trOut, trErr, runner, TestContext.Current.CancellationToken);
        Assert.Equal(2, trExit);
        Assert.Contains("[CultureGuard:InvalidArguments] Bilinmeyen seçenek:", trErr.ToString());
    }

    [Fact]
    public void CsprojPackageMetadata_Matches050Preview1AndToolConfiguration()
    {
        string root = FindCultureGuardRoot();
        string csprojPath = Path.Combine(root, "src", "CultureGuard", "CultureGuard.csproj");
        XDocument doc = XDocument.Load(csprojPath);

        string? Prop(string name) => doc.Descendants(name).FirstOrDefault()?.Value.Trim();

        Assert.Equal("true", Prop("PackAsTool"));
        Assert.Equal("cultureguard", Prop("ToolCommandName"));
        Assert.Equal("CultureGuard", Prop("PackageId"));
        Assert.Equal("0.6.0-preview.1", Prop("Version"));
        Assert.Equal(CliParser.ToolVersion, Prop("Version"));
        Assert.Equal("MIT", Prop("PackageLicenseExpression"));
        Assert.Equal("README.md", Prop("PackageReadmeFile"));
        Assert.Equal("true", Prop("SuppressDependenciesWhenPacking"));
        Assert.False(string.IsNullOrWhiteSpace(Prop("Description")));
        Assert.False(string.IsNullOrWhiteSpace(Prop("PackageReleaseNotes")));
        Assert.Empty(doc.Descendants("PackageReference"));
    }

    [Fact]
    public void RootCompositeActionYml_DeclaresRequiredInterfaceAndAvoidsRunInterpolation()
    {
        string root = FindCultureGuardRoot();
        string actionPath = Path.Combine(root, "action.yml");
        Assert.True(File.Exists(actionPath), "Root CultureGuard/action.yml must exist.");

        string content = File.ReadAllText(actionPath);
        Assert.Contains("using: 'composite'", content);
        Assert.Contains("project:", content);
        Assert.Contains("cultures:", content);
        Assert.Contains($"default: '{string.Join(",", CliOptions.DefaultCultures)}'", content);
        Assert.Contains("framework:", content);
        Assert.Contains("report:", content);
        Assert.Contains("shell: pwsh", content);
        Assert.Contains("github.action_path", content);
        Assert.Contains("inputs.project", content);
        Assert.Contains("inputs.cultures", content);
        Assert.Contains("inputs.framework", content);
        Assert.Contains("CultureGuard.csproj", content);

        int runIndex = content.IndexOf("run: |", StringComparison.Ordinal);
        Assert.True(runIndex > 0, "Composite action must contain a pwsh run block.");
        string runScript = content[runIndex..];

        // Security invariant: never interpolate GitHub expressions directly inside the shell script body.
        Assert.DoesNotContain("${{", runScript);
        Assert.Contains("$env:CG_ACTION_PATH", runScript);
        Assert.Contains("$env:CG_PROJECT", runScript);
        Assert.Contains("$env:CG_CULTURES", runScript);
        Assert.Contains("$env:CG_FRAMEWORK", runScript);
        Assert.Contains("exit $exitCode", runScript);
    }

    private sealed class FakeSimpleRunner : IProcessRunner
    {
        public Task<ProcessRunResult> RunAsync(ProcessRunRequest request, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("Process runner should not be invoked for help/version/invalid-args tests.");
    }

    private sealed class FakePassingXunitRunner(string fakeDllPath) : IProcessRunner
    {
        public Task<ProcessRunResult> RunAsync(ProcessRunRequest request, CancellationToken cancellationToken = default)
        {
            if (request.Arguments.Count > 0 && request.Arguments[0] == "msbuild")
            {
                string json = JsonSerializer.Serialize(new
                {
                    Properties = new Dictionary<string, string>
                    {
                        ["TargetPath"] = fakeDllPath,
                        ["TargetFramework"] = "net10.0",
                        ["TargetFrameworks"] = "",
                        ["OutputType"] = "Exe",
                        ["UseMicrosoftTestingPlatformRunner"] = "",
                        ["AssemblyName"] = "FakeLang"
                    }
                });

                return Task.FromResult(new ProcessRunResult("dotnet msbuild", 0, json, string.Empty, 0.01));
            }

            string xmlPath = string.Empty;
            for (int i = 0; i < request.Arguments.Count - 1; i++)
            {
                if (request.Arguments[i] == "-xml")
                {
                    xmlPath = request.Arguments[i + 1];
                    break;
                }
            }

            const string xml = """
                <assemblies schema-version="3">
                  <assembly name="FakeLang.dll" total="1" passed="1" failed="0" skipped="0" errors="0" time="0.01">
                    <collection name="Default" total="1" passed="1" failed="0" skipped="0" time="0.01">
                      <test id="fixed-id-1" name="Fake.Suite.PassesEverywhere" type="Fake.Suite" method="PassesEverywhere" time="0.01" result="Pass" />
                    </collection>
                  </assembly>
                </assemblies>
                """;
            File.WriteAllText(xmlPath, xml);
            return Task.FromResult(new ProcessRunResult("dotnet FakeLang.dll", 0, string.Empty, string.Empty, 0.01));
        }
    }
}
