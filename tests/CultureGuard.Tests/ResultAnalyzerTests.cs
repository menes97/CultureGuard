using System.Globalization;
using System.Text;
using System.Text.Json;
using CultureGuard.Cli;
using CultureGuard.Core;
using CultureGuard.Models;
using CultureGuard.Reporting;
using Xunit;

namespace CultureGuard.Tests;

public sealed class ResultAnalyzerTests
{
    private static readonly ProjectMetadata SampleMetadata = new(
        ProjectPath: "C:\\demo\\Sample.csproj",
        AssemblyName: "Sample",
        TargetFramework: "net10.0",
        TargetPath: "C:\\demo\\bin\\Debug\\net10.0\\Sample.dll",
        OutputType: "Exe",
        UsesMicrosoftTestingPlatformRunner: false);

    private static readonly CliOptions SampleOptions = new(
        ProjectPath: SampleMetadata.ProjectPath,
        Cultures: ["en-US", "tr-TR"],
        Configuration: "Debug",
        TargetFramework: null,
        JsonOutputPath: null,
        NoBuild: false,
        NoRerun: false,
        Verbose: false,
        TimeoutSeconds: 60,
        ShowHelp: false,
        ShowVersion: false);

    [Fact]
    public void Analyze_ClassifiesAllFiveCategoriesAndMatchesByIdAcrossCultures()
    {
        // Note: Theory display name differs slightly between en-US (3.14) and tr-TR (3,14),
        // but UniqueId ("id-theory-1") matches them accurately!
        CultureRunResult enPass1 = MakeRun("en-US", 1,
        [
            MakeTest("id-pass", "Demo.T.PassEverywhere", "Demo.T", "PassEverywhere", null, TestOutcome.Pass),
            MakeTest("id-theory-1", "Demo.T.Parse(x: \"3.14\", y: 3.14)", "Demo.T", "Parse", "(x: \"3.14\", y: 3.14)", TestOutcome.Pass),
            MakeTest("id-flaky", "Demo.T.Flaky", "Demo.T", "Flaky", null, TestOutcome.Pass),
            MakeTest("id-always", "Demo.T.AlwaysFail", "Demo.T", "AlwaysFail", null, TestOutcome.Fail, expected: "1", actual: "2"),
            MakeTest("id-skip", "Demo.T.Skipped", "Demo.T", "Skipped", null, TestOutcome.Skip, skipReason: "Not ready")
        ]);

        CultureRunResult trPass1 = MakeRun("tr-TR", 1,
        [
            MakeTest("id-pass", "Demo.T.PassEverywhere", "Demo.T", "PassEverywhere", null, TestOutcome.Pass),
            MakeTest("id-theory-1", "Demo.T.Parse(x: \"3.14\", y: 3,14)", "Demo.T", "Parse", "(x: \"3.14\", y: 3,14)", TestOutcome.Fail, expected: "3.14", actual: "314"),
            MakeTest("id-flaky", "Demo.T.Flaky", "Demo.T", "Flaky", null, TestOutcome.Fail, expected: "ok", actual: "flaky"),
            MakeTest("id-always", "Demo.T.AlwaysFail", "Demo.T", "AlwaysFail", null, TestOutcome.Fail, expected: "1", actual: "2"),
            MakeTest("id-skip", "Demo.T.Skipped", "Demo.T", "Skipped", null, TestOutcome.Skip, skipReason: "Not ready")
        ]);

        // Pass 2 confirms id-theory-1 is deterministic culture bug, while id-flaky passes on rerun -> InconsistentOnRerun!
        CultureRunResult enPass2 = MakeRun("en-US", 2,
        [
            MakeTest("id-theory-1", "Demo.T.Parse(x: \"3.14\", y: 3.14)", "Demo.T", "Parse", "(x: \"3.14\", y: 3.14)", TestOutcome.Pass),
            MakeTest("id-flaky", "Demo.T.Flaky", "Demo.T", "Flaky", null, TestOutcome.Pass)
        ]);

        CultureRunResult trPass2 = MakeRun("tr-TR", 2,
        [
            MakeTest("id-theory-1", "Demo.T.Parse(x: \"3.14\", y: 3,14)", "Demo.T", "Parse", "(x: \"3.14\", y: 3,14)", TestOutcome.Fail, expected: "3.14", actual: "314"),
            MakeTest("id-flaky", "Demo.T.Flaky", "Demo.T", "Flaky", null, TestOutcome.Pass)
        ]);

        CultureGuardReport report = ResultAnalyzer.Analyze(
            SampleMetadata,
            SampleOptions,
            ["en-US", "tr-TR"],
            [enPass1, trPass1],
            [enPass2, trPass2]);

        Assert.Equal(5, report.Summary.TotalTests);
        Assert.Equal(5, report.Summary.ComparisonEntries);
        Assert.Equal(1, report.Summary.PassedEverywhere);
        Assert.Equal(1, report.Summary.CultureDependent);
        Assert.Equal(1, report.Summary.InconsistentOnRerun);
        Assert.Equal(1, report.Summary.AlwaysFailing);
        Assert.Equal(1, report.Summary.Skipped);
        Assert.Equal(0, report.Summary.AmbiguousMatch);

        TestComparisonResult cultureDep = Assert.Single(report.Tests, t => t.Category == TestCategory.CultureDependent);
        Assert.Equal("id-theory-1", cultureDep.TestId);
        Assert.Equal("en-US", Assert.Single(cultureDep.PassingCultures));
        Assert.Equal("tr-TR", Assert.Single(cultureDep.FailingCultures));
        Assert.True(cultureDep.RerunCommands.ContainsKey("tr-TR"));
        Assert.Contains("-culture tr-TR", cultureDep.RerunCommands["tr-TR"]);
        Assert.Contains("-method Demo.T.Parse", cultureDep.RerunCommands["tr-TR"]);

        TestComparisonResult flaky = Assert.Single(report.Tests, t => t.Category == TestCategory.InconsistentOnRerun);
        Assert.Equal("id-flaky", flaky.TestId);
        Assert.Equal("tr-TR", Assert.Single(flaky.InconsistentCultures));

        StringWriter sw = new();
        TerminalReportWriter.Write(report, sw, verbose: true);
        string terminalOutput = sw.ToString();
        Assert.Contains("Multi-Culture Test Report", terminalOutput);
        Assert.Contains("Failed in Specific Cultures (1)", terminalOutput);
        Assert.Contains("Inconsistent on Rerun (1)", terminalOutput);
        Assert.Contains("Failed Everywhere (1)", terminalOutput);
        Assert.Contains("Skipped (1)", terminalOutput);
        Assert.Contains("Passed Everywhere (1)", terminalOutput);

        StringWriter swTr = new();
        TerminalReportWriter.Write(report, swTr, verbose: true, CliLanguage.Tr);
        string turkishOutput = swTr.ToString();
        Assert.Contains("Çoklu Kültür Test Raporu", turkishOutput);
        Assert.Contains("Yalnız Bazı Kültürlerde Kırılanlar (1)", turkishOutput);
        Assert.Contains("İkinci Çalıştırmada Tutarsız Olanlar (1)", turkishOutput);
        Assert.Contains("Her Yerde Kırılanlar (1)", turkishOutput);
        Assert.Contains("Atlananlar (1)", turkishOutput);
        Assert.Contains("Her Yerde Geçenler (1)", turkishOutput);

        string json = JsonReportWriter.Serialize(report);
        Assert.Contains("\"cultureDependent\": 1", json);
        Assert.Contains("\"inconsistentOnRerun\": 1", json);
    }

