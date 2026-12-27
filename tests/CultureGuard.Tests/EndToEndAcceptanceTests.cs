using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CultureGuard.Cli;
using CultureGuard.Core;
using CultureGuard.Models;
using Xunit;

namespace CultureGuard.Tests;

[Collection("EndToEnd")]
public sealed class EndToEndAcceptanceTests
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

        throw new InvalidOperationException("CultureGuard.sln kök dizini bulunamadı.");
    }

    [Fact]
    public async Task CultureProbe_ProvesCurrentCultureAndCurrentUICultureAcrossDefaultCultures()
    {
        string root = FindCultureGuardRoot();
        string probeProject = Path.Combine(root, "samples", "CultureGuard.CultureProbe", "CultureGuard.CultureProbe.csproj");

        CliOptions options = CliParser.Parse([probeProject]);
        CultureGuardOrchestrator orchestrator = new(new ProcessRunner());

        CultureGuardReport report = await orchestrator.ExecuteAsync(options, TestContext.Current.CancellationToken);

        Assert.Equal<string>(["en-US", "tr-TR", "de-DE", "ar-SA", "th-TH"], report.Cultures);
        Assert.Equal(2, report.Summary.TotalTests);
        Assert.Equal(2, report.Summary.ComparisonEntries);
        Assert.Equal(0, report.Summary.CultureDependent);
        Assert.Equal(0, report.Summary.AlwaysFailing);
        Assert.Equal(0, report.Summary.InconsistentOnRerun);
        Assert.Equal(0, report.Summary.AmbiguousMatch);
        Assert.Equal(2, report.Summary.PassedEverywhere);

        TestComparisonResult probeTest = Assert.Single(
            report.Tests,
            t => t.MethodName == "Active_CurrentCulture_And_CurrentUICulture_Are_Applied_By_Xunit");

        foreach (string culture in new[] { "en-US", "tr-TR", "de-DE", "ar-SA", "th-TH" })
        {
            CultureTestOutcome outcome = probeTest.ResultsByCulture[culture];
            Assert.Equal(TestOutcome.Pass, outcome.Pass1Outcome);
            Assert.NotNull(outcome.Output);
            Assert.Contains($"CurrentCulture={culture}", outcome.Output);
            Assert.Contains($"CurrentUICulture={culture}", outcome.Output);
        }
    }

    [Fact]
    public async Task SampleTests_AcceptanceCriteria_ConsecutiveCleanRuns_And_NoSourceModification()
    {
        string root = FindCultureGuardRoot();
        string sampleDir = Path.Combine(root, "samples", "CultureGuard.SampleTests");
        string sampleProject = Path.Combine(sampleDir, "CultureGuard.SampleTests.csproj");

        Dictionary<string, string> hashesBefore = HashTrackedProjectFiles(sampleDir);

        string jsonPath1 = Path.Combine(Path.GetTempPath(), $"cg-run1-{Guid.NewGuid():N}.json");
        string jsonPath2 = Path.Combine(Path.GetTempPath(), $"cg-run2-{Guid.NewGuid():N}.json");

        try
        {
            // Run 1 (builds + runs Pass 1 & Pass 2)
            StringWriter stdout1 = new();
            StringWriter stderr1 = new();
            int exit1 = await Program.RunAsync([sampleProject, "--json", jsonPath1], stdout1, stderr1, new ProcessRunner(), TestContext.Current.CancellationToken);

            Assert.True(exit1 == 1, stderr1.ToString() + stdout1.ToString());
            Assert.Equal(string.Empty, stderr1.ToString());
            Assert.True(File.Exists(jsonPath1));

            // Run 2 (consecutive clean run using --no-build)
            StringWriter stdout2 = new();
            StringWriter stderr2 = new();
            int exit2 = await Program.RunAsync([sampleProject, "--no-build", "--json", jsonPath2], stdout2, stderr2, new ProcessRunner(), TestContext.Current.CancellationToken);

            Assert.True(exit2 == 1, stderr2.ToString() + stdout2.ToString());
            Assert.Equal(string.Empty, stderr2.ToString());
            Assert.True(File.Exists(jsonPath2));

            using JsonDocument doc1 = JsonDocument.Parse(await File.ReadAllTextAsync(jsonPath1, TestContext.Current.CancellationToken));
            using JsonDocument doc2 = JsonDocument.Parse(await File.ReadAllTextAsync(jsonPath2, TestContext.Current.CancellationToken));

            JsonElement summary1 = doc1.RootElement.GetProperty("summary");
            JsonElement summary2 = doc2.RootElement.GetProperty("summary");

            // Two consecutive runs produce identical classification counts
            Assert.Equal(summary1.GetProperty("totalTests").GetInt32(), summary2.GetProperty("totalTests").GetInt32());
            Assert.Equal(summary1.GetProperty("passedEverywhere").GetInt32(), summary2.GetProperty("passedEverywhere").GetInt32());
            Assert.Equal(summary1.GetProperty("cultureDependent").GetInt32(), summary2.GetProperty("cultureDependent").GetInt32());
            Assert.Equal(summary1.GetProperty("alwaysFailing").GetInt32(), summary2.GetProperty("alwaysFailing").GetInt32());
            Assert.Equal(summary1.GetProperty("skipped").GetInt32(), summary2.GetProperty("skipped").GetInt32());
            Assert.Equal(summary1.GetProperty("inconsistentOnRerun").GetInt32(), summary2.GetProperty("inconsistentOnRerun").GetInt32());
            Assert.Equal(summary1.GetProperty("ambiguousMatch").GetInt32(), summary2.GetProperty("ambiguousMatch").GetInt32());

            Assert.Equal(0, summary1.GetProperty("inconsistentOnRerun").GetInt32());
            Assert.Equal(0, summary1.GetProperty("ambiguousMatch").GetInt32());
            Assert.Equal(1, summary1.GetProperty("alwaysFailing").GetInt32());
            Assert.Equal(1, summary1.GetProperty("skipped").GetInt32());
            Assert.True(summary1.GetProperty("cultureDependent").GetInt32() >= 4);

            List<JsonElement> tests = doc1.RootElement.GetProperty("tests").EnumerateArray().ToList();

            // 1. Turkish-I failure: fails ONLY in tr-TR, passes in en-US, de-DE, ar-SA, th-TH
            JsonElement turkishBug = Assert.Single(tests, t => t.GetProperty("methodName").GetString() == "ToUpper_File_Expects_FILE_FailsInTurkish");
            Assert.Equal("CultureDependent", turkishBug.GetProperty("category").GetString());
            Assert.Equal("tr-TR", Assert.Single(ReadStringArray(turkishBug.GetProperty("failingCultures"))));
            Assert.Equal<string>(["en-US", "de-DE", "ar-SA", "th-TH"], ReadStringArray(turkishBug.GetProperty("passingCultures")));
            JsonElement trDetails = turkishBug.GetProperty("resultsByCulture").GetProperty("tr-TR");
            Assert.Contains("FILE", trDetails.GetProperty("expected").GetString() ?? string.Empty);
            Assert.Contains("F\u0130LE", trDetails.GetProperty("actual").GetString() ?? string.Empty);

            // 2. ToUpperInvariant control passes everywhere
            JsonElement invariantControl = Assert.Single(tests, t => t.GetProperty("methodName").GetString() == "ToUpperInvariant_File_Expects_FILE_PassesEverywhere");
            Assert.Equal("PassedEverywhere", invariantControl.GetProperty("category").GetString());

            // 3. Decimal formatting fails in tr-TR & de-DE, passes in en-US
            JsonElement decimalFormat = Assert.Single(tests, t => t.GetProperty("methodName").GetString() == "Decimal_ToString_ExpectsDotSeparator_FailsInCommaCultures");
            Assert.Equal("CultureDependent", decimalFormat.GetProperty("category").GetString());
            Assert.Contains("en-US", ReadStringArray(decimalFormat.GetProperty("passingCultures")));
            Assert.Contains("tr-TR", ReadStringArray(decimalFormat.GetProperty("failingCultures")));
            Assert.Contains("de-DE", ReadStringArray(decimalFormat.GetProperty("failingCultures")));

            JsonElement calendar = Assert.Single(tests, t => t.GetProperty("methodName").GetString() == "Date_ToString_ExpectsGregorianYear");
            Assert.Equal("CultureDependent", calendar.GetProperty("category").GetString());
            Assert.Contains("th-TH", ReadStringArray(calendar.GetProperty("failingCultures")));
            Assert.Contains("en-US", ReadStringArray(calendar.GetProperty("passingCultures")));

            // 4. Parameterized Theory rows matched separately
            List<JsonElement> theoryRows = tests
                .Where(t => t.GetProperty("methodName").GetString() == "Decimal_Parse_WithoutCulture_FailsInCommaCultures")
                .ToList();
            Assert.Equal(2, theoryRows.Count);
            Assert.All(theoryRows, row =>
            {
                Assert.Equal("CultureDependent", row.GetProperty("category").GetString());
                Assert.False(string.IsNullOrWhiteSpace(row.GetProperty("parameters").GetString()));
            });

            // 5. AlwaysFailing & Skipped classified separately
            JsonElement alwaysFailing = Assert.Single(tests, t => t.GetProperty("methodName").GetString() == "AlwaysFailing_Control");
            Assert.Equal("AlwaysFailing", alwaysFailing.GetProperty("category").GetString());

            JsonElement skipped = Assert.Single(tests, t => t.GetProperty("methodName").GetString() == "Skipped_Control");
            Assert.Equal("Skipped", skipped.GetProperty("category").GetString());

            // 6. Verify pre-existing source & config files (including xunit.runner.json) are byte-for-byte unchanged
            Dictionary<string, string> hashesAfter = HashTrackedProjectFiles(sampleDir);
            Assert.Equal(hashesBefore, hashesAfter);
        }
        finally
        {
            TryDeleteFile(jsonPath1);
            TryDeleteFile(jsonPath2);
        }
    }

    [Fact]
    public Task SampleTests_XunitV2_Net8_ProvesRealTestHostCulture_And_ClassifiesResults() =>
        VerifyVsTestSampleAsync(
            sampleFolderName: "CultureGuard.SampleTests.XunitV2",
            csprojFileName: "CultureGuard.SampleTests.XunitV2.csproj",
            expectedFrameworkKind: "XunitV2",
            expectedTargetFramework: "net8.0");

    [Fact]
    public Task SampleTests_NUnit_Net8_ProvesRealTestHostCulture_And_ClassifiesResults() =>
        VerifyVsTestSampleAsync(
            sampleFolderName: "CultureGuard.SampleTests.NUnit",
            csprojFileName: "CultureGuard.SampleTests.NUnit.csproj",
            expectedFrameworkKind: "NUnit",
            expectedTargetFramework: "net8.0");

    [Fact]
    public Task SampleTests_MSTest_Net10_ProvesRealTestHostCulture_And_ClassifiesResults() =>
        VerifyVsTestSampleAsync(
            sampleFolderName: "CultureGuard.SampleTests.MSTest",
            csprojFileName: "CultureGuard.SampleTests.MSTest.csproj",
            expectedFrameworkKind: "MSTest",
            expectedTargetFramework: "net10.0");

    private static async Task VerifyVsTestSampleAsync(
        string sampleFolderName,
        string csprojFileName,
        string expectedFrameworkKind,
        string expectedTargetFramework)
    {
        string root = FindCultureGuardRoot();
        string sampleDir = Path.Combine(root, "samples", sampleFolderName);
        string sampleProject = Path.Combine(sampleDir, csprojFileName);

        Dictionary<string, string> hashesBefore = HashTrackedProjectFiles(sampleDir);

        string jsonPath1 = Path.Combine(Path.GetTempPath(), $"cg-{expectedFrameworkKind}-run1-{Guid.NewGuid():N}.json");
        string jsonPath2 = Path.Combine(Path.GetTempPath(), $"cg-{expectedFrameworkKind}-run2-{Guid.NewGuid():N}.json");

        try
        {
            StringWriter stdout1 = new();
            StringWriter stderr1 = new();
            int exit1 = await Program.RunAsync([sampleProject, "--json", jsonPath1], stdout1, stderr1, new ProcessRunner(), TestContext.Current.CancellationToken);

            Assert.True(exit1 == 1, stderr1.ToString() + stdout1.ToString());
            Assert.Equal(string.Empty, stderr1.ToString());
            Assert.True(File.Exists(jsonPath1));

            StringWriter stdout2 = new();
            StringWriter stderr2 = new();
            int exit2 = await Program.RunAsync([sampleProject, "--no-build", "--json", jsonPath2], stdout2, stderr2, new ProcessRunner(), TestContext.Current.CancellationToken);

            Assert.True(exit2 == 1, stderr2.ToString() + stdout2.ToString());
            Assert.Equal(string.Empty, stderr2.ToString());
            Assert.True(File.Exists(jsonPath2));

            using JsonDocument doc1 = JsonDocument.Parse(await File.ReadAllTextAsync(jsonPath1, TestContext.Current.CancellationToken));
            using JsonDocument doc2 = JsonDocument.Parse(await File.ReadAllTextAsync(jsonPath2, TestContext.Current.CancellationToken));

            Assert.Equal("VsTest", doc1.RootElement.GetProperty("runnerKind").GetString());
            Assert.Equal(expectedFrameworkKind, doc1.RootElement.GetProperty("frameworkKind").GetString());
            Assert.Equal(expectedTargetFramework, doc1.RootElement.GetProperty("targetFramework").GetString());

            JsonElement summary1 = doc1.RootElement.GetProperty("summary");
            JsonElement summary2 = doc2.RootElement.GetProperty("summary");

            Assert.Equal(summary1.GetProperty("totalTests").GetInt32(), summary2.GetProperty("totalTests").GetInt32());
            Assert.Equal(summary1.GetProperty("passedEverywhere").GetInt32(), summary2.GetProperty("passedEverywhere").GetInt32());
            Assert.Equal(summary1.GetProperty("cultureDependent").GetInt32(), summary2.GetProperty("cultureDependent").GetInt32());
            Assert.Equal(summary1.GetProperty("alwaysFailing").GetInt32(), summary2.GetProperty("alwaysFailing").GetInt32());
            Assert.Equal(summary1.GetProperty("skipped").GetInt32(), summary2.GetProperty("skipped").GetInt32());
            Assert.Equal(summary1.GetProperty("inconsistentOnRerun").GetInt32(), summary2.GetProperty("inconsistentOnRerun").GetInt32());
            Assert.Equal(summary1.GetProperty("ambiguousMatch").GetInt32(), summary2.GetProperty("ambiguousMatch").GetInt32());

            Assert.Equal(10, summary1.GetProperty("totalTests").GetInt32());
            Assert.Equal(4, summary1.GetProperty("passedEverywhere").GetInt32());
            Assert.Equal(4, summary1.GetProperty("cultureDependent").GetInt32());
            Assert.Equal(1, summary1.GetProperty("alwaysFailing").GetInt32());
            Assert.Equal(1, summary1.GetProperty("skipped").GetInt32());
            Assert.Equal(0, summary1.GetProperty("inconsistentOnRerun").GetInt32());
            Assert.Equal(0, summary1.GetProperty("ambiguousMatch").GetInt32());

            List<JsonElement> tests = doc1.RootElement.GetProperty("tests").EnumerateArray().ToList();

            // 1. Real testhost culture proof across all default cultures (Current, UI, DefaultThread, and Worker thread).
            JsonElement proofTest = Assert.Single(tests, t => t.GetProperty("methodName").GetString() == "CultureProof_Applies_Current_UI_And_DefaultThread_Cultures");
            Assert.Equal("PassedEverywhere", proofTest.GetProperty("category").GetString());
            foreach (string culture in new[] { "en-US", "tr-TR", "de-DE", "ar-SA", "th-TH" })
            {
                JsonElement outcome = proofTest.GetProperty("resultsByCulture").GetProperty(culture);
                Assert.Equal("Pass", outcome.GetProperty("pass1Outcome").GetString());
                string output = outcome.GetProperty("output").GetString() ?? string.Empty;
                Assert.Contains($"CurrentCulture={culture}", output);
                Assert.Contains($"CurrentUICulture={culture}", output);
                Assert.Contains($"DefaultThreadCurrentCulture={culture}", output);
                Assert.Contains($"DefaultThreadCurrentUICulture={culture}", output);
                Assert.Contains($"WorkerCurrentCulture={culture}", output);
                Assert.Contains($"WorkerCurrentUICulture={culture}", output);
            }

            // 2. Turkish-I failure isolated to tr-TR.
            JsonElement turkishBug = Assert.Single(tests, t => t.GetProperty("methodName").GetString() == "ToUpper_File_Expects_FILE_FailsInTurkish");
            Assert.Equal("CultureDependent", turkishBug.GetProperty("category").GetString());
            Assert.Equal("tr-TR", Assert.Single(ReadStringArray(turkishBug.GetProperty("failingCultures"))));
            Assert.Equal<string>(["en-US", "de-DE", "ar-SA", "th-TH"], ReadStringArray(turkishBug.GetProperty("passingCultures")));

            // 3. Invariant control passes everywhere.
            JsonElement invariantControl = Assert.Single(tests, t => t.GetProperty("methodName").GetString() == "ToUpperInvariant_File_Expects_FILE_PassesEverywhere");
            Assert.Equal("PassedEverywhere", invariantControl.GetProperty("category").GetString());

            // 4. Decimal ToString fails in comma cultures.
            JsonElement decimalFormat = Assert.Single(tests, t => t.GetProperty("methodName").GetString() == "Decimal_ToString_ExpectsDotSeparator_FailsInCommaCultures");
            Assert.Equal("CultureDependent", decimalFormat.GetProperty("category").GetString());
            Assert.Contains("en-US", ReadStringArray(decimalFormat.GetProperty("passingCultures")));
            Assert.Contains("tr-TR", ReadStringArray(decimalFormat.GetProperty("failingCultures")));
            Assert.Contains("de-DE", ReadStringArray(decimalFormat.GetProperty("failingCultures")));

            // 5. Parameterized decimal parse matched across all default cultures (2 rows).
            List<JsonElement> parseRows = tests
                .Where(t => t.GetProperty("methodName").GetString() == "Decimal_Parse_WithoutCulture_FailsInCommaCultures")
                .ToList();
            Assert.Equal(2, parseRows.Count);
            Assert.All(parseRows, row => Assert.Equal("CultureDependent", row.GetProperty("category").GetString()));

            // 6. Distinct quoted string inputs stay distinct (2 rows, PassedEverywhere).
            List<JsonElement> quotedRows = tests
                .Where(t => t.GetProperty("methodName").GetString() == "Quoted_String_Inputs_Stay_Distinct")
                .ToList();
            Assert.Equal(2, quotedRows.Count);
            Assert.All(quotedRows, row => Assert.Equal("PassedEverywhere", row.GetProperty("category").GetString()));

            // 7. AlwaysFailing and Skipped controls preserved (never hidden).
            JsonElement alwaysFailing = Assert.Single(tests, t => t.GetProperty("methodName").GetString() == "AlwaysFailing_Control");
            Assert.Equal("AlwaysFailing", alwaysFailing.GetProperty("category").GetString());

            JsonElement skipped = Assert.Single(tests, t => t.GetProperty("methodName").GetString() == "Skipped_Control");
            Assert.Equal("Skipped", skipped.GetProperty("category").GetString());

            // 8. Source files remain completely untouched.
            Dictionary<string, string> hashesAfter = HashTrackedProjectFiles(sampleDir);
            Assert.Equal(hashesBefore, hashesAfter);
        }
        finally
        {
            TryDeleteFile(jsonPath1);
            TryDeleteFile(jsonPath2);
        }
    }

    [Fact]
    public async Task SampleTests_WithOptInFlakyMarker_ClassifiesAsInconsistentOnRerun()
    {
        string root = FindCultureGuardRoot();
        string sampleProject = Path.Combine(root, "samples", "CultureGuard.SampleTests", "CultureGuard.SampleTests.csproj");
        string markerFile = Path.Combine(Path.GetTempPath(), $"cg-flaky-{Guid.NewGuid():N}.marker");

        try
        {
            IProcessRunner runner = new EnvInjectingProcessRunner(
                new ProcessRunner(),
                new Dictionary<string, string?> { ["CULTUREGUARD_SIMULATE_FLAKY_FILE"] = markerFile });

            CliOptions options = CliParser.Parse([sampleProject, "--cultures", "en-US,tr-TR"]);
            CultureGuardOrchestrator orchestrator = new(runner);

            CultureGuardReport report = await orchestrator.ExecuteAsync(options, TestContext.Current.CancellationToken);

            TestComparisonResult flaky = Assert.Single(report.Tests, t => t.MethodName == "OptIn_Flaky_Control");
            Assert.Equal(TestCategory.InconsistentOnRerun, flaky.Category);
            Assert.Equal("tr-TR", Assert.Single(flaky.InconsistentCultures));
            Assert.Equal(TestOutcome.Fail, flaky.ResultsByCulture["tr-TR"].Pass1Outcome);
            Assert.Equal(TestOutcome.Pass, flaky.ResultsByCulture["tr-TR"].Pass2Outcome);
        }
        finally
        {
            TryDeleteFile(markerFile);
        }
    }

    [Fact]
    public async Task InvalidCulture_ReturnsExitCode2WithExplicitError()
    {
        string root = FindCultureGuardRoot();
        string probeProject = Path.Combine(root, "samples", "CultureGuard.CultureProbe", "CultureGuard.CultureProbe.csproj");

        StringWriter stdout = new();
        StringWriter stderr = new();
        int exitCode = await Program.RunAsync([probeProject, "--cultures", "en-US,xx-INVALID"], stdout, stderr, new ProcessRunner(), TestContext.Current.CancellationToken);

        Assert.Equal(2, exitCode);
        Assert.Contains("[CultureGuard:UnapplicableCulture]", stderr.ToString());
        Assert.Contains("not available or not recognized", stderr.ToString());
    }

    [Fact]
    public async Task InvalidCulture_WithTurkishLang_ReturnsExitCode2WithTurkishError()
    {
        string root = FindCultureGuardRoot();
        string probeProject = Path.Combine(root, "samples", "CultureGuard.CultureProbe", "CultureGuard.CultureProbe.csproj");

        StringWriter stdout = new();
        StringWriter stderr = new();
        int exitCode = await Program.RunAsync([probeProject, "--cultures", "en-US,xx-INVALID", "--lang", "tr"], stdout, stderr, new ProcessRunner(), TestContext.Current.CancellationToken);

        Assert.Equal(2, exitCode);
        Assert.Contains("[CultureGuard:UnapplicableCulture]", stderr.ToString());
        Assert.Contains("Uygulanamayan veya sistemde tanımlı olmayan kültür", stderr.ToString());
    }

    [Fact]
    public async Task EmptyTestSuite_And_MissingReport_ReturnExplicitErrors()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"cg-fake-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        string fakeCsproj = Path.Combine(tempDir, "Fake.csproj");
        string fakeDll = Path.Combine(tempDir, "Fake.dll");
        await File.WriteAllTextAsync(fakeCsproj, "<Project />", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(fakeDll, "stub", TestContext.Current.CancellationToken);

        try
        {
            // Case 1: Empty test suite
            FakeProcessRunner emptyRunner = new(fakeDll, writeXml: path =>
                File.WriteAllText(path, """<assemblies><assembly name="Fake.dll" total="0" passed="0" failed="0" skipped="0" errors="0" time="0.01" /></assemblies>"""));

            CultureGuardOrchestrator emptyOrch = new(emptyRunner);
            CultureGuardException emptyEx = await Assert.ThrowsAsync<CultureGuardException>(() =>
                emptyOrch.ExecuteAsync(CliParser.Parse([fakeCsproj, "--cultures", "en-US", "--no-build"]), TestContext.Current.CancellationToken));
            Assert.Equal(CultureGuardErrorCode.EmptyTestSuite, emptyEx.Code);

            // Case 2: Missing report
            FakeProcessRunner missingReportRunner = new(fakeDll, writeXml: null, testExitCode: 1);
            CultureGuardOrchestrator missingOrch = new(missingReportRunner);
            CultureGuardException missingEx = await Assert.ThrowsAsync<CultureGuardException>(() =>
                missingOrch.ExecuteAsync(CliParser.Parse([fakeCsproj, "--cultures", "en-US", "--no-build"]), TestContext.Current.CancellationToken));
            Assert.Equal(CultureGuardErrorCode.MissingReport, missingEx.Code);

            // Case 3: Runner error (non-zero exit with 0 failed tests)
            FakeProcessRunner runnerErrorRunner = new(fakeDll, writeXml: path =>
                File.WriteAllText(path, """
                    <assemblies>
                      <assembly name="Fake.dll" total="1" passed="1" failed="0" skipped="0" errors="0" time="0.01">
                        <collection name="C" total="1" passed="1" failed="0" skipped="0" time="0.01">
                          <test id="1" name="N.C.M" type="N.C" method="M" time="0.01" result="Pass" />
                        </collection>
                      </assembly>
                    </assemblies>
                    """),
                testExitCode: 3);

            CultureGuardOrchestrator errOrch = new(runnerErrorRunner);
            CultureGuardException errEx = await Assert.ThrowsAsync<CultureGuardException>(() =>
                errOrch.ExecuteAsync(CliParser.Parse([fakeCsproj, "--cultures", "en-US", "--no-build"]), TestContext.Current.CancellationToken));
            Assert.Equal(CultureGuardErrorCode.RunnerError, errEx.Code);
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public async Task ProgramRun_PerfolizerStylePartialNotRunWithoutFailures_ReturnsExitCodeZeroAndReportsAmbiguousMatch()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"cg-perf-ok-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        string fakeCsproj = Path.Combine(tempDir, "FakePerfolizer.csproj");
        string fakeDll = Path.Combine(tempDir, "FakePerfolizer.dll");
        string jsonPath = Path.Combine(tempDir, "report.json");
        await File.WriteAllTextAsync(fakeCsproj, "<Project />", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(fakeDll, "stub", TestContext.Current.CancellationToken);

        try
        {
            CultureAwareFakeProcessRunner runner = new(fakeDll, (culture, xmlPath, methodFilters) =>
            {
                bool includeNormal = methodFilters.Count == 0;
                string xml = BuildPerfolizerStyleXml(culture, normalTestCount: includeNormal ? 5 : 0, deltaTestCount: 15, failFirstDeltaInArabic: false);
                File.WriteAllText(xmlPath, xml);
                return 0;
            });

            StringWriter stdout = new();
            StringWriter stderr = new();
            int exitCode = await Program.RunAsync(
                [fakeCsproj, "--no-build", "--json", jsonPath],
                stdout,
                stderr,
                runner,
                TestContext.Current.CancellationToken);

            Assert.Equal(0, exitCode);
            Assert.Equal(string.Empty, stderr.ToString());
            Assert.Equal(CliOptions.DefaultCultures.Count, runner.TestInvocations); // Pass 1 only; no wasted Pass 2 rerun.

            string consoleText = stdout.ToString();
            Assert.Contains("Total tests                     : 20", consoleText);
            Assert.Contains("Ambiguous match (not an error)  : 45", consoleText);
            Assert.Contains("Comparison entries              : 50", consoleText);
            Assert.Contains("Failed in Specific Cultures (0)", consoleText);
            Assert.Contains("Ambiguous Matches (45)", consoleText);
            Assert.Contains("JSON report written:", consoleText);

            using JsonDocument doc = JsonDocument.Parse(await File.ReadAllTextAsync(jsonPath, TestContext.Current.CancellationToken));
            JsonElement summary = doc.RootElement.GetProperty("summary");
            Assert.Equal(20, summary.GetProperty("totalTests").GetInt32());
            Assert.Equal(5, summary.GetProperty("passedEverywhere").GetInt32());
            Assert.Equal(0, summary.GetProperty("cultureDependent").GetInt32());
            Assert.Equal(0, summary.GetProperty("alwaysFailing").GetInt32());
            Assert.Equal(0, summary.GetProperty("inconsistentOnRerun").GetInt32());
            Assert.Equal(45, summary.GetProperty("ambiguousMatch").GetInt32());
            Assert.Equal(50, summary.GetProperty("comparisonEntries").GetInt32());
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public async Task ProgramRun_PerfolizerStylePartialNotRunWithRealFailure_ReturnsExitCodeOneAndRunsPass2()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"cg-perf-fail-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        string fakeCsproj = Path.Combine(tempDir, "FakePerfolizer.csproj");
        string fakeDll = Path.Combine(tempDir, "FakePerfolizer.dll");
        string jsonPath = Path.Combine(tempDir, "report.json");
        await File.WriteAllTextAsync(fakeCsproj, "<Project />", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(fakeDll, "stub", TestContext.Current.CancellationToken);

        try
        {
            CultureAwareFakeProcessRunner runner = new(fakeDll, (culture, xmlPath, methodFilters) =>
            {
                bool includeNormal = methodFilters.Count == 0;
                string xml = BuildPerfolizerStyleXml(culture, normalTestCount: includeNormal ? 5 : 0, deltaTestCount: 15, failFirstDeltaInArabic: true);
                File.WriteAllText(xmlPath, xml);
                return culture == "ar-SA" ? 1 : 0;
            });

            StringWriter stdout = new();
            StringWriter stderr = new();
            int exitCode = await Program.RunAsync(
                [fakeCsproj, "--no-build", "--json", jsonPath],
                stdout,
                stderr,
                runner,
                TestContext.Current.CancellationToken);

            Assert.Equal(1, exitCode);
            Assert.Equal(string.Empty, stderr.ToString());
            Assert.Equal(2 * CliOptions.DefaultCultures.Count, runner.TestInvocations);

            using JsonDocument doc = JsonDocument.Parse(await File.ReadAllTextAsync(jsonPath, TestContext.Current.CancellationToken));
            JsonElement summary = doc.RootElement.GetProperty("summary");
            Assert.Equal(20, summary.GetProperty("totalTests").GetInt32());
            Assert.Equal(5, summary.GetProperty("passedEverywhere").GetInt32());
            Assert.Equal(1, summary.GetProperty("cultureDependent").GetInt32());
            Assert.Equal(0, summary.GetProperty("inconsistentOnRerun").GetInt32());
            Assert.Equal(44, summary.GetProperty("ambiguousMatch").GetInt32());
            Assert.Equal(50, summary.GetProperty("comparisonEntries").GetInt32());
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    private static string BuildPerfolizerStyleXml(
        string culture,
        int normalTestCount,
        int deltaTestCount,
        bool failFirstDeltaInArabic)
    {
        int total = normalTestCount + deltaTestCount;
        int failed = failFirstDeltaInArabic && culture == "ar-SA" && deltaTestCount > 0 ? 1 : 0;
        int passed = total - failed;

        StringBuilder sb = new();
        sb.AppendLine("<assemblies schema-version=\"3\">");
        sb.AppendLine($"  <assembly name=\"FakePerfolizer.dll\" total=\"{total}\" passed=\"{passed}\" failed=\"{failed}\" skipped=\"0\" errors=\"0\" time=\"0.10\">");
        sb.AppendLine($"    <collection name=\"ModalityDetectorTests\" total=\"{total}\" passed=\"{passed}\" failed=\"{failed}\" skipped=\"0\" time=\"0.10\">");

        for (int i = 1; i <= normalTestCount; i++)
        {
            sb.AppendLine($"      <test id=\"{Guid.NewGuid()}\" name=\"Perfolizer.Tests.BasicTests.Check_{i}\" type=\"Perfolizer.Tests.BasicTests\" method=\"Check_{i}\" time=\"0.001\" result=\"Pass\" />");
        }

        for (int i = 1; i <= deltaTestCount; i++)
        {
            string invariant = (i / 100.0m).ToString("0.00", CultureInfo.InvariantCulture);
            string delta = culture switch
            {
                "tr-TR" or "de-DE" => invariant.Replace('.', ','),
                "ar-SA" => invariant.Replace('.', '\u066B'),
                _ => invariant
            };
            string displayName = $"Perfolizer.Tests.ModalityDetectorTests.CloseModesTest(name: \\&quot;CloseModes({delta})\\&quot;)";
            bool shouldFail = failFirstDeltaInArabic && culture == "ar-SA" && i == 1;
            if (shouldFail)
            {
                sb.AppendLine($"      <test id=\"{Guid.NewGuid()}\" name=\"{displayName}\" type=\"Perfolizer.Tests.ModalityDetectorTests\" method=\"CloseModesTest\" time=\"0.002\" result=\"Fail\">");
                sb.AppendLine("        <failure exception-type=\"Xunit.Sdk.EqualException\"><message>Expected: 2\nActual:   1</message></failure>");
                sb.AppendLine("      </test>");
            }
            else
            {
                sb.AppendLine($"      <test id=\"{Guid.NewGuid()}\" name=\"{displayName}\" type=\"Perfolizer.Tests.ModalityDetectorTests\" method=\"CloseModesTest\" time=\"0.001\" result=\"Pass\" />");
            }
        }

        sb.AppendLine("    </collection>");
        sb.AppendLine("  </assembly>");
        sb.AppendLine("</assemblies>");
        return sb.ToString();
    }

    private static Dictionary<string, string> HashTrackedProjectFiles(string projectDir)
    {
        Dictionary<string, string> hashes = new(StringComparer.OrdinalIgnoreCase);
        foreach (string file in Directory.GetFiles(projectDir, "*.*", SearchOption.TopDirectoryOnly))
        {
            byte[] bytes = File.ReadAllBytes(file);
            hashes[Path.GetFileName(file)] = Convert.ToHexString(SHA256.HashData(bytes));
        }
        return hashes;
    }

    private static string[] ReadStringArray(JsonElement arrayElement) =>
        arrayElement.EnumerateArray().Select(e => e.GetString() ?? string.Empty).ToArray();

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
            // Ignore cleanup failure.
        }
    }

    private sealed class EnvInjectingProcessRunner(
        IProcessRunner inner,
        IReadOnlyDictionary<string, string?> extraEnv) : IProcessRunner
    {
        public Task<ProcessRunResult> RunAsync(ProcessRunRequest request, CancellationToken cancellationToken = default)
        {
            Dictionary<string, string?> merged = new(StringComparer.OrdinalIgnoreCase);
            if (request.EnvironmentVariables is not null)
            {
                foreach ((string k, string? v) in request.EnvironmentVariables)
                {
                    merged[k] = v;
                }
            }
            foreach ((string k, string? v) in extraEnv)
            {
                merged[k] = v;
            }

            return inner.RunAsync(request with { EnvironmentVariables = merged }, cancellationToken);
        }
    }

    private sealed class FakeProcessRunner(string fakeDllPath, Action<string>? writeXml, int testExitCode = 0) : IProcessRunner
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
                        ["AssemblyName"] = "Fake"
                    }
                });

                return Task.FromResult(new ProcessRunResult("dotnet msbuild", 0, json, string.Empty, 0.01));
            }

            int xmlIndex = -1;
            for (int i = 0; i < request.Arguments.Count - 1; i++)
            {
                if (request.Arguments[i] == "-xml")
                {
                    xmlIndex = i + 1;
                    break;
                }
            }

            if (xmlIndex >= 0 && writeXml is not null)
            {
                writeXml(request.Arguments[xmlIndex]);
            }

            return Task.FromResult(new ProcessRunResult("dotnet Fake.dll", testExitCode, string.Empty, "simulated", 0.01));
        }
    }

    private sealed class CultureAwareFakeProcessRunner(
        string fakeDllPath,
        Func<string, string, IReadOnlyList<string>, int> handleRun) : IProcessRunner
    {
        public int TestInvocations { get; private set; }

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
                        ["AssemblyName"] = "FakePerfolizer"
                    }
                });

                return Task.FromResult(new ProcessRunResult("dotnet msbuild", 0, json, string.Empty, 0.01));
            }

            TestInvocations++;
            string culture = "en-US";
            string xmlPath = string.Empty;
            List<string> methodFilters = [];

            for (int i = 0; i < request.Arguments.Count - 1; i++)
            {
                if (request.Arguments[i] == "-culture")
                {
                    culture = request.Arguments[i + 1];
                }
                else if (request.Arguments[i] == "-xml")
                {
                    xmlPath = request.Arguments[i + 1];
                }
                else if (request.Arguments[i] == "-method")
                {
                    methodFilters.Add(request.Arguments[i + 1]);
                }
            }

            int exitCode = handleRun(culture, xmlPath, methodFilters);
            return Task.FromResult(new ProcessRunResult($"dotnet FakePerfolizer.dll -culture {culture}", exitCode, string.Empty, string.Empty, 0.01));
        }
    }
}

[CollectionDefinition("EndToEnd", DisableParallelization = true)]
public sealed class EndToEndCollectionDefinition;
