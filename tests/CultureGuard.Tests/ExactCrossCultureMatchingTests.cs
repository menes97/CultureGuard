using CultureGuard.Cli;
using CultureGuard.Core;
using CultureGuard.Models;
using Xunit;

namespace CultureGuard.Tests;

public sealed class ExactCrossCultureMatchingTests
{
    private static readonly IReadOnlyList<string> FiveCultures =
    [
        "en-US",
        "tr-TR",
        "de-DE",
        "ar-SA",
        "th-TH"
    ];

    private static readonly ProjectMetadata MsTestMetadata = new(
        ProjectPath: "C:\\demo\\Nager.Date.UnitTest.csproj",
        AssemblyName: "Nager.Date.UnitTest",
        TargetFramework: "net10.0",
        TargetPath: "C:\\demo\\bin\\Debug\\net10.0\\Nager.Date.UnitTest.dll",
        OutputType: "Library",
        UsesMicrosoftTestingPlatformRunner: false,
        RunnerKind: TestRunnerKind.VsTest,
        FrameworkKind: TestFrameworkKind.MSTest);

    private static CliOptions MakeOptions(IReadOnlyList<string> cultures) =>
        new(
            ProjectPath: MsTestMetadata.ProjectPath,
            Cultures: cultures,
            Configuration: "Debug",
            TargetFramework: "net10.0",
            JsonOutputPath: null,
            NoBuild: true,
            NoRerun: false,
            Verbose: false,
            TimeoutSeconds: 60,
            ShowHelp: false,
            ShowVersion: false);

    [Fact]
    public void Analyze_NagerDateMsTestIntegerPairsAcrossFiveCultures_MatchesAllWithoutAmbiguousMatches()
    {
        const string trx = """
            <?xml version="1.0" encoding="utf-8"?>
            <TestRun id="run-nager" name="nager" xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010">
              <Results>
                <UnitTestResult executionId="e1" testId="1e94596c-df4f-8abc-ac6d-73b363594e3f" testName="TestNationalDaysAreObservances (&quot;INTERNATIONALWOMENSDAY-01&quot;,3,8)" duration="00:00:00.0010000" outcome="Passed" />
                <UnitTestResult executionId="e2" testId="187d3254-a840-8e99-b9df-e61995aacbed" testName="TestNationalDaysAreObservances (&quot;PEOPLESSOVEREIGNTYDAY-01&quot;,2,28)" duration="00:00:00.0010000" outcome="Passed" />
                <UnitTestResult executionId="e3" testId="148fb7da-b3d7-8bba-941e-34eab331f82f" testName="TestPublicHolidayCount (2017,13)" duration="00:00:00.0010000" outcome="Passed" />
                <UnitTestResult executionId="e4" testId="1b4db7ba-9b96-8e19-99bf-c6e9ddd3724b" testName="TestHolidays2014 (10,29)" duration="00:00:00.0010000" outcome="Passed" />
                <UnitTestResult executionId="e5" testId="00000000-0000-0000-0000-000000000099" testName="IgnoredHolidayTest" duration="00:00:00.0000000" outcome="NotExecuted" />
              </Results>
              <TestDefinitions>
                <UnitTest id="1e94596c-df4f-8abc-ac6d-73b363594e3f" name="TestNationalDaysAreObservances (&quot;INTERNATIONALWOMENSDAY-01&quot;,3,8)" storage="nager.date.unittest.dll">
                  <TestMethod className="Nager.Date.UnitTest.Countries.BeninTest" name="TestNationalDaysAreObservances" />
                </UnitTest>
                <UnitTest id="187d3254-a840-8e99-b9df-e61995aacbed" name="TestNationalDaysAreObservances (&quot;PEOPLESSOVEREIGNTYDAY-01&quot;,2,28)" storage="nager.date.unittest.dll">
                  <TestMethod className="Nager.Date.UnitTest.Countries.BeninTest" name="TestNationalDaysAreObservances" />
                </UnitTest>
                <UnitTest id="148fb7da-b3d7-8bba-941e-34eab331f82f" name="TestPublicHolidayCount (2017,13)" storage="nager.date.unittest.dll">
                  <TestMethod className="Nager.Date.UnitTest.Countries.HungaryTest" name="TestPublicHolidayCount" />
                </UnitTest>
                <UnitTest id="1b4db7ba-9b96-8e19-99bf-c6e9ddd3724b" name="TestHolidays2014 (10,29)" storage="nager.date.unittest.dll">
                  <TestMethod className="Nager.Date.UnitTest.Countries.TurkeyTest" name="TestHolidays2014" />
                </UnitTest>
                <UnitTest id="00000000-0000-0000-0000-000000000099" name="IgnoredHolidayTest" storage="nager.date.unittest.dll">
                  <TestMethod className="Nager.Date.UnitTest.Countries.TurkeyTest" name="IgnoredHolidayTest" />
                </UnitTest>
              </TestDefinitions>
              <ResultSummary outcome="Completed">
                <Counters total="5" executed="4" passed="4" failed="0" notExecuted="1" />
              </ResultSummary>
            </TestRun>
            """;

        List<CultureRunResult> pass1 = [];
        foreach (string culture in FiveCultures)
        {
            ParsedAssemblyReport parsed = TrxParser.ParseContent(trx, culture);
            pass1.Add(MakeRun(culture, 1, parsed.Tests));
        }

        IReadOnlyList<string> candidates = ResultAnalyzer.FindCultureDependentCandidateMethods(pass1);
        Assert.Empty(candidates);

        CultureGuardReport report = ResultAnalyzer.Analyze(
            MsTestMetadata,
            MakeOptions(FiveCultures),
            FiveCultures,
            pass1,
            []);

        Assert.Equal(5, report.Summary.TotalTests);
        Assert.Equal(5, report.Summary.ComparisonEntries);
        Assert.Equal(4, report.Summary.PassedEverywhere);
        Assert.Equal(1, report.Summary.Skipped);
        Assert.Equal(0, report.Summary.CultureDependent);
        Assert.Equal(0, report.Summary.AlwaysFailing);
        Assert.Equal(0, report.Summary.InconsistentOnRerun);
        Assert.Equal(0, report.Summary.AmbiguousMatch);

        TestComparisonResult womensDay = Assert.Single(
            report.Tests,
            t => t.DisplayName.Contains("INTERNATIONALWOMENSDAY-01", StringComparison.Ordinal));
        Assert.Equal(TestCategory.PassedEverywhere, womensDay.Category);
        Assert.Equal("1e94596c-df4f-8abc-ac6d-73b363594e3f", womensDay.TestId);
        Assert.Equal(FiveCultures, womensDay.PassingCultures);
        Assert.Empty(womensDay.NotRunCultures);
    }