    [Fact]
    public void FindCultureDependentCandidateMethods_ExcludesAlwaysFailingAndPassedEverywhere()
    {
        CultureRunResult en = MakeRun("en-US", 1,
        [
            MakeTest("1", "A.B.Pass", "A.B", "Pass", null, TestOutcome.Pass),
            MakeTest("2", "A.B.AlwaysFail", "A.B", "AlwaysFail", null, TestOutcome.Fail),
            MakeTest("3", "A.B.TurkishBug", "A.B", "TurkishBug", null, TestOutcome.Pass)
        ]);

        CultureRunResult tr = MakeRun("tr-TR", 1,
        [
            MakeTest("1", "A.B.Pass", "A.B", "Pass", null, TestOutcome.Pass),
            MakeTest("2", "A.B.AlwaysFail", "A.B", "AlwaysFail", null, TestOutcome.Fail),
            MakeTest("3", "A.B.TurkishBug", "A.B", "TurkishBug", null, TestOutcome.Fail)
        ]);

        IReadOnlyList<string> candidates = ResultAnalyzer.FindCultureDependentCandidateMethods([en, tr]);
        Assert.Equal("A.B.TurkishBug", Assert.Single(candidates));
    }

    [Fact]
    public void Analyze_UnstableRandomGuidsAcrossCulturesAndReruns_MatchesByCanonicalSignatureAndParameters()
    {
        IReadOnlyList<string> cultures = ["en-US", "tr-TR", "de-DE", "ar-SA"];
        CliOptions options = SampleOptions with { Cultures = cultures };

        CultureRunResult enPass1 = MakeRun("en-US", 1,
        [
            MakeTest(Guid.NewGuid().ToString(), "Demo.T.PassEverywhere", "Demo.T", "PassEverywhere", null, TestOutcome.Pass),
            MakeTest(Guid.NewGuid().ToString(), "Demo.T.AlwaysFail", "Demo.T", "AlwaysFail", null, TestOutcome.Fail, expected: "1", actual: "2"),
            MakeTest(Guid.NewGuid().ToString(), "Demo.T.Skipped", "Demo.T", "Skipped", null, TestOutcome.Skip, skipReason: "Skip"),
            MakeTest(Guid.NewGuid().ToString(), "Demo.T.Flaky", "Demo.T", "Flaky", null, TestOutcome.Pass),
            MakeTest(Guid.NewGuid().ToString(), "Demo.T.Parse(input: \"3.14\", expected: 3.14)", "Demo.T", "Parse", "(input: \"3.14\", expected: 3.14)", TestOutcome.Pass),
            MakeTest(Guid.NewGuid().ToString(), "Demo.T.Parse(input: \"10.5\", expected: 10.5)", "Demo.T", "Parse", "(input: \"10.5\", expected: 10.5)", TestOutcome.Pass)
        ]);

        CultureRunResult trPass1 = MakeRun("tr-TR", 1,
        [
            MakeTest(Guid.NewGuid().ToString(), "Demo.T.PassEverywhere", "Demo.T", "PassEverywhere", null, TestOutcome.Pass),
            MakeTest(Guid.NewGuid().ToString(), "Demo.T.AlwaysFail", "Demo.T", "AlwaysFail", null, TestOutcome.Fail, expected: "1", actual: "2"),
            MakeTest(Guid.NewGuid().ToString(), "Demo.T.Skipped", "Demo.T", "Skipped", null, TestOutcome.Skip, skipReason: "Skip"),
            MakeTest(Guid.NewGuid().ToString(), "Demo.T.Flaky", "Demo.T", "Flaky", null, TestOutcome.Fail, expected: "ok", actual: "flaky"),
            MakeTest(Guid.NewGuid().ToString(), "Demo.T.Parse(input: \"3.14\", expected: 3,14)", "Demo.T", "Parse", "(input: \"3.14\", expected: 3,14)", TestOutcome.Fail, expected: "3,14", actual: "314"),
            MakeTest(Guid.NewGuid().ToString(), "Demo.T.Parse(input: \"10.5\", expected: 10,5)", "Demo.T", "Parse", "(input: \"10.5\", expected: 10,5)", TestOutcome.Fail, expected: "10,5", actual: "105")
        ]);

        CultureRunResult dePass1 = MakeRun("de-DE", 1,
        [
            MakeTest(Guid.NewGuid().ToString(), "Demo.T.PassEverywhere", "Demo.T", "PassEverywhere", null, TestOutcome.Pass),
            MakeTest(Guid.NewGuid().ToString(), "Demo.T.AlwaysFail", "Demo.T", "AlwaysFail", null, TestOutcome.Fail, expected: "1", actual: "2"),
            MakeTest(Guid.NewGuid().ToString(), "Demo.T.Skipped", "Demo.T", "Skipped", null, TestOutcome.Skip, skipReason: "Skip"),
            MakeTest(Guid.NewGuid().ToString(), "Demo.T.Flaky", "Demo.T", "Flaky", null, TestOutcome.Pass),
            MakeTest(Guid.NewGuid().ToString(), "Demo.T.Parse(input: \"3.14\", expected: 3,14)", "Demo.T", "Parse", "(input: \"3.14\", expected: 3,14)", TestOutcome.Fail, expected: "3,14", actual: "314"),
            MakeTest(Guid.NewGuid().ToString(), "Demo.T.Parse(input: \"10.5\", expected: 10,5)", "Demo.T", "Parse", "(input: \"10.5\", expected: 10,5)", TestOutcome.Fail, expected: "10,5", actual: "105")
        ]);

        CultureRunResult arPass1 = MakeRun("ar-SA", 1,
        [
            MakeTest(Guid.NewGuid().ToString(), "Demo.T.PassEverywhere", "Demo.T", "PassEverywhere", null, TestOutcome.Pass),
            MakeTest(Guid.NewGuid().ToString(), "Demo.T.AlwaysFail", "Demo.T", "AlwaysFail", null, TestOutcome.Fail, expected: "1", actual: "2"),
            MakeTest(Guid.NewGuid().ToString(), "Demo.T.Skipped", "Demo.T", "Skipped", null, TestOutcome.Skip, skipReason: "Skip"),
            MakeTest(Guid.NewGuid().ToString(), "Demo.T.Flaky", "Demo.T", "Flaky", null, TestOutcome.Pass),
            MakeTest(Guid.NewGuid().ToString(), "Demo.T.Parse(input: \"3.14\", expected: 3\u066B14)", "Demo.T", "Parse", "(input: \"3.14\", expected: 3\u066B14)", TestOutcome.Pass),
            MakeTest(Guid.NewGuid().ToString(), "Demo.T.Parse(input: \"10.5\", expected: 10\u066B5)", "Demo.T", "Parse", "(input: \"10.5\", expected: 10\u066B5)", TestOutcome.Pass)
        ]);

        IReadOnlyList<CultureRunResult> pass1 = [enPass1, trPass1, dePass1, arPass1];
        IReadOnlyList<string> candidates = ResultAnalyzer.FindCultureDependentCandidateMethods(pass1);
        Assert.Equal<string>(["Demo.T.Flaky", "Demo.T.Parse"], candidates);

        IReadOnlyList<CultureRunResult> pass2 =
        [
            MakeRun("en-US", 2,
            [
                MakeTest(Guid.NewGuid().ToString(), "Demo.T.Flaky", "Demo.T", "Flaky", null, TestOutcome.Pass),
                MakeTest(Guid.NewGuid().ToString(), "Demo.T.Parse(input: \"3.14\", expected: 3.14)", "Demo.T", "Parse", "(input: \"3.14\", expected: 3.14)", TestOutcome.Pass),
                MakeTest(Guid.NewGuid().ToString(), "Demo.T.Parse(input: \"10.5\", expected: 10.5)", "Demo.T", "Parse", "(input: \"10.5\", expected: 10.5)", TestOutcome.Pass)
            ]),
            MakeRun("tr-TR", 2,
            [
                MakeTest(Guid.NewGuid().ToString(), "Demo.T.Flaky", "Demo.T", "Flaky", null, TestOutcome.Pass),
                MakeTest(Guid.NewGuid().ToString(), "Demo.T.Parse(input: \"3.14\", expected: 3,14)", "Demo.T", "Parse", "(input: \"3.14\", expected: 3,14)", TestOutcome.Fail, expected: "3,14", actual: "314"),
                MakeTest(Guid.NewGuid().ToString(), "Demo.T.Parse(input: \"10.5\", expected: 10,5)", "Demo.T", "Parse", "(input: \"10.5\", expected: 10,5)", TestOutcome.Fail, expected: "10,5", actual: "105")
            ]),
            MakeRun("de-DE", 2,
            [
                MakeTest(Guid.NewGuid().ToString(), "Demo.T.Flaky", "Demo.T", "Flaky", null, TestOutcome.Pass),
                MakeTest(Guid.NewGuid().ToString(), "Demo.T.Parse(input: \"3.14\", expected: 3,14)", "Demo.T", "Parse", "(input: \"3.14\", expected: 3,14)", TestOutcome.Fail, expected: "3,14", actual: "314"),
                MakeTest(Guid.NewGuid().ToString(), "Demo.T.Parse(input: \"10.5\", expected: 10,5)", "Demo.T", "Parse", "(input: \"10.5\", expected: 10,5)", TestOutcome.Fail, expected: "10,5", actual: "105")
            ]),
            MakeRun("ar-SA", 2,
            [
                MakeTest(Guid.NewGuid().ToString(), "Demo.T.Flaky", "Demo.T", "Flaky", null, TestOutcome.Pass),
                MakeTest(Guid.NewGuid().ToString(), "Demo.T.Parse(input: \"3.14\", expected: 3\u066B14)", "Demo.T", "Parse", "(input: \"3.14\", expected: 3\u066B14)", TestOutcome.Pass),
                MakeTest(Guid.NewGuid().ToString(), "Demo.T.Parse(input: \"10.5\", expected: 10\u066B5)", "Demo.T", "Parse", "(input: \"10.5\", expected: 10\u066B5)", TestOutcome.Pass)
            ])
        ];

        CultureGuardReport report = ResultAnalyzer.Analyze(SampleMetadata, options, cultures, pass1, pass2);

        Assert.Equal(6, report.Summary.TotalTests);
        Assert.Equal(1, report.Summary.PassedEverywhere);
        Assert.Equal(1, report.Summary.AlwaysFailing);
        Assert.Equal(1, report.Summary.Skipped);
        Assert.Equal(1, report.Summary.InconsistentOnRerun);
        Assert.Equal(2, report.Summary.CultureDependent);

        List<TestComparisonResult> theoryRows = report.Tests.Where(t => t.MethodName == "Parse").ToList();
        Assert.Equal(2, theoryRows.Count);
        Assert.NotEqual(theoryRows[0].MatchKey, theoryRows[1].MatchKey);
        Assert.All(theoryRows, row =>
        {
            Assert.Equal(TestCategory.CultureDependent, row.Category);
            Assert.Equal<string>(["en-US", "ar-SA"], row.PassingCultures);
            Assert.Equal<string>(["tr-TR", "de-DE"], row.FailingCultures);
        });

        TestComparisonResult flaky = Assert.Single(report.Tests, t => t.MethodName == "Flaky");
        Assert.Equal(TestCategory.InconsistentOnRerun, flaky.Category);
        Assert.Equal("tr-TR", Assert.Single(flaky.InconsistentCultures));
        Assert.Equal(TestOutcome.Fail, flaky.ResultsByCulture["tr-TR"].Pass1Outcome);
        Assert.Equal(TestOutcome.Pass, flaky.ResultsByCulture["tr-TR"].Pass2Outcome);
    }

