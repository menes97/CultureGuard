using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text.Json;
using CultureGuard.Cli;
using CultureGuard.Core;
using CultureGuard.Models;
using Xunit;

namespace CultureGuard.Tests;

public sealed class VsTestSupportTests
{
    [Fact]
    public void StartupHookAssembly_TargetsNet8_HasGlobalStartupHook_AndZeroExternalDependencies()
    {
        string hookPath = StartupHookSupport.ResolveHookAssemblyPath();
        Assert.True(File.Exists(hookPath));

        using FileStream stream = File.OpenRead(hookPath);
        using PEReader peReader = new(stream);
        MetadataReader reader = peReader.GetMetadataReader();

        bool foundStartupHookType = false;
        bool foundInitializeMethod = false;

        foreach (TypeDefinitionHandle typeHandle in reader.TypeDefinitions)
        {
            TypeDefinition typeDef = reader.GetTypeDefinition(typeHandle);
            string ns = reader.GetString(typeDef.Namespace);
            string name = reader.GetString(typeDef.Name);
            if (string.IsNullOrEmpty(ns) && name == "StartupHook")
            {
                foundStartupHookType = true;
                foreach (MethodDefinitionHandle methodHandle in typeDef.GetMethods())
                {
                    MethodDefinition methodDef = reader.GetMethodDefinition(methodHandle);
                    if (reader.GetString(methodDef.Name) == "Initialize")
                    {
                        foundInitializeMethod = true;
                    }
                }
            }
        }

        Assert.True(foundStartupHookType, "Global StartupHook type must exist.");
        Assert.True(foundInitializeMethod, "StartupHook.Initialize method must exist.");

        // Every referenced assembly must be a net8.0 BCL assembly (version <= 8.x), compatible with net8.0, net9.0, net10.0+.
        List<string> refNames = [];
        foreach (AssemblyReferenceHandle refHandle in reader.AssemblyReferences)
        {
            AssemblyReference asmRef = reader.GetAssemblyReference(refHandle);
            string refName = reader.GetString(asmRef.Name);
            refNames.Add(refName);
            Assert.True(
                refName.StartsWith("System.", StringComparison.Ordinal) || refName == "netstandard",
                $"StartupHook must not depend on external packages, found '{refName}'.");
            Assert.True(
                asmRef.Version.Major <= 8,
                $"StartupHook must target net8.0 for net8/net9/net10+ compatibility, found {refName} v{asmRef.Version}.");
        }

        Assert.Contains("System.Runtime", refNames);
    }

    [Fact]
    public void StartupHookSupport_ValidateMarker_AcceptsValidTestHostAndInvariantMarkers()
    {
        const string trMarker = """
            status=ok
            isTestHost=true
            pid=4242
            host=testhost
            entryAssembly=testhost
            processPath=C:\demo\testhost.exe
            baseDirectory=C:\demo\
            runtime=.NET 8.0.10
            requestedCulture=tr-TR
            currentCulture=tr-TR
            currentUICulture=tr-TR
            defaultThreadCurrentCulture=tr-TR
            defaultThreadCurrentUICulture=tr-TR
            """;

        StartupHookMarkerData parsedTr = StartupHookSupport.ParseMarkerContent(trMarker);
        StartupHookSupport.ValidateMarker(parsedTr, "tr-TR", "diag");
        Assert.True(parsedTr.IsTestHost);
        Assert.Equal("testhost", parsedTr.Host);

        const string invariantMarker = """
            status=ok
            isTestHost=true
            pid=4243
            host=testhost
            entryAssembly=testhost
            processPath=C:\demo\testhost.exe
            baseDirectory=C:\demo\
            runtime=.NET 8.0.10
            requestedCulture=invariant
            currentCulture=
            currentUICulture=
            defaultThreadCurrentCulture=
            defaultThreadCurrentUICulture=
            """;

        StartupHookMarkerData parsedInv = StartupHookSupport.ParseMarkerContent(invariantMarker);
        StartupHookSupport.ValidateMarker(parsedInv, "invariant", "diag");
    }

