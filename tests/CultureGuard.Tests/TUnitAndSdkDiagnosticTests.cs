using System.Text.Json;
using System.Xml.Linq;
using CultureGuard.Cli;
using CultureGuard.Core;
using CultureGuard.Models;
using CultureGuard.Reporting;
using Xunit;

namespace CultureGuard.Tests;

public sealed class TUnitAndSdkDiagnosticTests
{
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
    public void ProjectInspector_ClassifyRunner_DetectsTUnitMtpSpecifically_AndPreservesVsTestAndXunitV3()
    {
        // 1. NCalc-style TUnit project (UseMicrosoftTestingPlatformRunner=true + OutputType=Exe + TUnit package)
        (TestRunnerKind tunitRunner, TestFrameworkKind tunitFw, bool tunitMtp) = ProjectInspector.ClassifyRunner(
            "NCalc.Tests.csproj",
            "net10.0",
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["OutputType"] = "Exe",
                ["UseMicrosoftTestingPlatformRunner"] = "true",
                ["IsTestingPlatformApplication"] = "true",
                ["TargetFrameworkIdentifier"] = ".NETCoreApp",
                ["TargetFrameworkVersion"] = "v10.0",
                ["UsingMicrosoftNETSdk"] = "true"
            },
            new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "TUnit", "Microsoft.Extensions.DependencyInjection" });

        Assert.Equal(TestRunnerKind.MicrosoftTestingPlatform, tunitRunner);
        Assert.Equal(TestFrameworkKind.TUnit, tunitFw);
        Assert.True(tunitMtp);

        // 2. Direct TUnit.Engine reference on net8.0 without explicit UseMicrosoftTestingPlatformRunner property
        (TestRunnerKind engineRunner, TestFrameworkKind engineFw, bool engineMtp) = ProjectInspector.ClassifyRunner(
            "DirectTUnitEngine.csproj",
            "net8.0",
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["OutputType"] = "Exe",
                ["IsTestingPlatformApplication"] = "true",
                ["TargetFrameworkIdentifier"] = ".NETCoreApp",
                ["TargetFrameworkVersion"] = "v8.0"
            },
            new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "TUnit.Core", "TUnit.Engine" });

        Assert.Equal(TestRunnerKind.MicrosoftTestingPlatform, engineRunner);
        Assert.Equal(TestFrameworkKind.TUnit, engineFw);
        Assert.True(engineMtp);

        // 3. TUnit.Assertions alone inside a classic VSTest xUnit v2 project MUST remain VSTest
        (TestRunnerKind assertOnlyRunner, TestFrameworkKind assertOnlyFw, bool assertOnlyMtp) = ProjectInspector.ClassifyRunner(
            "XunitWithTUnitAssertions.csproj",
            "net8.0",
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["OutputType"] = "Library",
                ["TargetFrameworkIdentifier"] = ".NETCoreApp",
                ["TargetFrameworkVersion"] = "v8.0"
            },
            new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Microsoft.NET.Test.Sdk", "xunit", "TUnit.Assertions" });

        Assert.Equal(TestRunnerKind.VsTest, assertOnlyRunner);
        Assert.Equal(TestFrameworkKind.XunitV2, assertOnlyFw);
        Assert.False(assertOnlyMtp);

        // 4. Non-TUnit MTP runners remain unsupported
        CultureGuardException mstestMtpEx = Assert.Throws<CultureGuardException>(() =>
            ProjectInspector.ClassifyRunner(
                "MSTestMtp.csproj",
                "net10.0",
                new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["OutputType"] = "Exe",
                    ["EnableMSTestRunner"] = "true"
                },
                new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "MSTest" }));
        Assert.Equal(CultureGuardErrorCode.UnsupportedRunner, mstestMtpEx.Code);

        CultureGuardException nunitMtpEx = Assert.Throws<CultureGuardException>(() =>
            ProjectInspector.ClassifyRunner(
                "NUnitMtp.csproj",
                "net10.0",
                new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["OutputType"] = "Exe",
                    ["EnableNUnitRunner"] = "true"
                },
                new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "NUnit", "NUnit3TestAdapter" }));
        Assert.Equal(CultureGuardErrorCode.UnsupportedRunner, nunitMtpEx.Code);

        CultureGuardException xunitMtpEx = Assert.Throws<CultureGuardException>(() =>
            ProjectInspector.ClassifyRunner(
                "XunitV3Mtp.csproj",
                "net10.0",
                new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["OutputType"] = "Exe",
                    ["UseMicrosoftTestingPlatformRunner"] = "true"
                },
                new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "xunit.v3" }));
        Assert.Equal(CultureGuardErrorCode.UnsupportedRunner, xunitMtpEx.Code);

        // 5. TUnit with OutputType=Library or unsupported TFM (< net8.0 / net48) rejected explicitly
        CultureGuardException nonExeEx = Assert.Throws<CultureGuardException>(() =>
            ProjectInspector.ClassifyRunner(
                "NonExeTUnit.csproj",
                "net10.0",
                new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["OutputType"] = "Library",
                    ["TargetFrameworkIdentifier"] = ".NETCoreApp",
                    ["TargetFrameworkVersion"] = "v10.0"
                },
                new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "TUnit" }));
        Assert.Equal(CultureGuardErrorCode.UnsupportedRunner, nonExeEx.Code);
        Assert.Contains("OutputType", nonExeEx.Message);

        CultureGuardException net7Ex = Assert.Throws<CultureGuardException>(() =>
            ProjectInspector.ClassifyRunner(
                "OldTUnit.csproj",
                "net7.0",
                new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["OutputType"] = "Exe",
                    ["TargetFrameworkIdentifier"] = ".NETCoreApp",
                    ["TargetFrameworkVersion"] = "v7.0"
                },
                new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "TUnit" }));
        Assert.Equal(CultureGuardErrorCode.UnsupportedRunner, net7Ex.Code);

        CultureGuardException net48Ex = Assert.Throws<CultureGuardException>(() =>
            ProjectInspector.ClassifyRunner(
                "LegacyTUnit.csproj",
                "net48",
                new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["OutputType"] = "Exe",
                    ["TargetFrameworkIdentifier"] = ".NETFramework",
                    ["TargetFrameworkVersion"] = "v4.8"
                },
                new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "TUnit" }));
        Assert.Equal(CultureGuardErrorCode.UnsupportedRunner, net48Ex.Code);
    }

    [Fact]
    public void ProjectInspector_ParseMsBuildEvaluationJson_SupportsDirectoryPackagesPropsAndGlobalPackageReference()
    {
        // Case 1: CPM versionless <PackageReference Include="TUnit" /> (version defined in Directory.Packages.props)
        string cpmJson = JsonSerializer.Serialize(new
        {
            Properties = new Dictionary<string, string>
            {
                ["TargetPath"] = "D:\\repo\\test\\NCalc.Tests\\bin\\Debug\\net10.0\\NCalc.Tests.dll",
                ["TargetFramework"] = "net10.0",
                ["TargetFrameworkIdentifier"] = ".NETCoreApp",
                ["TargetFrameworkVersion"] = "v10.0",
                ["OutputType"] = "Exe",
                ["UseMicrosoftTestingPlatformRunner"] = "true",
                ["UsingMicrosoftNETSdk"] = "true"
            },
            Items = new Dictionary<string, object>
            {
                ["PackageReference"] = new[]
                {
                    new { Identity = "TUnit", Version = "" }
                },
                ["GlobalPackageReference"] = Array.Empty<object>()
            }
        });

        ProjectInspector.MsBuildEvaluationResult cpmEval = ProjectInspector.ParseMsBuildEvaluationJson(cpmJson);
        Assert.Contains("TUnit", cpmEval.PackageReferences);
        (TestRunnerKind cpmRunner, TestFrameworkKind cpmFw, bool cpmMtp) = ProjectInspector.ClassifyRunner(
            "NCalc.Tests.csproj",
            "net10.0",
            cpmEval.Properties,
            cpmEval.PackageReferences);
        Assert.Equal(TestRunnerKind.MicrosoftTestingPlatform, cpmRunner);
        Assert.Equal(TestFrameworkKind.TUnit, cpmFw);
        Assert.True(cpmMtp);

        // Case 2: <GlobalPackageReference Include="TUnit" Version="1.63.0" /> in Directory.Packages.props
        string globalPkgJson = JsonSerializer.Serialize(new
        {
            Properties = new Dictionary<string, string>
            {
                ["TargetPath"] = "D:\\repo\\test\\GlobalTUnit\\bin\\Debug\\net10.0\\GlobalTUnit.dll",
                ["TargetFramework"] = "net10.0",
                ["TargetFrameworkIdentifier"] = ".NETCoreApp",
                ["TargetFrameworkVersion"] = "v10.0",
                ["OutputType"] = "Exe",
                ["IsTestingPlatformApplication"] = "true",
                ["UsingMicrosoftNETSdk"] = "true"
            },
            Items = new Dictionary<string, object>
            {
                ["PackageReference"] = Array.Empty<object>(),
                ["GlobalPackageReference"] = new[]
                {
                    new { Identity = "TUnit" }
                }
            }
        });

        ProjectInspector.MsBuildEvaluationResult globalEval = ProjectInspector.ParseMsBuildEvaluationJson(globalPkgJson);
        Assert.Contains("TUnit", globalEval.PackageReferences);
        (TestRunnerKind globalRunner, TestFrameworkKind globalFw, _) = ProjectInspector.ClassifyRunner(
            "GlobalTUnit.csproj",
            "net10.0",
            globalEval.Properties,
            globalEval.PackageReferences);
        Assert.Equal(TestRunnerKind.MicrosoftTestingPlatform, globalRunner);
        Assert.Equal(TestFrameworkKind.TUnit, globalFw);

        // Case 3: Sibling project in same repo where Directory.Packages.props defines PackageVersion=TUnit,
        // but this project only references MSTest -> must stay classic VSTest
        string siblingJson = JsonSerializer.Serialize(new
        {
            Properties = new Dictionary<string, string>
            {
                ["TargetPath"] = "D:\\repo\\test\\Other.Tests\\bin\\Debug\\net10.0\\Other.Tests.dll",
                ["TargetFramework"] = "net10.0",
                ["TargetFrameworkIdentifier"] = ".NETCoreApp",
                ["TargetFrameworkVersion"] = "v10.0",
                ["OutputType"] = "Library",
                ["IsTestProject"] = "true",
                ["UsingMicrosoftNETSdk"] = "true"
            },
            Items = new Dictionary<string, object>
            {
                ["PackageReference"] = new[]
                {
                    new { Identity = "MSTest" }
                },
                ["PackageVersion"] = new[]
                {
                    new { Identity = "TUnit" }
                }
            }
        });

        ProjectInspector.MsBuildEvaluationResult siblingEval = ProjectInspector.ParseMsBuildEvaluationJson(siblingJson);
        Assert.DoesNotContain("TUnit", siblingEval.PackageReferences);
        (TestRunnerKind siblingRunner, TestFrameworkKind siblingFw, _) = ProjectInspector.ClassifyRunner(
            "Other.Tests.csproj",
            "net10.0",
            siblingEval.Properties,
            siblingEval.PackageReferences);
        Assert.Equal(TestRunnerKind.VsTest, siblingRunner);
        Assert.Equal(TestFrameworkKind.MSTest, siblingFw);
    }

    [Fact]
    public void StartupHookSupport_ScopedExactTargetProcess_ValidatesExactAssemblyAndRejectsWrongProcesses()
    {
        string targetDir = Path.Combine(Path.GetTempPath(), "cg-tunit-scope-test");
        string targetDll = Path.Combine(targetDir, "NCalc.Tests.dll");
        string otherDllSameDir = Path.Combine(targetDir, "OtherHelper.dll");
        string sameNameOtherDir = Path.Combine(Path.GetTempPath(), "cg-tunit-other-dir", "NCalc.Tests.dll");
        string hookPath = Path.Combine(Path.GetTempPath(), StartupHookSupport.HookAssemblyFileName);
        string markerPath = Path.Combine(Path.GetTempPath(), "marker.txt");

        Dictionary<string, string?> mtpEnv = StartupHookSupport.BuildEnvironmentVariables(
            hookPath,
            "tr-TR",
            markerPath,
            targetDir,
            _ => null,
            targetAssemblyPath: targetDll);

        Assert.Equal(Path.GetFullPath(targetDll), mtpEnv[StartupHookSupport.TargetAssemblyEnvVar]);
        Assert.Equal("1", mtpEnv[StartupHookSupport.TestingPlatformTelemetryOptOutEnvVar]);
        Assert.Equal("tr-TR", mtpEnv["DOTNET_CLI_UI_LANGUAGE"]);
        Assert.Null(mtpEnv["VSLANG"]);
        Assert.Null(mtpEnv["PreferredUILang"]);

        // VSTest env leaves target assembly unset (removed) so testhost mode stays intact.
        Dictionary<string, string?> vsTestEnv = StartupHookSupport.BuildEnvironmentVariables(
            hookPath,
            "tr-TR",
            markerPath,
            targetDir,
            _ => null);
        Assert.Null(vsTestEnv[StartupHookSupport.TargetAssemblyEnvVar]);

        // Valid exact-assembly marker passes
        StartupHookMarkerData validMarker = StartupHookSupport.ParseMarkerContent($"""
            status=ok
            isTestHost=true
            targetMode=exact-assembly
            pid=1234
            host=NCalc.Tests
            entryAssembly=NCalc.Tests
            entryAssemblyPath={Path.GetFullPath(targetDll)}
            processPath=C:\Program Files\dotnet\dotnet.exe
            baseDirectory={targetDir}
            runtime=.NET 10.0.0
            requestedCulture=tr-TR
            currentCulture=tr-TR
            currentUICulture=tr-TR
            defaultThreadCurrentCulture=tr-TR
            defaultThreadCurrentUICulture=tr-TR
            """);
        StartupHookSupport.ValidateMarker(validMarker, "tr-TR", "diag", CliLanguage.En, expectedTargetAssemblyPath: targetDll);

        // Wrong assembly in same directory rejected
        StartupHookMarkerData wrongAssemblyMarker = validMarker with
        {
            Host = "OtherHelper",
            EntryAssembly = "OtherHelper",
            EntryAssemblyPath = Path.GetFullPath(otherDllSameDir)
        };
        CultureGuardException wrongAsmEx = Assert.Throws<CultureGuardException>(() =>
            StartupHookSupport.ValidateMarker(wrongAssemblyMarker, "tr-TR", "diag", CliLanguage.En, expectedTargetAssemblyPath: targetDll));
        Assert.Equal(CultureGuardErrorCode.RunnerError, wrongAsmEx.Code);

        // Same assembly name in different directory rejected
        StartupHookMarkerData wrongDirMarker = validMarker with
        {
            EntryAssemblyPath = Path.GetFullPath(sameNameOtherDir)
        };
        CultureGuardException wrongDirEx = Assert.Throws<CultureGuardException>(() =>
            StartupHookSupport.ValidateMarker(wrongDirMarker, "tr-TR", "diag", CliLanguage.En, expectedTargetAssemblyPath: targetDll));
        Assert.Equal(CultureGuardErrorCode.RunnerError, wrongDirEx.Code);

        // VSTest testhost marker rejected when exact target assembly is expected
        StartupHookMarkerData wrongModeMarker = validMarker with
        {
            TargetMode = "testhost",
            Host = "testhost",
            EntryAssembly = "testhost"
        };
        CultureGuardException wrongModeEx = Assert.Throws<CultureGuardException>(() =>
            StartupHookSupport.ValidateMarker(wrongModeMarker, "tr-TR", "diag", CliLanguage.En, expectedTargetAssemblyPath: targetDll));
        Assert.Equal(CultureGuardErrorCode.RunnerError, wrongModeEx.Code);

        // Culture mismatch rejected as UnapplicableCulture
        StartupHookMarkerData mismatchMarker = validMarker with { CurrentUICulture = "en-US" };
        CultureGuardException mismatchEx = Assert.Throws<CultureGuardException>(() =>
            StartupHookSupport.ValidateMarker(mismatchMarker, "tr-TR", "diag", CliLanguage.En, expectedTargetAssemblyPath: targetDll));
        Assert.Equal(CultureGuardErrorCode.UnapplicableCulture, mismatchEx.Code);
    }

    [Fact]
    public void Orchestrator_BuildTUnitMtpInvocation_AndTreeNodeFilter_ProduceExpectedArguments()
    {
        (string fileName, List<string> args) = CultureGuardOrchestrator.BuildTUnitMtpInvocation(
            "D:\\demo\\NCalc.Tests.dll",
            "D:\\tmp\\results",
            "results.trx",
            treeNodeFilter: null);

        Assert.Equal("dotnet", fileName);
        Assert.Equal(
            new[]
            {
                "D:\\demo\\NCalc.Tests.dll",
                "--report-trx",
                "--report-trx-filename",
                "results.trx",
                "--results-directory",
                "D:\\tmp\\results"
            },
            args);

        (string filteredFile, List<string> filteredArgs) = CultureGuardOrchestrator.BuildTUnitMtpInvocation(
            "D:\\demo\\NCalc.Tests.dll",
            "D:\\tmp\\results",
            "results.trx",
            treeNodeFilter: "/*/NCalc.Tests/EvaluationTests/ShouldParseDecimal");

        Assert.Equal("dotnet", filteredFile);
        Assert.Contains("--treenode-filter", filteredArgs);
        Assert.Equal("/*/NCalc.Tests/EvaluationTests/ShouldParseDecimal", filteredArgs[^1]);

        Assert.Equal(
            "/*/NCalc.Tests/EvaluationTests/ShouldParseDecimal|/*/NCalc.Tests/StringTests/TurkishI",
            CultureGuardOrchestrator.TryBuildTUnitTreeNodeFilter(
            [
                "NCalc.Tests.EvaluationTests.ShouldParseDecimal",
                "NCalc.Tests.StringTests.TurkishI"
            ]));

        Assert.Equal(
            "/*/*/GlobalSuite/Check",
            CultureGuardOrchestrator.TryBuildTUnitTreeNodeFilter(["GlobalSuite.Check"]));

        // Nested class '+' or unsafe characters safely return null so Pass 2 uses full suite.
        Assert.Null(CultureGuardOrchestrator.TryBuildTUnitTreeNodeFilter(["NCalc.Tests.Outer+Inner.Test"]));
        Assert.Null(CultureGuardOrchestrator.TryBuildTUnitTreeNodeFilter(["NCalc.Tests.Suite.Test(1)"]));
    }

    [Fact]
    public async Task Orchestrator_TUnitMtp_Pass1AndFilteredPass2_ReusesTrx_AndRewritesRerunCommands()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"cg-tunit-ok-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        string fakeCsproj = Path.Combine(tempDir, "NCalc.Tests.csproj");
        string fakeDll = Path.Combine(tempDir, "NCalc.Tests.dll");
        await File.WriteAllTextAsync(fakeCsproj, "<Project />", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(fakeDll, "stub", TestContext.Current.CancellationToken);

        try
        {
            FakeTUnitMtpRunner runner = new(fakeDll, TUnitSimulationMode.FilteredPass2Works);
            CultureGuardOrchestrator orchestrator = new(runner);
            CliOptions options = CliParser.Parse([fakeCsproj, "--cultures", "en-US,tr-TR", "--no-build"]);

            CultureGuardReport report = await orchestrator.ExecuteAsync(options, TestContext.Current.CancellationToken);

            Assert.Equal(TestRunnerKind.MicrosoftTestingPlatform, report.RunnerKind);
            Assert.Equal(TestFrameworkKind.TUnit, report.FrameworkKind);
            Assert.Equal(4, report.Summary.TotalTests);
            Assert.Equal(1, report.Summary.PassedEverywhere);
            Assert.Equal(1, report.Summary.CultureDependent);
            Assert.Equal(1, report.Summary.AlwaysFailing);
            Assert.Equal(1, report.Summary.Skipped);
            Assert.Equal(0, report.Summary.InconsistentOnRerun);

            // Pass 1 (2 runs) + Pass 2 filtered (2 runs) = 4 invocations.
            Assert.Equal(4, runner.TestInvocations);
            Assert.Equal(2, runner.FilteredInvocations);
            Assert.Equal(2, runner.UnfilteredInvocations);
            Assert.Equal(runner.ResultsDirectories.Count, runner.ResultsDirectories.Distinct(StringComparer.OrdinalIgnoreCase).Count());

            TestComparisonResult cultureDep = Assert.Single(report.Tests, t => t.Category == TestCategory.CultureDependent);
            Assert.Equal("TurkishBug", cultureDep.MethodName);
            Assert.Equal("\"FILE\"", cultureDep.ResultsByCulture["tr-TR"].Expected);
            Assert.Equal("\"F\u0130LE\"", cultureDep.ResultsByCulture["tr-TR"].Actual);

            // Rerun command must route through cultureguard, not xUnit v3 flags.
            string rerunCmd = cultureDep.RerunCommands["tr-TR"];
            Assert.StartsWith("cultureguard ", rerunCmd);
            Assert.Contains("--cultures tr-TR", rerunCmd);
            Assert.DoesNotContain("-culture", rerunCmd.Split(' '));

            StringWriter terminal = new();
            TerminalReportWriter.Write(report, terminal, verbose: false, CliLanguage.En);
            Assert.Contains("Microsoft.Testing.Platform (TUnit)", terminal.ToString());
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    [Theory]
    [InlineData(TUnitSimulationMode.FilteredPass2ReturnsExit8ZeroTests)]
    [InlineData(TUnitSimulationMode.FilteredPass2ReturnsExit4InvalidCli)]
    [InlineData(TUnitSimulationMode.FilteredPass2MissesCandidateMethod)]
    public async Task Orchestrator_TUnitMtp_Pass2FilterEdgeCases_FallBackHonestlyToFullSuite(TUnitSimulationMode mode)
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"cg-tunit-fb-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        string fakeCsproj = Path.Combine(tempDir, "NCalc.Tests.csproj");
        string fakeDll = Path.Combine(tempDir, "NCalc.Tests.dll");
        await File.WriteAllTextAsync(fakeCsproj, "<Project />", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(fakeDll, "stub", TestContext.Current.CancellationToken);

        try
        {
            FakeTUnitMtpRunner runner = new(fakeDll, mode);
            CultureGuardOrchestrator orchestrator = new(runner);
            CliOptions options = CliParser.Parse([fakeCsproj, "--cultures", "en-US,tr-TR", "--no-build"]);

            CultureGuardReport report = await orchestrator.ExecuteAsync(options, TestContext.Current.CancellationToken);

            Assert.Equal(TestRunnerKind.MicrosoftTestingPlatform, report.RunnerKind);
            Assert.Equal(TestFrameworkKind.TUnit, report.FrameworkKind);
            Assert.Equal(1, report.Summary.CultureDependent);
            Assert.Equal(1, report.Summary.AlwaysFailing);
            Assert.Equal(0, report.Summary.InconsistentOnRerun);

            // Pass 1 (2 unfiltered) + 1 attempted filtered Pass 2 (triggers fallback) + Pass 2 full (2 unfiltered) = 5.
            Assert.Equal(5, runner.TestInvocations);
            Assert.Equal(1, runner.FilteredInvocations);
            Assert.Equal(4, runner.UnfilteredInvocations);
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    [Theory]
    [InlineData(TUnitSimulationMode.Pass1EmptyExit8NoTrx, CultureGuardErrorCode.EmptyTestSuite)]
    [InlineData(TUnitSimulationMode.Pass1CrashExit1WithTrx, CultureGuardErrorCode.RunnerError)]
    [InlineData(TUnitSimulationMode.Pass1Exit2WithZeroFailedTests, CultureGuardErrorCode.RunnerError)]
    [InlineData(TUnitSimulationMode.Pass1MissingMarker, CultureGuardErrorCode.RunnerError)]
    [InlineData(TUnitSimulationMode.Pass1WrongAssemblyMarker, CultureGuardErrorCode.RunnerError)]
    public async Task Orchestrator_TUnitMtp_ErrorEmptyAndHookFailures_AreReportedHonestly(
        TUnitSimulationMode mode,
        CultureGuardErrorCode expectedCode)
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"cg-tunit-err-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        string fakeCsproj = Path.Combine(tempDir, "NCalc.Tests.csproj");
        string fakeDll = Path.Combine(tempDir, "NCalc.Tests.dll");
        await File.WriteAllTextAsync(fakeCsproj, "<Project />", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(fakeDll, "stub", TestContext.Current.CancellationToken);

        try
        {
            FakeTUnitMtpRunner runner = new(fakeDll, mode);
            CultureGuardOrchestrator orchestrator = new(runner);
            CliOptions options = CliParser.Parse([fakeCsproj, "--cultures", "en-US", "--no-build"]);

            CultureGuardException ex = await Assert.ThrowsAsync<CultureGuardException>(() =>
                orchestrator.ExecuteAsync(options, TestContext.Current.CancellationToken));

            Assert.Equal(expectedCode, ex.Code);
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public async Task ProjectInspector_PinnedMissingSdk_ProducesFriendlyEnAndTrDiagnostics_AndPreservesRegularMsBuildErrors()
    {
        string tempRoot = Path.Combine(Path.GetTempPath(), $"cg-sdk-diag-{Guid.NewGuid():N}");
        string projectDir = Path.Combine(tempRoot, "test", "IbanNet.Tests");
        Directory.CreateDirectory(projectDir);
        string csprojPath = Path.Combine(projectDir, "IbanNet.Tests.csproj");
        string globalJsonPath = Path.Combine(tempRoot, "global.json");

        await File.WriteAllTextAsync(csprojPath, "<Project />", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(
            globalJsonPath,
            """
            {
              "sdk": {
                "version": "10.0.403",
                "rollForward": "disable"
              }
            }
            """,
            TestContext.Current.CancellationToken);

        try
        {
            string realStyleErrorOutput = $"""
                10.0.400 [C:\Program Files\dotnet\sdk]
                11.0.100-rc.3.26522.148 [C:\Program Files\dotnet\sdk]
                The command could not be loaded, possibly because:
                  * You intended to execute a .NET application:
                      The application 'msbuild' does not exist or is not a managed .dll or .exe.
                  * You intended to execute a .NET SDK command:
                      A compatible .NET SDK was not found.

                Requested SDK version: 10.0.403
                global.json file: {globalJsonPath}

                Installed SDKs:

                Install the [10.0.403] .NET SDK or update [{globalJsonPath}] to match an installed SDK.

                Learn about SDK resolution:
                https://aka.ms/dotnet/sdk-not-found
                """;

            StaticFailureRunner sdkFailRunner = new(SdkResolutionDiagnostics.HostFxrSdkResolveFailureExitCode, realStyleErrorOutput);
            ProjectInspector inspector = new(sdkFailRunner);

            // English diagnostic
            CultureGuardException enEx = await Assert.ThrowsAsync<CultureGuardException>(() =>
                inspector.InspectAsync(CliParser.Parse([csprojPath]), TestContext.Current.CancellationToken));
            Assert.Equal(CultureGuardErrorCode.RunnerError, enEx.Code);
            Assert.Contains("10.0.403", enEx.Message);
            Assert.Contains(globalJsonPath, enEx.Message);
            Assert.NotNull(enEx.Details);
            Assert.Contains("Required SDK   : 10.0.403 (rollForward: disable)", enEx.Details);
            Assert.Contains("Installed SDKs : 10.0.400, 11.0.100-rc.3.26522.148", enEx.Details);
            Assert.Contains("How to fix:", enEx.Details);
            Assert.Contains("Install .NET SDK 10.0.403", enEx.Details);
            Assert.Contains("dotnet --list-sdks", enEx.Details);

            // Turkish diagnostic
            CultureGuardException trEx = await Assert.ThrowsAsync<CultureGuardException>(() =>
                inspector.InspectAsync(CliParser.Parse([csprojPath, "--lang", "tr"]), TestContext.Current.CancellationToken));
            Assert.Equal(CultureGuardErrorCode.RunnerError, trEx.Code);
            Assert.Contains("10.0.403", trEx.Message);
            Assert.Contains(globalJsonPath, trEx.Message);
            Assert.Contains("kurulu değil", trEx.Message);
            Assert.NotNull(trEx.Details);
            Assert.Contains("Gereken SDK    : 10.0.403 (rollForward: disable)", trEx.Details);
            Assert.Contains("Kurulu SDK'lar : 10.0.400, 11.0.100-rc.3.26522.148", trEx.Details);
            Assert.Contains("Çözüm:", trEx.Details);
            Assert.Contains(".NET SDK 10.0.403", trEx.Details);
            Assert.Contains("dotnet --list-sdks", trEx.Details);

            // Prerelease SDK hint when 11.0.100 is pinned and 11.0.100-rc.* is installed (NCalc / LINQKit case)
            await File.WriteAllTextAsync(
                globalJsonPath,
                """
                {
                  "sdk": {
                    "version": "11.0.100",
                    "rollForward": "latestFeature"
                  }
                }
                """,
                TestContext.Current.CancellationToken);

            string rcOutput = """
                10.0.400 [C:\Program Files\dotnet\sdk]
                11.0.100-rc.3.26522.148 [C:\Program Files\dotnet\sdk]
                https://aka.ms/dotnet/sdk-not-found
                """;
            ProjectInspector rcInspector = new(new StaticFailureRunner(SdkResolutionDiagnostics.HostFxrSdkResolveFailureExitCode, rcOutput));

            CultureGuardException rcEnEx = await Assert.ThrowsAsync<CultureGuardException>(() =>
                rcInspector.InspectAsync(CliParser.Parse([csprojPath]), TestContext.Current.CancellationToken));
            Assert.Contains("11.0.100", rcEnEx.Message);
            Assert.NotNull(rcEnEx.Details);
            Assert.Contains("rollForward: latestFeature", rcEnEx.Details);
            Assert.Contains("allowPrerelease", rcEnEx.Details);

            CultureGuardException rcTrEx = await Assert.ThrowsAsync<CultureGuardException>(() =>
                rcInspector.InspectAsync(CliParser.Parse([csprojPath, "--lang", "tr"]), TestContext.Current.CancellationToken));
            Assert.Contains("11.0.100", rcTrEx.Message);
            Assert.NotNull(rcTrEx.Details);
            Assert.Contains("rollForward: latestFeature", rcTrEx.Details);
            Assert.Contains("allowPrerelease", rcTrEx.Details);

            // Non-SDK MSBuild failure must keep regular MsBuildEvaluationFailed diagnostic
            ProjectInspector regularInspector = new(new StaticFailureRunner(1, "error MSB4025: The project file could not be loaded."));
            CultureGuardException regEx = await Assert.ThrowsAsync<CultureGuardException>(() =>
                regularInspector.InspectAsync(CliParser.Parse([csprojPath]), TestContext.Current.CancellationToken));
            Assert.Equal(CultureGuardErrorCode.RunnerError, regEx.Code);
            Assert.Contains("Failed to read MSBuild project properties", regEx.Message);
            Assert.DoesNotContain("Required SDK", regEx.Details ?? string.Empty);
        }
        finally
        {
            Directory.Delete(tempRoot, recursive: true);
        }
    }

    [Fact]
    public void VersionAndHelp_Reflect050Preview1AndTUnitSupport()
    {
        Assert.Equal("0.6.0-preview.1", CliParser.ToolVersion);

        string root = FindCultureGuardRoot();
        string csprojPath = Path.Combine(root, "src", "CultureGuard", "CultureGuard.csproj");
        XDocument doc = XDocument.Load(csprojPath);
        Assert.Equal("0.6.0-preview.1", doc.Descendants("Version").FirstOrDefault()?.Value.Trim());

        foreach (CliLanguage lang in new[] { CliLanguage.En, CliLanguage.Tr })
        {
            string help = CliParser.GetHelpText(lang);
            Assert.Contains("TUnit", help);
            Assert.Contains("Microsoft.Testing.Platform", help);
            Assert.Contains("xUnit v3", help);
            Assert.Contains("xUnit v2", help);
            Assert.Contains("NUnit", help);
            Assert.Contains("MSTest", help);
            Assert.Contains("DOTNET_STARTUP_HOOKS", help);
        }
    }

    public enum TUnitSimulationMode
    {
        FilteredPass2Works,
        FilteredPass2ReturnsExit8ZeroTests,
        FilteredPass2ReturnsExit4InvalidCli,
        FilteredPass2MissesCandidateMethod,
        Pass1EmptyExit8NoTrx,
        Pass1CrashExit1WithTrx,
        Pass1Exit2WithZeroFailedTests,
        Pass1MissingMarker,
        Pass1WrongAssemblyMarker
    }

    private sealed class StaticFailureRunner(int exitCode, string stderr) : IProcessRunner
    {
        public Task<ProcessRunResult> RunAsync(ProcessRunRequest request, CancellationToken cancellationToken = default) =>
            Task.FromResult(new ProcessRunResult("dotnet msbuild", exitCode, string.Empty, stderr, 0.01));
    }

    private sealed class FakeTUnitMtpRunner(string fakeDllPath, TUnitSimulationMode mode) : IProcessRunner
    {
        public int TestInvocations { get; private set; }
        public int FilteredInvocations { get; private set; }
        public int UnfilteredInvocations { get; private set; }
        public List<string> ResultsDirectories { get; } = [];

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
                        ["TargetFrameworkIdentifier"] = ".NETCoreApp",
                        ["TargetFrameworkVersion"] = "v10.0",
                        ["OutputType"] = "Exe",
                        ["UseMicrosoftTestingPlatformRunner"] = "true",
                        ["IsTestingPlatformApplication"] = "true",
                        ["UsingMicrosoftNETSdk"] = "true",
                        ["AssemblyName"] = "NCalc.Tests"
                    },
                    Items = new Dictionary<string, object>
                    {
                        ["PackageReference"] = new[]
                        {
                            new { Identity = "TUnit" }
                        },
                        ["GlobalPackageReference"] = Array.Empty<object>()
                    }
                });

                return Task.FromResult(new ProcessRunResult("dotnet msbuild", 0, json, string.Empty, 0.01));
            }

            Assert.Equal("dotnet", request.FileName);
            Assert.True(request.Arguments.Count >= 6);
            Assert.Equal(fakeDllPath, request.Arguments[0]);
            Assert.Contains("--report-trx", request.Arguments);

            string resultsDir = string.Empty;
            string trxFileName = "results.trx";
            string? filter = null;
            for (int i = 0; i < request.Arguments.Count; i++)
            {
                if (request.Arguments[i] == "--results-directory" && i + 1 < request.Arguments.Count)
                {
                    resultsDir = request.Arguments[i + 1];
                }
                else if (request.Arguments[i] == "--report-trx-filename" && i + 1 < request.Arguments.Count)
                {
                    trxFileName = request.Arguments[i + 1];
                }
                else if (request.Arguments[i] == "--treenode-filter" && i + 1 < request.Arguments.Count)
                {
                    filter = request.Arguments[i + 1];
                }
            }

            Assert.False(string.IsNullOrWhiteSpace(resultsDir));
            ResultsDirectories.Add(resultsDir);
            TestInvocations++;

            Assert.NotNull(request.EnvironmentVariables);
            string culture = request.EnvironmentVariables![StartupHookSupport.CultureEnvVar]!;
            string markerPath = request.EnvironmentVariables[StartupHookSupport.MarkerFileEnvVar]!;
            string targetAsmEnv = request.EnvironmentVariables[StartupHookSupport.TargetAssemblyEnvVar]!;
            Assert.Equal(Path.GetFullPath(fakeDllPath), targetAsmEnv);

            if (mode != TUnitSimulationMode.Pass1MissingMarker)
            {
                string markerEntry = mode == TUnitSimulationMode.Pass1WrongAssemblyMarker ? "OtherApp" : "NCalc.Tests";
                string markerEntryPath = mode == TUnitSimulationMode.Pass1WrongAssemblyMarker
                    ? Path.Combine(Path.GetDirectoryName(fakeDllPath)!, "OtherApp.dll")
                    : Path.GetFullPath(fakeDllPath);

                Directory.CreateDirectory(Path.GetDirectoryName(markerPath)!);
                File.WriteAllText(markerPath, $"""
                    status=ok
                    isTestHost=true
                    targetMode=exact-assembly
                    pid=4242
                    host={markerEntry}
                    entryAssembly={markerEntry}
                    entryAssemblyPath={markerEntryPath}
                    processPath=C:\Program Files\dotnet\dotnet.exe
                    baseDirectory={Path.GetDirectoryName(fakeDllPath)}
                    runtime=.NET 10.0.0
                    requestedCulture={culture}
                    currentCulture={culture}
                    currentUICulture={culture}
                    defaultThreadCurrentCulture={culture}
                    defaultThreadCurrentUICulture={culture}
                    """);
            }

            if (filter is not null)
            {
                FilteredInvocations++;
                if (mode == TUnitSimulationMode.FilteredPass2ReturnsExit8ZeroTests)
                {
                    return Task.FromResult(new ProcessRunResult($"dotnet {fakeDllPath} --treenode-filter {filter}", 8, "Zero tests ran", string.Empty, 0.01));
                }

                if (mode == TUnitSimulationMode.FilteredPass2ReturnsExit4InvalidCli)
                {
                    return Task.FromResult(new ProcessRunResult($"dotnet {fakeDllPath} --treenode-filter {filter}", 4, string.Empty, "Invalid filter", 0.01));
                }

                if (mode == TUnitSimulationMode.FilteredPass2MissesCandidateMethod)
                {
                    string wrongMethodTrx = """
                        <TestRun xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010">
                          <Results>
                            <UnitTestResult testId="p1" testName="AlwaysPass" duration="00:00:00.002" outcome="Passed" />
                          </Results>
                          <TestDefinitions>
                            <UnitTest id="p1" name="AlwaysPass"><TestMethod className="NCalc.Tests.Suite" name="AlwaysPass" /></UnitTest>
                          </TestDefinitions>
                          <ResultSummary outcome="Completed" />
                        </TestRun>
                        """;
                    File.WriteAllText(Path.Combine(resultsDir, trxFileName), wrongMethodTrx);
                    return Task.FromResult(new ProcessRunResult($"dotnet {fakeDllPath} --treenode-filter {filter}", 0, string.Empty, string.Empty, 0.01));
                }

                bool filteredFail = culture == "tr-TR";
                string filteredTrx = $"""
                    <TestRun xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010">
                      <Results>
                        <UnitTestResult testId="t1" testName="TurkishBug" duration="00:00:00.003" outcome="{(filteredFail ? "Failed" : "Passed")}">
                          {(filteredFail ? "<Output><ErrorInfo><Message>Expected: \"FILE\"\nReceived: \"FİLE\"</Message></ErrorInfo></Output>" : "")}
                        </UnitTestResult>
                      </Results>
                      <TestDefinitions>
                        <UnitTest id="t1" name="TurkishBug"><TestMethod className="NCalc.Tests.Suite" name="TurkishBug" /></UnitTest>
                      </TestDefinitions>
                      <ResultSummary outcome="{(filteredFail ? "Failed" : "Completed")}" />
                    </TestRun>
                    """;
                File.WriteAllText(Path.Combine(resultsDir, trxFileName), filteredTrx);
                return Task.FromResult(new ProcessRunResult($"dotnet {fakeDllPath} --treenode-filter {filter}", filteredFail ? 2 : 0, string.Empty, string.Empty, 0.01));
            }

            UnfilteredInvocations++;

            if (mode == TUnitSimulationMode.Pass1EmptyExit8NoTrx)
            {
                return Task.FromResult(new ProcessRunResult($"dotnet {fakeDllPath}", 8, "Zero tests ran", string.Empty, 0.01));
            }

            if (mode == TUnitSimulationMode.Pass1Exit2WithZeroFailedTests)
            {
                string passingTrx = """
                    <TestRun xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010">
                      <Results>
                        <UnitTestResult testId="p1" testName="AlwaysPass" duration="00:00:00.002" outcome="Passed" />
                      </Results>
                      <TestDefinitions>
                        <UnitTest id="p1" name="AlwaysPass"><TestMethod className="NCalc.Tests.Suite" name="AlwaysPass" /></UnitTest>
                      </TestDefinitions>
                      <ResultSummary outcome="Completed" />
                    </TestRun>
                    """;
                File.WriteAllText(Path.Combine(resultsDir, trxFileName), passingTrx);
                return Task.FromResult(new ProcessRunResult($"dotnet {fakeDllPath}", 2, string.Empty, string.Empty, 0.01));
            }

            bool failCultureBug = culture == "tr-TR";
            string fullTrx = $"""
                <TestRun xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010">
                  <Results>
                    <UnitTestResult testId="p1" testName="AlwaysPass" duration="00:00:00.002" outcome="Passed" />
                    <UnitTestResult testId="t1" testName="TurkishBug" duration="00:00:00.005" outcome="{(failCultureBug ? "Failed" : "Passed")}">
                      {(failCultureBug ? "<Output><ErrorInfo><Message>Assert.That(actual).IsEqualTo(\"FILE\")\nExpected: \"FILE\"\nReceived: \"FİLE\"</Message></ErrorInfo></Output>" : "")}
                    </UnitTestResult>
                    <UnitTestResult testId="t2" testName="AlwaysFail" duration="00:00:00.005" outcome="Failed">
                      <Output><ErrorInfo><Message>Expected: 1\nReceived: 2</Message></ErrorInfo></Output>
                    </UnitTestResult>
                    <UnitTestResult testId="t3" testName="SkippedTest" duration="00:00:00.000" outcome="Skipped" />
                  </Results>
                  <TestDefinitions>
                    <UnitTest id="p1" name="AlwaysPass"><TestMethod className="NCalc.Tests.Suite" name="AlwaysPass" /></UnitTest>
                    <UnitTest id="t1" name="TurkishBug"><TestMethod className="NCalc.Tests.Suite" name="TurkishBug" /></UnitTest>
                    <UnitTest id="t2" name="AlwaysFail"><TestMethod className="NCalc.Tests.Suite" name="AlwaysFail" /></UnitTest>
                    <UnitTest id="t3" name="SkippedTest"><TestMethod className="NCalc.Tests.Suite" name="SkippedTest" /></UnitTest>
                  </TestDefinitions>
                  <ResultSummary outcome="Failed" />
                </TestRun>
                """;
            File.WriteAllText(Path.Combine(resultsDir, trxFileName), fullTrx);

            int exitCode = mode == TUnitSimulationMode.Pass1CrashExit1WithTrx ? 1 : 2;
            return Task.FromResult(new ProcessRunResult($"dotnet {fakeDllPath}", exitCode, string.Empty, string.Empty, 0.01));
        }
    }
}