    [Fact]
    public void BuildMatchKey_PreservesDistinctStringLiteralsWhileNormalizingCultureFormattedNumbers()
    {
        ParsedTestResult dotString = MakeTest("g1", "Demo.T.Str(input: \"3.14\")", "Demo.T", "Str", "(input: \"3.14\")", TestOutcome.Pass);
        ParsedTestResult commaString = MakeTest("g2", "Demo.T.Str(input: \"3,14\")", "Demo.T", "Str", "(input: \"3,14\")", TestOutcome.Pass);

        Assert.NotEqual(
            ResultAnalyzer.BuildMatchKey(dotString, "tr-TR"),
            ResultAnalyzer.BuildMatchKey(commaString, "tr-TR"));

        ParsedTestResult enNum = MakeTest("g3", "Demo.T.Num(input: \"3.14\", expected: 3.14)", "Demo.T", "Num", "(input: \"3.14\", expected: 3.14)", TestOutcome.Pass);
        ParsedTestResult trCommaNum = MakeTest("g4", "Demo.T.Num(input: \"3.14\", expected: 3,14)", "Demo.T", "Num", "(input: \"3.14\", expected: 3,14)", TestOutcome.Fail);
        ParsedTestResult trDotNum = MakeTest("g5", "Demo.T.Num(input: \"3.14\", expected: 3.14)", "Demo.T", "Num", "(input: \"3.14\", expected: 3.14)", TestOutcome.Fail);
        ParsedTestResult arNum = MakeTest("g6", "Demo.T.Num(input: \"3.14\", expected: 3\u066B14)", "Demo.T", "Num", "(input: \"3.14\", expected: 3\u066B14)", TestOutcome.Pass);

        string expectedKey = ResultAnalyzer.BuildMatchKey(enNum, "en-US");
        Assert.Equal(expectedKey, ResultAnalyzer.BuildMatchKey(trCommaNum, "tr-TR"));
        Assert.Equal(expectedKey, ResultAnalyzer.BuildMatchKey(trDotNum, "tr-TR"));
        Assert.Equal(expectedKey, ResultAnalyzer.BuildMatchKey(arNum, "ar-SA"));
        Assert.Equal(expectedKey, ResultAnalyzer.BuildMatchKey(enNum, "invariant"));

        ParsedTestResult genericInt = MakeTest("g7", "Demo.T.Convert<System.Int32>(x: 1)", "Demo.T", "Convert", "(x: 1)", TestOutcome.Pass);
        ParsedTestResult genericDouble = MakeTest("g8", "Demo.T.Convert<System.Double>(x: 1)", "Demo.T", "Convert", "(x: 1)", TestOutcome.Pass);
        Assert.NotEqual(
            ResultAnalyzer.BuildMatchKey(genericInt, "en-US"),
            ResultAnalyzer.BuildMatchKey(genericDouble, "en-US"));
    }