    [Fact]
    public void StartupHookSupport_ValidateMarker_RejectsMissingFileNonTestHostAndMismatch()
    {
        string missingPath = Path.Combine(Path.GetTempPath(), $"cg-missing-marker-{Guid.NewGuid():N}.txt");
        CultureGuardException missingEx = Assert.Throws<CultureGuardException>(() =>
            StartupHookSupport.ReadAndValidateMarker(missingPath, "tr-TR", "diag"));
        Assert.Equal(CultureGuardErrorCode.RunnerError, missingEx.Code);

        StartupHookMarkerData fakeHostMarker = StartupHookSupport.ParseMarkerContent("""
            status=ok
            isTestHost=true
            host=vstest.console
            entryAssembly=vstest.console
            requestedCulture=tr-TR
            currentCulture=tr-TR
            currentUICulture=tr-TR
            defaultThreadCurrentCulture=tr-TR
            defaultThreadCurrentUICulture=tr-TR
            """);

        CultureGuardException fakeHostEx = Assert.Throws<CultureGuardException>(() =>
            StartupHookSupport.ValidateMarker(fakeHostMarker, "tr-TR", "diag"));
        Assert.Equal(CultureGuardErrorCode.RunnerError, fakeHostEx.Code);

        StartupHookMarkerData mismatchMarker = StartupHookSupport.ParseMarkerContent("""
            status=ok
            isTestHost=true
            host=testhost
            entryAssembly=testhost
            requestedCulture=tr-TR
            currentCulture=tr-TR
            currentUICulture=en-US
            defaultThreadCurrentCulture=tr-TR
            defaultThreadCurrentUICulture=tr-TR
            """);

        CultureGuardException mismatchEx = Assert.Throws<CultureGuardException>(() =>
            StartupHookSupport.ValidateMarker(mismatchMarker, "tr-TR", "diag"));
        Assert.Equal(CultureGuardErrorCode.UnapplicableCulture, mismatchEx.Code);

        StartupHookMarkerData errorMarker = StartupHookSupport.ParseMarkerContent("""
            status=error
            isTestHost=true
            host=testhost
            entryAssembly=testhost
            requestedCulture=xx-BAD
            error=CultureNotFoundException: Culture is not supported.
            """);

        CultureGuardException errorEx = Assert.Throws<CultureGuardException>(() =>
            StartupHookSupport.ValidateMarker(errorMarker, "xx-BAD", "diag"));
        Assert.Equal(CultureGuardErrorCode.UnapplicableCulture, errorEx.Code);
    }

    [Fact]
    public void StartupHookSupport_MergeStartupHooks_PrependsWithoutDuplicating()
    {
        string hookA = Path.Combine(Path.GetTempPath(), "CultureGuard.StartupHook.dll");
        string hookB = Path.Combine(Path.GetTempPath(), "Other.StartupHook.dll");

        string merged = StartupHookSupport.MergeStartupHooks(hookB, hookA);
        Assert.Equal($"{Path.GetFullPath(hookA)}{Path.PathSeparator}{hookB}", merged);

        string deduped = StartupHookSupport.MergeStartupHooks(merged, hookA);
        Assert.Equal(merged, deduped);
    }