    [Fact]
    public void Analyze_ExactMatchedIntegerPairWithCultureFailure_DetectsCultureDependentAndInconsistentOnRerun()
    {
        const string id = "1e94596c-df4f-8abc-ac6d-73b363594e3f";
        const string type = "Nager.Date.UnitTest.Countries.BeninTest";
        const string method = "TestNationalDaysAreObservances";
        const string parameters = "(\"INTERNATIONALWOMENSDAY-01\",3,8)";
        const string displayName = $"{type}.{method} {parameters}";

        List<CultureRunResult> pass1 = FiveCultures
            .Select(culture => MakeRun(culture, 1,
            [
                MakeTest(
                    id,
                    displayName,
                    type,
                    method,
                    parameters,
                    culture == "tr-TR" ? TestOutcome.Fail : TestOutcome.Pass,
                    expected: culture == "tr-TR" ? "True" : null,
                    actual: culture == "tr-TR" ? "False" : null)
            ]))
            .ToList();

        IReadOnlyList<string> candidates = ResultAnalyzer.FindCultureDependentCandidateMethods(pass1);
        Assert.Equal(new[] { $"{type}.{method}" }, candidates);

        // Deterministic rerun -> CultureDependent
        List<CultureRunResult> pass2Deterministic = FiveCultures
            .Select(culture => MakeRun(culture, 2,
            [
                MakeTest(
                    id,
                    displayName,
                    type,
                    method,
                    parameters,
                    culture == "tr-TR" ? TestOutcome.Fail : TestOutcome.Pass)
            ]))
            .ToList();

        CultureGuardReport deterministicReport = ResultAnalyzer.Analyze(
            MsTestMetadata,
            MakeOptions(FiveCultures),
            FiveCultures,
            pass1,
            pass2Deterministic);

        Assert.Equal(1, deterministicReport.Summary.TotalTests);
        Assert.Equal(1, deterministicReport.Summary.ComparisonEntries);
        Assert.Equal(1, deterministicReport.Summary.CultureDependent);
        Assert.Equal(0, deterministicReport.Summary.AmbiguousMatch);
        TestComparisonResult det = Assert.Single(deterministicReport.Tests);
        Assert.Equal("tr-TR", Assert.Single(det.FailingCultures));
        Assert.Equal<string>(["en-US", "de-DE", "ar-SA", "th-TH"], det.PassingCultures);
        Assert.Empty(det.NotRunCultures);
        Assert.Equal(TestOutcome.Fail, det.ResultsByCulture["tr-TR"].Pass2Outcome);

        // Flaky rerun (tr-TR passes on Pass 2) -> InconsistentOnRerun
        List<CultureRunResult> pass2Flaky = FiveCultures
            .Select(culture => MakeRun(culture, 2,
            [
                MakeTest(id, displayName, type, method, parameters, TestOutcome.Pass)
            ]))
            .ToList();

        CultureGuardReport flakyReport = ResultAnalyzer.Analyze(
            MsTestMetadata,
            MakeOptions(FiveCultures),
            FiveCultures,
            pass1,
            pass2Flaky);

        Assert.Equal(1, flakyReport.Summary.InconsistentOnRerun);
        Assert.Equal(0, flakyReport.Summary.AmbiguousMatch);
        TestComparisonResult flaky = Assert.Single(flakyReport.Tests);
        Assert.Equal("tr-TR", Assert.Single(flaky.InconsistentCultures));
        Assert.Equal(TestOutcome.Fail, flaky.ResultsByCulture["tr-TR"].Pass1Outcome);
        Assert.Equal(TestOutcome.Pass, flaky.ResultsByCulture["tr-TR"].Pass2Outcome);
    }