    [Fact]
    public void ParseAndAnalyze_RealXunitV3EscapedQuotesAndDoublePrecisionTheoryArgs_MatchesAcrossCultures()
    {
        const string enXml = """
            <assemblies schema-version="3">
              <assembly name="Sample.dll" total="4" passed="4" failed="0" skipped="0" errors="0" time="0.10">
                <collection name="DecimalFormattingTests" total="4" passed="4" failed="0" skipped="0" time="0.10">
                  <test id="8b650da5-af55-4d9c-8fba-64a01c3d8c93" name="CultureGuard.SampleTests.DecimalFormattingTests.Decimal_Parse_WithoutCulture_FailsInCommaCultures(input: \&quot;3.14\&quot;, expected: 3.1400000000000001)" type="CultureGuard.SampleTests.DecimalFormattingTests" method="Decimal_Parse_WithoutCulture_FailsInCommaCultures" time="0.002" result="Pass" />
                  <test id="5730c6a6-e4d2-43d5-a241-6ce87db6c890" name="CultureGuard.SampleTests.DecimalFormattingTests.Decimal_Parse_WithoutCulture_FailsInCommaCultures(input: \&quot;10.5\&quot;, expected: 10.5)" type="CultureGuard.SampleTests.DecimalFormattingTests" method="Decimal_Parse_WithoutCulture_FailsInCommaCultures" time="0.001" result="Pass" />
                  <test id="e9e00fa1-1093-4e1d-ba78-051a96f2e312" name="Demo.T.Str(input: \&quot;3.14\&quot;)" type="Demo.T" method="Str" time="0.001" result="Pass" />
                  <test id="651f1cf3-18be-48b6-99b9-648f6287f3e1" name="Demo.T.Str(input: \&quot;3,14\&quot;)" type="Demo.T" method="Str" time="0.001" result="Pass" />
                </collection>
              </assembly>
            </assemblies>
            """;

        const string trXml = """
            <assemblies schema-version="3">
              <assembly name="Sample.dll" total="4" passed="2" failed="2" skipped="0" errors="0" time="0.10">
                <collection name="DecimalFormattingTests" total="4" passed="2" failed="2" skipped="0" time="0.10">
                  <test id="deddfdd8-5b72-41c2-93fa-08496be52f4c" name="CultureGuard.SampleTests.DecimalFormattingTests.Decimal_Parse_WithoutCulture_FailsInCommaCultures(input: \&quot;3.14\&quot;, expected: 3,1400000000000001)" type="CultureGuard.SampleTests.DecimalFormattingTests" method="Decimal_Parse_WithoutCulture_FailsInCommaCultures" time="0.002" result="Fail">
                    <failure exception-type="Xunit.Sdk.EqualException"><message>Expected: 3,14
            Actual:   314</message></failure>
                  </test>
                  <test id="fd814206-2941-49b5-b5c0-f591ca51a7fa" name="CultureGuard.SampleTests.DecimalFormattingTests.Decimal_Parse_WithoutCulture_FailsInCommaCultures(input: \&quot;10.5\&quot;, expected: 10,5)" type="CultureGuard.SampleTests.DecimalFormattingTests" method="Decimal_Parse_WithoutCulture_FailsInCommaCultures" time="0.001" result="Fail">
                    <failure exception-type="Xunit.Sdk.EqualException"><message>Expected: 10,5
            Actual:   105</message></failure>
                  </test>
                  <test id="7bf0159d-6375-4b58-b01e-e3fa7d5a4363" name="Demo.T.Str(input: \&quot;3.14\&quot;)" type="Demo.T" method="Str" time="0.001" result="Pass" />
                  <test id="0df699fd-7be5-4bb2-889d-786acf753ec2" name="Demo.T.Str(input: \&quot;3,14\&quot;)" type="Demo.T" method="Str" time="0.001" result="Pass" />
                </collection>
              </assembly>
            </assemblies>
            """;

        ParsedAssemblyReport enParsed = XunitXmlParser.ParseContent(enXml, "en-US");
        ParsedAssemblyReport trParsed = XunitXmlParser.ParseContent(trXml, "tr-TR");

        CultureRunResult enRun = MakeRun("en-US", 1, enParsed.Tests);
        CultureRunResult trRun = MakeRun("tr-TR", 1, trParsed.Tests);

        CultureGuardReport report = ResultAnalyzer.Analyze(
            SampleMetadata,
            SampleOptions,
            ["en-US", "tr-TR"],
            [enRun, trRun],
            []);

        Assert.Equal(4, report.Summary.TotalTests);
        Assert.Equal(2, report.Summary.CultureDependent);
        Assert.Equal(2, report.Summary.PassedEverywhere);

        List<TestComparisonResult> parseRows = report.Tests
            .Where(t => t.MethodName == "Decimal_Parse_WithoutCulture_FailsInCommaCultures")
            .ToList();
        Assert.Equal(2, parseRows.Count);
        Assert.All(parseRows, r =>
        {
            Assert.Equal(TestCategory.CultureDependent, r.Category);
            Assert.Equal("en-US", Assert.Single(r.PassingCultures));
            Assert.Equal("tr-TR", Assert.Single(r.FailingCultures));
        });

        List<TestComparisonResult> strRows = report.Tests
            .Where(t => t.MethodName == "Str")
            .ToList();
        Assert.Equal(2, strRows.Count);
        Assert.NotEqual(strRows[0].MatchKey, strRows[1].MatchKey);
        Assert.All(strRows, r => Assert.Equal(TestCategory.PassedEverywhere, r.Category));
    }