    [Fact]
    public void ProjectInspector_ClassifyRunner_RoutesXunitV3AndVsTestProjectsCorrectly()
    {
        // 1. xUnit v3 stays on XunitV3Cli even when Microsoft.NET.Test.Sdk is also referenced.
        (TestRunnerKind v3Runner, TestFrameworkKind v3Fw, _) = ProjectInspector.ClassifyRunner(
            "V3.csproj",
            "net10.0",
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["OutputType"] = "Exe",
                ["IsTestingPlatformApplication"] = "true",
                ["TargetFrameworkIdentifier"] = ".NETCoreApp",
                ["TargetFrameworkVersion"] = "v10.0"
            },
            new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Microsoft.NET.Test.Sdk", "xunit.v3", "xunit.runner.visualstudio" });
        Assert.Equal(TestRunnerKind.XunitV3Cli, v3Runner);
        Assert.Equal(TestFrameworkKind.XunitV3, v3Fw);

        // 2. Classic VSTest xUnit v2 on net8.0
        (TestRunnerKind v2Runner, TestFrameworkKind v2Fw, _) = ProjectInspector.ClassifyRunner(
            "V2.csproj",
            "net8.0",
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["OutputType"] = "Library",
                ["TargetFrameworkIdentifier"] = ".NETCoreApp",
                ["TargetFrameworkVersion"] = "v8.0"
            },
            new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Microsoft.NET.Test.Sdk", "xunit", "xunit.runner.visualstudio" });
        Assert.Equal(TestRunnerKind.VsTest, v2Runner);
        Assert.Equal(TestFrameworkKind.XunitV2, v2Fw);

        // 3. Classic VSTest NUnit on net9.0
        (TestRunnerKind nunitRunner, TestFrameworkKind nunitFw, _) = ProjectInspector.ClassifyRunner(
            "NUnit.csproj",
            "net9.0",
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["OutputType"] = "Library",
                ["TargetFrameworkIdentifier"] = ".NETCoreApp",
                ["TargetFrameworkVersion"] = "v9.0"
            },
            new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Microsoft.NET.Test.Sdk", "NUnit", "NUnit3TestAdapter" });
        Assert.Equal(TestRunnerKind.VsTest, nunitRunner);
        Assert.Equal(TestFrameworkKind.NUnit, nunitFw);

        // 4. Classic VSTest MSTest on net10.0 (including MSTest metapackage)
        (TestRunnerKind mstestRunner, TestFrameworkKind mstestFw, _) = ProjectInspector.ClassifyRunner(
            "MSTest.csproj",
            "net10.0-windows",
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["OutputType"] = "Library",
                ["TargetFrameworkIdentifier"] = ".NETCoreApp",
                ["TargetFrameworkVersion"] = "v10.0"
            },
            new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "MSTest" });
        Assert.Equal(TestRunnerKind.VsTest, mstestRunner);
        Assert.Equal(TestFrameworkKind.MSTest, mstestFw);

        // 5. Unsupported TFM (net7.0 / net48) rejected
        CultureGuardException net7Ex = Assert.Throws<CultureGuardException>(() =>
            ProjectInspector.ClassifyRunner(
                "Old.csproj",
                "net7.0",
                new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["OutputType"] = "Library",
                    ["TargetFrameworkIdentifier"] = ".NETCoreApp",
                    ["TargetFrameworkVersion"] = "v7.0"
                },
                new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Microsoft.NET.Test.Sdk", "xunit" }));
        Assert.Equal(CultureGuardErrorCode.UnsupportedRunner, net7Ex.Code);

        CultureGuardException net48Ex = Assert.Throws<CultureGuardException>(() =>
            ProjectInspector.ClassifyRunner(
                "Legacy.csproj",
                "net48",
                new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["OutputType"] = "Library",
                    ["TargetFrameworkIdentifier"] = ".NETFramework",
                    ["TargetFrameworkVersion"] = "v4.8"
                },
                new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Microsoft.NET.Test.Sdk", "NUnit" }));
        Assert.Equal(CultureGuardErrorCode.UnsupportedRunner, net48Ex.Code);

        // 6. Missing Microsoft.NET.Test.Sdk rejected
        CultureGuardException noSdkEx = Assert.Throws<CultureGuardException>(() =>
            ProjectInspector.ClassifyRunner(
                "NoSdk.csproj",
                "net8.0",
                new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["OutputType"] = "Library" },
                new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "NUnit" }));
        Assert.Equal(CultureGuardErrorCode.UnsupportedRunner, noSdkEx.Code);

        // 7. MTP runner rejected
        CultureGuardException mtpEx = Assert.Throws<CultureGuardException>(() =>
            ProjectInspector.ClassifyRunner(
                "Mtp.csproj",
                "net10.0",
                new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["OutputType"] = "Exe",
                    ["EnableMSTestRunner"] = "true"
                },
                new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "MSTest" }));
        Assert.Equal(CultureGuardErrorCode.UnsupportedRunner, mtpEx.Code);
    }

    [Fact]
    public async Task Orchestrator_VsTest_Pass2FilterEmptyMatch_FallsBackToFullSuiteAndPreservesFailures()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"cg-vstest-fb-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        string fakeCsproj = Path.Combine(tempDir, "FakeNUnit.csproj");
        string fakeDll = Path.Combine(tempDir, "FakeNUnit.dll");
        await File.WriteAllTextAsync(fakeCsproj, "<Project />", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(fakeDll, "stub", TestContext.Current.CancellationToken);

        try
        {
            FakeVsTestRunner runner = new(fakeDll, writeMarker: true, failFilteredRuns: true);
            CultureGuardOrchestrator orchestrator = new(runner);
            CliOptions options = CliParser.Parse([fakeCsproj, "--cultures", "en-US,tr-TR", "--no-build"]);

            CultureGuardReport report = await orchestrator.ExecuteAsync(options, TestContext.Current.CancellationToken);

            Assert.Equal(TestRunnerKind.VsTest, report.RunnerKind);
            Assert.Equal(TestFrameworkKind.NUnit, report.FrameworkKind);
            Assert.Equal(2, report.Summary.TotalTests);
            Assert.Equal(1, report.Summary.CultureDependent);
            Assert.Equal(1, report.Summary.AlwaysFailing);

            // Pass 1 (2 runs) + 1 attempted filtered Pass 2 (returns empty -> triggers fallback) + Pass 2 full suite (2 runs) = 5 invocations.
            Assert.Equal(5, runner.VsTestInvocations);
            Assert.Equal(1, runner.FilteredInvocations);
            Assert.Equal(4, runner.UnfilteredInvocations);

            // Every invocation used a distinct isolated ResultsDirectory.
            Assert.Equal(runner.ResultsDirectories.Count, runner.ResultsDirectories.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public async Task Orchestrator_VsTest_MissingTestHostMarker_ThrowsRunnerErrorEvenWhenTrxExists()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"cg-vstest-nomarker-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        string fakeCsproj = Path.Combine(tempDir, "FakeNUnit.csproj");
        string fakeDll = Path.Combine(tempDir, "FakeNUnit.dll");
        await File.WriteAllTextAsync(fakeCsproj, "<Project />", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(fakeDll, "stub", TestContext.Current.CancellationToken);

        try
        {
            FakeVsTestRunner runner = new(fakeDll, writeMarker: false, failFilteredRuns: false);
            CultureGuardOrchestrator orchestrator = new(runner);
            CliOptions options = CliParser.Parse([fakeCsproj, "--cultures", "en-US", "--no-build"]);

            CultureGuardException ex = await Assert.ThrowsAsync<CultureGuardException>(() =>
                orchestrator.ExecuteAsync(options, TestContext.Current.CancellationToken));

            Assert.Equal(CultureGuardErrorCode.RunnerError, ex.Code);
            Assert.Contains("testhost", ex.Message, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void CliParser_HelpText_DocumentsXunitV3AndClassicVsTestSupport()
    {
        foreach (CliLanguage lang in new[] { CliLanguage.En, CliLanguage.Tr })
        {
            string help = CliParser.GetHelpText(lang);
            Assert.Contains("xUnit v3", help);
            Assert.Contains("xUnit v2", help);
            Assert.Contains("NUnit", help);
            Assert.Contains("MSTest", help);
            Assert.Contains("Microsoft.NET.Test.Sdk", help);
            Assert.Contains("DOTNET_STARTUP_HOOKS", help);
            Assert.Contains("--lang", help);
        }
    }

    private sealed class FakeVsTestRunner(string fakeDllPath, bool writeMarker, bool failFilteredRuns) : IProcessRunner
    {
        public int VsTestInvocations { get; private set; }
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
                        ["TargetFramework"] = "net8.0",
                        ["TargetFrameworks"] = "",
                        ["TargetFrameworkIdentifier"] = ".NETCoreApp",
                        ["TargetFrameworkVersion"] = "v8.0",
                        ["OutputType"] = "Library",
                        ["UseMicrosoftTestingPlatformRunner"] = "",
                        ["IsTestProject"] = "true",
                        ["UsingMicrosoftNETSdk"] = "true",
                        ["AssemblyName"] = "FakeNUnit"
                    },
                    Items = new Dictionary<string, object>
                    {
                        ["PackageReference"] = new[]
                        {
                            new { Identity = "Microsoft.NET.Test.Sdk" },
                            new { Identity = "NUnit" },
                            new { Identity = "NUnit3TestAdapter" }
                        }
                    }
                });

                return Task.FromResult(new ProcessRunResult("dotnet msbuild", 0, json, string.Empty, 0.01));
            }

            Assert.True(request.Arguments.Count > 0 && request.Arguments[0] == "vstest");
            VsTestInvocations++;

            string resultsDir = string.Empty;
            bool hasFilter = false;
            foreach (string arg in request.Arguments)
            {
                if (arg.StartsWith("--ResultsDirectory:", StringComparison.OrdinalIgnoreCase))
                {
                    resultsDir = arg["--ResultsDirectory:".Length..];
                }
                else if (arg.StartsWith("--TestCaseFilter:", StringComparison.OrdinalIgnoreCase))
                {
                    hasFilter = true;
                }
            }

            Assert.False(string.IsNullOrWhiteSpace(resultsDir));
            ResultsDirectories.Add(resultsDir);

            Assert.NotNull(request.EnvironmentVariables);
            Assert.Null(request.EnvironmentVariables["VSLANG"]);
            string culture = request.EnvironmentVariables![StartupHookSupport.CultureEnvVar]!;
            Assert.Equal(culture == "invariant" ? null : culture, request.EnvironmentVariables["DOTNET_CLI_UI_LANGUAGE"]);
            string markerPath = request.EnvironmentVariables[StartupHookSupport.MarkerFileEnvVar]!;
            string startupHooks = request.EnvironmentVariables[StartupHookSupport.DotNetStartupHooksEnvVar]!;
            Assert.Contains(StartupHookSupport.HookAssemblyFileName, startupHooks, StringComparison.OrdinalIgnoreCase);

            if (writeMarker)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(markerPath)!);
                File.WriteAllText(markerPath, $"""
                    status=ok
                    isTestHost=true
                    pid=999
                    host=testhost
                    entryAssembly=testhost
                    processPath=C:\demo\testhost.exe
                    baseDirectory={Path.GetDirectoryName(fakeDllPath)}
                    runtime=.NET 8.0.10
                    requestedCulture={culture}
                    currentCulture={culture}
                    currentUICulture={culture}
                    defaultThreadCurrentCulture={culture}
                    defaultThreadCurrentUICulture={culture}
                    """);
            }

            if (hasFilter)
            {
                FilteredInvocations++;
                if (failFilteredRuns)
                {
                    // Simulate filter matching 0 tests (no TRX or empty TRX).
                    string emptyTrx = """
                        <TestRun xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010">
                          <Results />
                          <ResultSummary outcome="Completed">
                            <Counters total="0" executed="0" passed="0" failed="0" />
                          </ResultSummary>
                        </TestRun>
                        """;
                    File.WriteAllText(Path.Combine(resultsDir, "results.trx"), emptyTrx);
                    return Task.FromResult(new ProcessRunResult($"dotnet vstest {fakeDllPath} --TestCaseFilter", 0, string.Empty, string.Empty, 0.01));
                }
            }
            else
            {
                UnfilteredInvocations++;
            }

            bool failCultureBug = culture == "tr-TR";
            string trx = $"""
                <TestRun xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010">
                  <Results>
                    <UnitTestResult testId="t1" testName="TurkishBug" duration="00:00:00.005" outcome="{(failCultureBug ? "Failed" : "Passed")}">
                      {(failCultureBug ? "<Output><ErrorInfo><Message>Expected: \"FILE\"\nBut was: \"FİLE\"</Message></ErrorInfo></Output>" : "")}
                    </UnitTestResult>
                    <UnitTestResult testId="t2" testName="AlwaysFail" duration="00:00:00.005" outcome="Failed">
                      <Output><ErrorInfo><Message>Expected: 1\nBut was: 2</Message></ErrorInfo></Output>
                    </UnitTestResult>
                  </Results>
                  <TestDefinitions>
                    <UnitTest id="t1" name="TurkishBug"><TestMethod className="FakeNUnit.Suite" name="TurkishBug" /></UnitTest>
                    <UnitTest id="t2" name="AlwaysFail"><TestMethod className="FakeNUnit.Suite" name="AlwaysFail" /></UnitTest>
                  </TestDefinitions>
                  <ResultSummary outcome="Failed" />
                </TestRun>
                """;

            File.WriteAllText(Path.Combine(resultsDir, "results.trx"), trx);
            return Task.FromResult(new ProcessRunResult($"dotnet vstest {fakeDllPath}", 1, string.Empty, string.Empty, 0.01));
        }
    }
}