    [Fact]
    public void Analyze_DuplicateIdsWithDifferentParameters_NeverMergesDistinctRows()
    {
        // Case 1: MSTest <InnerResults> rows sharing the same testId with distinct integer-pair parameters.
        const string innerResultsTrx = """
            <?xml version="1.0" encoding="utf-8"?>
            <TestRun id="run-inner" name="inner" xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010">
              <Results>
                <UnitTestResult executionId="parent" testId="shared-mstest-id" testName="TestNationalDaysAreObservances" duration="00:00:00.002" outcome="Passed">
                  <InnerResults>
                    <UnitTestResult executionId="c1" testId="shared-mstest-id" testName="TestNationalDaysAreObservances (&quot;INTERNATIONALWOMENSDAY-01&quot;,3,8)" duration="00:00:00.001" outcome="Passed" />
                    <UnitTestResult executionId="c2" testId="shared-mstest-id" testName="TestNationalDaysAreObservances (&quot;PEOPLESSOVEREIGNTYDAY-01&quot;,2,28)" duration="00:00:00.001" outcome="Passed" />
                  </InnerResults>
                </UnitTestResult>
              </Results>
              <TestDefinitions>
                <UnitTest id="shared-mstest-id" name="TestNationalDaysAreObservances" storage="nager.date.unittest.dll">
                  <TestMethod className="Nager.Date.UnitTest.Countries.BeninTest" name="TestNationalDaysAreObservances" />
                </UnitTest>
              </TestDefinitions>
              <ResultSummary outcome="Completed" />
            </TestRun>
            """;

        List<CultureRunResult> innerPass1 = FiveCultures
            .Select(culture => MakeRun(culture, 1, TrxParser.ParseContent(innerResultsTrx, culture).Tests))
            .ToList();

        CultureGuardReport innerReport = ResultAnalyzer.Analyze(
            MsTestMetadata,
            MakeOptions(FiveCultures),
            FiveCultures,
            innerPass1,
            []);

        Assert.Equal(2, innerReport.Summary.TotalTests);
        Assert.Equal(2, innerReport.Summary.ComparisonEntries);
        Assert.Equal(2, innerReport.Summary.PassedEverywhere);
        Assert.Equal(0, innerReport.Summary.AmbiguousMatch);
        Assert.Equal(2, innerReport.Tests.Select(t => t.MatchKey).Distinct(StringComparer.Ordinal).Count());

        // Case 2: Same UniqueId across cultures but DIFFERENT parameter names/values (must NEVER merge by ID alone).
        IReadOnlyList<string> twoCultures = ["en-US", "tr-TR"];
        CultureRunResult enDiff = MakeRun("en-US", 1,
        [
            MakeTest("same-id", "Demo.T.Check (\"ALPHA\",1)", "Demo.T", "Check", "(\"ALPHA\",1)", TestOutcome.Pass)
        ]);
        CultureRunResult trDiff = MakeRun("tr-TR", 1,
        [
            MakeTest("same-id", "Demo.T.Check (\"BETA\",2)", "Demo.T", "Check", "(\"BETA\",2)", TestOutcome.Pass)
        ]);

        CultureGuardReport diffReport = ResultAnalyzer.Analyze(
            MsTestMetadata,
            MakeOptions(twoCultures),
            twoCultures,
            [enDiff, trDiff],
            []);

        Assert.Equal(1, diffReport.Summary.TotalTests);
        Assert.Equal(2, diffReport.Summary.ComparisonEntries);
        Assert.Equal(0, diffReport.Summary.PassedEverywhere);
        Assert.Equal(2, diffReport.Summary.AmbiguousMatch);

        // Case 3: IbanNet-style shared UniqueId with per-run varying proxy suffixes across cultures.
        Dictionary<string, string> proxySuffixByCulture = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en-US"] = "015f0532",
            ["tr-TR"] = "0016551a",
            ["de-DE"] = "00303377",
            ["ar-SA"] = "01eea4eb",
            ["th-TH"] = "0319eadc"
        };