    [Fact]
    public void Analyze_PerfolizerStyleCultureFormattedTestNamesWithoutFailures_ClassifiedAsAmbiguousMatchAndPreservesActualRunTotal()
    {
        IReadOnlyList<string> cultures = ["en-US", "tr-TR", "de-DE", "ar-SA"];
        CliOptions options = SampleOptions with { Cultures = cultures };

        List<CultureRunResult> pass1 = [];
        foreach (string culture in cultures)
        {
            string xml = BuildPerfolizerStyleXml(culture, normalTestCount: 10, deltaTestCount: 15, failFirstDeltaInArabic: false);
            ParsedAssemblyReport parsed = XunitXmlParser.ParseContent(xml, culture);
            pass1.Add(MakeRun(culture, 1, parsed.Tests));
        }

        // Zero failures + partial NotRun only -> no Pass 2 rerun candidates.
        IReadOnlyList<string> candidates = ResultAnalyzer.FindCultureDependentCandidateMethods(pass1);
        Assert.Empty(candidates);

        CultureGuardReport report = ResultAnalyzer.Analyze(SampleMetadata, options, cultures, pass1, []);

        // Actual run total per culture is 25 (10 normal + 15 delta), NOT 10 + 45 = 55.
        Assert.Equal(25, report.Summary.TotalTests);
        Assert.Equal(55, report.Summary.ComparisonEntries);
        Assert.Equal(10, report.Summary.PassedEverywhere);
        Assert.Equal(0, report.Summary.CultureDependent);
        Assert.Equal(0, report.Summary.AlwaysFailing);
        Assert.Equal(0, report.Summary.Skipped);
        Assert.Equal(0, report.Summary.InconsistentOnRerun);
        Assert.Equal(45, report.Summary.AmbiguousMatch);

        List<TestComparisonResult> ambiguous = report.Tests
            .Where(t => t.Category == TestCategory.AmbiguousMatch)
            .ToList();
        Assert.Equal(45, ambiguous.Count);
        Assert.All(ambiguous, row =>
        {
            Assert.Empty(row.FailingCultures);
            Assert.NotEmpty(row.PassingCultures);
            Assert.NotEmpty(row.NotRunCultures);
            Assert.Empty(row.RerunCommands);
        });

        StringWriter sw = new();
        TerminalReportWriter.Write(report, sw, verbose: false);
        string terminalOutput = sw.ToString();
        Assert.Contains("Total tests                     : 25", terminalOutput);
        Assert.Contains("Failed in specific cultures     : 0", terminalOutput);
        Assert.Contains("Ambiguous match (not an error)  : 45", terminalOutput);
        Assert.Contains("Comparison entries              : 55", terminalOutput);
        Assert.Contains("Failed in Specific Cultures (0)", terminalOutput);
        Assert.Contains("Ambiguous Matches (45)", terminalOutput);

        StringWriter swTr = new();
        TerminalReportWriter.Write(report, swTr, verbose: false, CliLanguage.Tr);
        string turkishOutput = swTr.ToString();
        Assert.Contains("Toplam test                   : 25", turkishOutput);
        Assert.Contains("Yalnız bazı kültürlerde kırılan: 0", turkishOutput);
        Assert.Contains("Eşleşme belirsiz (hata değil) : 45", turkishOutput);
        Assert.Contains("Karşılaştırma kaydı           : 55", turkishOutput);
        Assert.Contains("Yalnız Bazı Kültürlerde Kırılanlar (0)", turkishOutput);
        Assert.Contains("Eşleşme Belirsiz Olanlar (45)", turkishOutput);

        string json = JsonReportWriter.Serialize(report);
        using JsonDocument doc = JsonDocument.Parse(json);
        JsonElement summary = doc.RootElement.GetProperty("summary");
        Assert.Equal(25, summary.GetProperty("totalTests").GetInt32());
        Assert.Equal(10, summary.GetProperty("passedEverywhere").GetInt32());
        Assert.Equal(0, summary.GetProperty("cultureDependent").GetInt32());
        Assert.Equal(45, summary.GetProperty("ambiguousMatch").GetInt32());
        Assert.Equal(55, summary.GetProperty("comparisonEntries").GetInt32());

        List<JsonElement> jsonAmbiguous = doc.RootElement.GetProperty("tests")
            .EnumerateArray()
            .Where(t => t.GetProperty("category").GetString() == "AmbiguousMatch")
            .ToList();
        Assert.Equal(45, jsonAmbiguous.Count);
        Assert.All(jsonAmbiguous, item =>
        {
            Assert.True(item.GetProperty("notRunCultures").GetArrayLength() > 0);
            Assert.Equal(0, item.GetProperty("failingCultures").GetArrayLength());
        });
    }