        List<CultureRunResult> ibanPass1 = FiveCultures
            .Select(culture =>
            {
                string suffix = proxySuffixByCulture[culture];
                string p1 = $"(builder: Substitute.IBankAccountBuilder|{suffix}, countryCode: \"NL\")";
                string p2 = $"(builder: Substitute.IBankAccountBuilder|{suffix}, countryCode: \"ZZ\")";
                return MakeRun(culture, 1,
                [
                    MakeTest("2d15169d-2849-8034-f5bc-585cd4a99d05", $"IbanNet.WithCountryTests.Given_invalid_arg{p1}", "IbanNet.WithCountryTests", "Given_invalid_arg", p1, TestOutcome.Pass),
                    MakeTest("2d15169d-2849-8034-f5bc-585cd4a99d05", $"IbanNet.WithCountryTests.Given_invalid_arg{p2}", "IbanNet.WithCountryTests", "Given_invalid_arg", p2, TestOutcome.Pass)
                ]);
            })
            .ToList();

        CultureGuardReport ibanReport = ResultAnalyzer.Analyze(
            MsTestMetadata,
            MakeOptions(FiveCultures),
            FiveCultures,
            ibanPass1,
            []);

        Assert.Equal(2, ibanReport.Summary.TotalTests);
        Assert.Equal(10, ibanReport.Summary.ComparisonEntries);
        Assert.Equal(0, ibanReport.Summary.PassedEverywhere);
        Assert.Equal(10, ibanReport.Summary.AmbiguousMatch);
    }

    [Fact]
    public void Analyze_IntraRunExactCollisions_PreserveCollisionsAndDoNotPromoteDuplicateEntries()
    {
        IReadOnlyList<string> cultures = ["en-US", "tr-TR"];

        // Case 1: Two identical raw (id + method + displayName) entries inside the same run.
        CultureRunResult enSameDup = MakeRun("en-US", 1,
        [
            MakeTest("dup-id", "Demo.T.Holiday (3,8)", "Demo.T", "Holiday", "(3,8)", TestOutcome.Pass),
            MakeTest("dup-id", "Demo.T.Holiday (3,8)", "Demo.T", "Holiday", "(3,8)", TestOutcome.Fail, expected: "1", actual: "2")
        ]);
        CultureRunResult trSameDup = MakeRun("tr-TR", 1,
        [
            MakeTest("dup-id", "Demo.T.Holiday (3,8)", "Demo.T", "Holiday", "(3,8)", TestOutcome.Pass),
            MakeTest("dup-id", "Demo.T.Holiday (3,8)", "Demo.T", "Holiday", "(3,8)", TestOutcome.Fail, expected: "1", actual: "2")
        ]);

        CultureGuardReport sameDupReport = ResultAnalyzer.Analyze(
            MsTestMetadata,
            MakeOptions(cultures),
            cultures,
            [enSameDup, trSameDup],
            []);

        Assert.Equal(2, sameDupReport.Summary.TotalTests);
        Assert.DoesNotContain(sameDupReport.Tests, t => t.MatchKey.StartsWith("exact:", StringComparison.Ordinal));
        Assert.Contains(sameDupReport.Tests, t => t.MatchKey.EndsWith("#2", StringComparison.Ordinal));
        Assert.True(sameDupReport.Summary.CultureDependent > 0 || sameDupReport.Summary.AlwaysFailing > 0);

        // Case 2: Under a shared UniqueId, an integer pair (3,8) and a decimal (3.8) collide as (3,8) in tr-TR.
        CultureRunResult enCollision = MakeRun("en-US", 1,
        [
            MakeTest("shared-id", "Demo.T.Check (3,8)", "Demo.T", "Check", "(3,8)", TestOutcome.Pass),
            MakeTest("shared-id", "Demo.T.Check (3.8)", "Demo.T", "Check", "(3.8)", TestOutcome.Pass)
        ]);
        CultureRunResult trCollision = MakeRun("tr-TR", 1,
        [
            MakeTest("shared-id", "Demo.T.Check (3,8)", "Demo.T", "Check", "(3,8)", TestOutcome.Pass),
            MakeTest("shared-id", "Demo.T.Check (3,8)", "Demo.T", "Check", "(3,8)", TestOutcome.Fail, expected: "3.8", actual: "38")
        ]);

        CultureGuardReport collisionReport = ResultAnalyzer.Analyze(
            MsTestMetadata,
            MakeOptions(cultures),
            cultures,
            [enCollision, trCollision],
            []);

        Assert.Equal(2, collisionReport.Summary.TotalTests);
        Assert.DoesNotContain(collisionReport.Tests, t => t.MatchKey.StartsWith("exact:", StringComparison.Ordinal));
        Assert.Contains(collisionReport.Tests, t => t.Category == TestCategory.CultureDependent && t.FailingCultures.Contains("tr-TR"));
    }

    [Fact]
    public void Analyze_IntegerPairAndLocalizedDecimalWithDistinctIds_MatchesBothCleanlyWithoutCollision()
    {
        IReadOnlyList<string> cultures = ["en-US", "tr-TR", "de-DE"];

        CultureRunResult en = MakeRun("en-US", 1,
        [
            MakeTest("id-int-pair", "Demo.T.Check (3,8)", "Demo.T", "Check", "(3,8)", TestOutcome.Pass),
            MakeTest("id-decimal", "Demo.T.Check (3.8)", "Demo.T", "Check", "(3.8)", TestOutcome.Pass)
        ]);
        CultureRunResult tr = MakeRun("tr-TR", 1,
        [
            MakeTest("id-int-pair", "Demo.T.Check (3,8)", "Demo.T", "Check", "(3,8)", TestOutcome.Pass),
            MakeTest("id-decimal", "Demo.T.Check (3,8)", "Demo.T", "Check", "(3,8)", TestOutcome.Fail, expected: "3.8", actual: "38")
        ]);
        CultureRunResult de = MakeRun("de-DE", 1,
        [
            MakeTest("id-int-pair", "Demo.T.Check (3,8)", "Demo.T", "Check", "(3,8)", TestOutcome.Pass),
            MakeTest("id-decimal", "Demo.T.Check (3,8)", "Demo.T", "Check", "(3,8)", TestOutcome.Fail, expected: "3.8", actual: "38")
        ]);

        CultureGuardReport report = ResultAnalyzer.Analyze(
            MsTestMetadata,
            MakeOptions(cultures),
            cultures,
            [en, tr, de],
            []);

        Assert.Equal(2, report.Summary.TotalTests);
        Assert.Equal(2, report.Summary.ComparisonEntries);
        Assert.Equal(1, report.Summary.PassedEverywhere);
        Assert.Equal(1, report.Summary.CultureDependent);
        Assert.Equal(0, report.Summary.AmbiguousMatch);

        TestComparisonResult intPair = Assert.Single(report.Tests, t => t.TestId == "id-int-pair");
        Assert.Equal(TestCategory.PassedEverywhere, intPair.Category);
        Assert.Equal(cultures, intPair.PassingCultures);

        TestComparisonResult decRow = Assert.Single(report.Tests, t => t.TestId == "id-decimal");
        Assert.Equal(TestCategory.CultureDependent, decRow.Category);
        Assert.Equal("en-US", Assert.Single(decRow.PassingCultures));
        Assert.Equal<string>(["tr-TR", "de-DE"], decRow.FailingCultures);
    }

    [Fact]
    public void Analyze_LocalizedDecimalsAcrossFiveCulturesWithSameId_PreservesNumericMatchingWithoutSplittingSubsets()
    {
        // en-US & th-TH share "3.14"; tr-TR & de-DE share "3,14"; ar-SA uses "3\u066B14".
        // Partial-culture exact matching must NOT peel tr-TR+de-DE away from en-US+th-TH+ar-SA.
        const string id = "decimal-parse-id";
        List<CultureRunResult> pass1 =
        [
            MakeRun("en-US", 1, [MakeTest(id, "Demo.T.Decimal_Parse (\"3.14\",3.14)", "Demo.T", "Decimal_Parse", "(\"3.14\",3.14)", TestOutcome.Pass)]),
            MakeRun("tr-TR", 1, [MakeTest(id, "Demo.T.Decimal_Parse (\"3.14\",3,14)", "Demo.T", "Decimal_Parse", "(\"3.14\",3,14)", TestOutcome.Fail, expected: "3,14", actual: "314")]),
            MakeRun("de-DE", 1, [MakeTest(id, "Demo.T.Decimal_Parse (\"3.14\",3,14)", "Demo.T", "Decimal_Parse", "(\"3.14\",3,14)", TestOutcome.Fail, expected: "3,14", actual: "314")]),
            MakeRun("ar-SA", 1, [MakeTest(id, "Demo.T.Decimal_Parse (\"3.14\",3\u066B14)", "Demo.T", "Decimal_Parse", "(\"3.14\",3\u066B14)", TestOutcome.Pass)]),
            MakeRun("th-TH", 1, [MakeTest(id, "Demo.T.Decimal_Parse (\"3.14\",3.14)", "Demo.T", "Decimal_Parse", "(\"3.14\",3.14)", TestOutcome.Pass)])
        ];

        IReadOnlyList<string> candidates = ResultAnalyzer.FindCultureDependentCandidateMethods(pass1);
        Assert.Equal("Demo.T.Decimal_Parse", Assert.Single(candidates));

        CultureGuardReport report = ResultAnalyzer.Analyze(
            MsTestMetadata,
            MakeOptions(FiveCultures),
            FiveCultures,
            pass1,
            []);

        Assert.Equal(1, report.Summary.TotalTests);
        Assert.Equal(1, report.Summary.ComparisonEntries);
        Assert.Equal(1, report.Summary.CultureDependent);
        Assert.Equal(0, report.Summary.AmbiguousMatch);

        TestComparisonResult row = Assert.Single(report.Tests);
        Assert.Equal<string>(["en-US", "ar-SA", "th-TH"], row.PassingCultures);
        Assert.Equal<string>(["tr-TR", "de-DE"], row.FailingCultures);
        Assert.Empty(row.NotRunCultures);
    }

    [Fact]
    public void Analyze_QrCodeGeneratorStyleArabicBidiAndDifferentId_RemainsAmbiguousMatch()
    {
        List<CultureRunResult> pass1 = FiveCultures
            .Select(culture =>
            {
                bool isArabic = culture == "ar-SA";
                string id = isArabic
                    ? "bfb42a66-b1da-43e5-bda3-767a9707bf52"
                    : "98897808-93c0-4a5b-8f99-d3de532a720c";
                string parameters = isArabic
                    ? "(eci: ECI { Value = \u061C-1 })"
                    : "(eci: ECI { Value = -1 })";
                return MakeRun(culture, 1,
                [
                    MakeTest(
                        id,
                        $"Net.Codecrete.QrCodeGenerator.Test.ECITest.Encoding_NoAssociation{parameters}",
                        "Net.Codecrete.QrCodeGenerator.Test.ECITest",
                        "Encoding_NoAssociation",
                        parameters,
                        TestOutcome.Pass)
                ]);
            })
            .ToList();

        CultureGuardReport report = ResultAnalyzer.Analyze(
            MsTestMetadata,
            MakeOptions(FiveCultures),
            FiveCultures,
            pass1,
            []);

        Assert.Equal(1, report.Summary.TotalTests);
        Assert.Equal(2, report.Summary.ComparisonEntries);
        Assert.Equal(0, report.Summary.PassedEverywhere);
        Assert.Equal(2, report.Summary.AmbiguousMatch);
    }

    [Fact]
    public void Analyze_QuotedStringsMissingIdsAndDelimiterCharacters_StayConservativeAndCollisionFree()
    {
        IReadOnlyList<string> cultures = ["en-US", "tr-TR", "de-DE"];

        List<CultureRunResult> pass1 = cultures
            .Select(culture => MakeRun(culture, 1,
            [
                // Distinct quoted strings with same ID must remain distinct.
                MakeTest("quoted-shared", "Demo.T.Str (\"3.14\")", "Demo.T", "Str", "(\"3.14\")", TestOutcome.Pass),
                MakeTest("quoted-shared", "Demo.T.Str (\"3,14\")", "Demo.T", "Str", "(\"3,14\")", TestOutcome.Pass),
                // Exact raw names containing pipe/backslash must produce distinct escaped exact keys.
                MakeTest("pipe-1", "Demo.T.Pipe (\"a|b\",3,8)", "Demo.T", "Pipe", "(\"a|b\",3,8)", TestOutcome.Pass),
                MakeTest("pipe-2", "Demo.T.Pipe (\"a\\|b\",3,8)", "Demo.T", "Pipe", "(\"a\\|b\",3,8)", TestOutcome.Pass),
                // Missing UniqueId must NOT be promoted via ID-based exact matching.
                MakeTest(null, "Demo.T.NoId (\"X\",3,8)", "Demo.T", "NoId", "(\"X\",3,8)", TestOutcome.Pass)
            ]))
            .ToList();

        CultureGuardReport report = ResultAnalyzer.Analyze(
            MsTestMetadata,
            MakeOptions(cultures),
            cultures,
            pass1,
            []);

        Assert.Equal(5, report.Summary.TotalTests);
        Assert.Equal(4, report.Summary.PassedEverywhere);
        Assert.Equal(2, report.Summary.AmbiguousMatch); // NoId splits across en-US vs tr-TR/de-DE without UniqueId.

        List<TestComparisonResult> quotedRows = report.Tests.Where(t => t.MethodName == "Str").ToList();
        Assert.Equal(2, quotedRows.Count);
        Assert.NotEqual(quotedRows[0].MatchKey, quotedRows[1].MatchKey);

        List<TestComparisonResult> pipeRows = report.Tests.Where(t => t.MethodName == "Pipe").ToList();
        Assert.Equal(2, pipeRows.Count);
        Assert.NotEqual(pipeRows[0].MatchKey, pipeRows[1].MatchKey);
        Assert.All(pipeRows, row => Assert.Equal(TestCategory.PassedEverywhere, row.Category));
    }

    private static CultureRunResult MakeRun(string culture, int pass, IReadOnlyList<ParsedTestResult> tests) =>
        new(
            Culture: culture,
            PassNumber: pass,
            CommandLine: $"dotnet vstest Nager.Date.UnitTest.dll --culture {culture}",
            ExitCode: tests.Any(t => t.Outcome == TestOutcome.Fail) ? 1 : 0,
            ElapsedSeconds: 0.1,
            Total: tests.Count,
            Passed: tests.Count(t => t.Outcome == TestOutcome.Pass),
            Failed: tests.Count(t => t.Outcome == TestOutcome.Fail),
            Skipped: tests.Count(t => t.Outcome == TestOutcome.Skip),
            Errors: 0,
            Tests: tests);

    private static ParsedTestResult MakeTest(
        string? id,
        string displayName,
        string typeName,
        string methodName,
        string? parameters,
        TestOutcome outcome,
        string? expected = null,
        string? actual = null,
        string? skipReason = null) =>
        new(
            UniqueId: id,
            DisplayName: displayName,
            TypeName: typeName,
            MethodName: methodName,
            Parameters: parameters,
            Outcome: outcome,
            DurationSeconds: 0.01,
            ExceptionType: outcome == TestOutcome.Fail ? "Microsoft.VisualStudio.TestTools.UnitTesting.AssertFailedException" : null,
            FailureMessage: outcome == TestOutcome.Fail ? $"Assert.AreEqual failed. Expected:<{expected}>. Actual:<{actual}>." : null,
            StackTrace: null,
            Expected: expected,
            Actual: actual,
            SkipReason: skipReason,
            Output: null);
}