    [Fact]
    public void Analyze_PartialNotRunWithRealFailure_RemainsCultureDependentAndTriggersRerun()
    {
        IReadOnlyList<string> cultures = ["en-US", "tr-TR", "de-DE", "ar-SA"];
        CliOptions options = SampleOptions with { Cultures = cultures };

        List<CultureRunResult> pass1 = [];
        foreach (string culture in cultures)
        {
            string xml = BuildPerfolizerStyleXml(culture, normalTestCount: 0, deltaTestCount: 1, failFirstDeltaInArabic: true);
            ParsedAssemblyReport parsed = XunitXmlParser.ParseContent(xml, culture);
            pass1.Add(MakeRun(culture, 1, parsed.Tests));
        }

        IReadOnlyList<string> candidates = ResultAnalyzer.FindCultureDependentCandidateMethods(pass1);
        Assert.Equal("Perfolizer.Tests.ModalityDetectorTests.CloseModesTest", Assert.Single(candidates));

        CultureGuardReport report = ResultAnalyzer.Analyze(SampleMetadata, options, cultures, pass1, []);

        Assert.Equal(1, report.Summary.TotalTests);
        Assert.Equal(3, report.Summary.ComparisonEntries);
        Assert.Equal(1, report.Summary.CultureDependent);
        Assert.Equal(2, report.Summary.AmbiguousMatch);

        TestComparisonResult failingEntry = Assert.Single(report.Tests, t => t.Category == TestCategory.CultureDependent);
        Assert.Equal("ar-SA", Assert.Single(failingEntry.FailingCultures));
        Assert.Equal<string>(["en-US", "tr-TR", "de-DE"], failingEntry.NotRunCultures);
        Assert.True(failingEntry.RerunCommands.ContainsKey("ar-SA"));
    }

    [Fact]
    public void Analyze_DistinctQuotedStringInputsAcrossAllCultures_NeverMergedIntoOneTest()
    {
        IReadOnlyList<string> cultures = ["en-US", "tr-TR", "de-DE", "ar-SA"];
        CliOptions options = SampleOptions with { Cultures = cultures };

        List<CultureRunResult> pass1 = [];
        foreach (string culture in cultures)
        {
            bool failCommaInEn = culture == "en-US";
            pass1.Add(MakeRun(culture, 1,
            [
                MakeTest(Guid.NewGuid().ToString(), "Demo.T.Str(input: \"0.01\")", "Demo.T", "Str", "(input: \"0.01\")", TestOutcome.Pass),
                MakeTest(
                    Guid.NewGuid().ToString(),
                    "Demo.T.Str(input: \"0,01\")",
                    "Demo.T",
                    "Str",
                    "(input: \"0,01\")",
                    failCommaInEn ? TestOutcome.Fail : TestOutcome.Pass,
                    expected: failCommaInEn ? "0.01" : null,
                    actual: failCommaInEn ? "0,01" : null),
                MakeTest(Guid.NewGuid().ToString(), "Demo.T.Str(input: \"0\u066B01\")", "Demo.T", "Str", "(input: \"0\u066B01\")", TestOutcome.Pass)
            ]));
        }

        CultureGuardReport report = ResultAnalyzer.Analyze(SampleMetadata, options, cultures, pass1, []);

        Assert.Equal(3, report.Summary.TotalTests);
        Assert.Equal(3, report.Summary.ComparisonEntries);
        Assert.Equal(0, report.Summary.AmbiguousMatch);
        Assert.Equal(2, report.Summary.PassedEverywhere);
        Assert.Equal(1, report.Summary.CultureDependent);
        Assert.Equal(3, report.Tests.Select(t => t.MatchKey).Distinct(StringComparer.Ordinal).Count());

        TestComparisonResult failingRow = Assert.Single(report.Tests, t => t.Category == TestCategory.CultureDependent);
        Assert.Contains("0,01", failingRow.DisplayName);
        Assert.Equal("en-US", Assert.Single(failingRow.FailingCultures));
        Assert.Equal<string>(["tr-TR", "de-DE", "ar-SA"], failingRow.PassingCultures);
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
        sb.AppendLine($"  <assembly name=\"Perfolizer.Tests.dll\" total=\"{total}\" passed=\"{passed}\" failed=\"{failed}\" skipped=\"0\" errors=\"0\" time=\"0.10\">");
        sb.AppendLine($"    <collection name=\"ModalityDetectorTests\" total=\"{total}\" passed=\"{passed}\" failed=\"{failed}\" skipped=\"0\" time=\"0.10\">");

        for (int i = 1; i <= normalTestCount; i++)
        {
            sb.AppendLine($"      <test id=\"{Guid.NewGuid()}\" name=\"Perfolizer.Tests.BasicTests.Check_{i}\" type=\"Perfolizer.Tests.BasicTests\" method=\"Check_{i}\" time=\"0.001\" result=\"Pass\" />");
        }

        for (int i = 1; i <= deltaTestCount; i++)
        {
            string delta = FormatPerfolizerDelta(i / 100.0m, culture);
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

    private static string FormatPerfolizerDelta(decimal value, string culture)
    {
        string invariant = value.ToString("0.00", CultureInfo.InvariantCulture);
        return culture switch
        {
            "tr-TR" or "de-DE" => invariant.Replace('.', ','),
            "ar-SA" => invariant.Replace('.', '\u066B'),
            _ => invariant
        };
    }

    private static CultureRunResult MakeRun(string culture, int pass, IReadOnlyList<ParsedTestResult> tests) =>
        new(
            Culture: culture,
            PassNumber: pass,
            CommandLine: $"dotnet Sample.dll -culture {culture}",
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
            ExceptionType: outcome == TestOutcome.Fail ? "Xunit.Sdk.EqualException" : null,
            FailureMessage: outcome == TestOutcome.Fail ? $"Expected: {expected}\nActual: {actual}" : null,
            StackTrace: null,
            Expected: expected,
            Actual: actual,
            SkipReason: skipReason,
            Output: null);
}
