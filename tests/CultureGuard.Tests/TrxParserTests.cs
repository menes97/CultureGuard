using CultureGuard.Cli;
using CultureGuard.Core;
using CultureGuard.Models;
using Xunit;

namespace CultureGuard.Tests;

public sealed class TrxParserTests
{
    [Fact]
    public void ParseContent_XunitV2Trx_ExtractsTestsParametersExpectedActualSkipAndOutput()
    {
        const string trx = """
            <?xml version="1.0" encoding="utf-8"?>
            <TestRun id="run-1" name="xunit-v2" xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010">
              <Times start="2026-12-15T00:00:00.0000000+00:00" finish="2026-12-15T00:00:01.2500000+00:00" />
              <Results>
                <UnitTestResult executionId="e1" testId="t1" testName="Sample.XunitV2.StringTests.ToUpper_FailsInTurkish" duration="00:00:00.0150000" outcome="Failed">
                  <Output>
                    <StdOut>CurrentCulture=tr-TR</StdOut>
                    <ErrorInfo>
                      <Message>Assert.Equal() Failure: Strings differ
            Expected: "FILE"
            Actual:   "FİLE"</Message>
                      <StackTrace>at Sample.XunitV2.StringTests.ToUpper_FailsInTurkish()</StackTrace>
                    </ErrorInfo>
                  </Output>
                </UnitTestResult>
                <UnitTestResult executionId="e2" testId="t2" testName="Sample.XunitV2.DecimalTests.Parse(input: &quot;3.14&quot;, expected: 3,14)" duration="00:00:00.0050000" outcome="Passed" />
                <UnitTestResult executionId="e3" testId="t3" testName="Sample.XunitV2.ControlTests.Skipped_Control" duration="00:00:00.0000000" outcome="NotExecuted">
                  <Output>
                    <ErrorInfo>
                      <Message>Manual skip</Message>
                    </ErrorInfo>
                  </Output>
                </UnitTestResult>
              </Results>
              <TestDefinitions>
                <UnitTest name="Sample.XunitV2.StringTests.ToUpper_FailsInTurkish" storage="sample.xunitv2.dll" id="t1">
                  <TestMethod codeBase="C:\demo\Sample.XunitV2.dll" className="Sample.XunitV2.StringTests" name="ToUpper_FailsInTurkish" />
                </UnitTest>
                <UnitTest name="Sample.XunitV2.DecimalTests.Parse(input: &quot;3.14&quot;, expected: 3,14)" storage="sample.xunitv2.dll" id="t2">
                  <TestMethod codeBase="C:\demo\Sample.XunitV2.dll" className="Sample.XunitV2.DecimalTests" name="Parse" />
                </UnitTest>
                <UnitTest name="Sample.XunitV2.ControlTests.Skipped_Control" storage="sample.xunitv2.dll" id="t3">
                  <TestMethod codeBase="C:\demo\Sample.XunitV2.dll" className="Sample.XunitV2.ControlTests" name="Skipped_Control" />
                </UnitTest>
              </TestDefinitions>
              <ResultSummary outcome="Failed">
                <Counters total="3" executed="2" passed="1" failed="1" notExecuted="1" />
              </ResultSummary>
            </TestRun>
            """;

        ParsedAssemblyReport report = TrxParser.ParseContent(trx, "tr-TR");

        Assert.Equal(3, report.Total);
        Assert.Equal(1, report.Passed);
        Assert.Equal(1, report.Failed);
        Assert.Equal(1, report.Skipped);
        Assert.Equal(0, report.Errors);
        Assert.Equal(1.25, report.TimeSeconds, precision: 3);

        ParsedTestResult fail = report.Tests[0];
        Assert.Equal(TestOutcome.Fail, fail.Outcome);
        Assert.Equal("Sample.XunitV2.StringTests", fail.TypeName);
        Assert.Equal("ToUpper_FailsInTurkish", fail.MethodName);
        Assert.Equal("\"FILE\"", fail.Expected);
        Assert.Equal("\"F\u0130LE\"", fail.Actual);
        Assert.Equal("CurrentCulture=tr-TR", fail.Output);

        ParsedTestResult theory = report.Tests[1];
        Assert.Equal(TestOutcome.Pass, theory.Outcome);
        Assert.Equal("Sample.XunitV2.DecimalTests", theory.TypeName);
        Assert.Equal("Parse", theory.MethodName);
        Assert.Equal("(input: \"3.14\", expected: 3,14)", theory.Parameters);

        ParsedTestResult skip = report.Tests[2];
        Assert.Equal(TestOutcome.Skip, skip.Outcome);
        Assert.Equal("Manual skip", skip.SkipReason);
        Assert.Null(skip.FailureMessage);
    }

    [Fact]
    public void ParseContent_NUnitTrx_ExtractsTestsParametersButWasExpectedActualAndSkip()
    {
        const string trx = """
            <?xml version="1.0" encoding="utf-8"?>
            <TestRun id="run-nunit" name="nunit" xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010">
              <Results>
                <UnitTestResult executionId="e1" testId="t1" testName="ToUpper_FailsInTurkish" duration="00:00:00.0100000" outcome="Failed">
                  <Output>
                    <ErrorInfo>
                      <Message>  Assert.That(actual, Is.EqualTo("FILE"))
              Expected: "FILE"
              But was:  "FİLE"</Message>
                    </ErrorInfo>
                  </Output>
                </UnitTestResult>
                <UnitTestResult executionId="e2" testId="t2" testName="Decimal_Parse(&quot;3.14&quot;,3.14d)" duration="00:00:00.0040000" outcome="Passed" />
                <UnitTestResult executionId="e3" testId="t3" testName="Skipped_Control" duration="00:00:00.0000000" outcome="NotExecuted">
                  <Output>
                    <StdOut>Ignored in NUnit</StdOut>
                  </Output>
                </UnitTestResult>
              </Results>
              <TestDefinitions>
                <UnitTest name="ToUpper_FailsInTurkish" storage="sample.nunit.dll" id="t1">
                  <TestMethod className="Sample.NUnit.Tests" name="ToUpper_FailsInTurkish" />
                </UnitTest>
                <UnitTest name="Decimal_Parse(&quot;3.14&quot;,3.14d)" storage="sample.nunit.dll" id="t2">
                  <TestMethod className="Sample.NUnit.Tests" name="Decimal_Parse(&quot;3.14&quot;,3.14d)" />
                </UnitTest>
                <UnitTest name="Skipped_Control" storage="sample.nunit.dll" id="t3">
                  <TestMethod className="Sample.NUnit.Tests" name="Skipped_Control" />
                </UnitTest>
              </TestDefinitions>
              <ResultSummary outcome="Failed">
                <Counters total="3" executed="2" passed="1" failed="1" notExecuted="1" />
              </ResultSummary>
            </TestRun>
            """;

        ParsedAssemblyReport report = TrxParser.ParseContent(trx, "tr-TR");

        Assert.Equal(3, report.Total);
        Assert.Equal(1, report.Failed);
        Assert.Equal(1, report.Passed);
        Assert.Equal(1, report.Skipped);

        ParsedTestResult fail = report.Tests[0];
        Assert.Equal("Sample.NUnit.Tests.ToUpper_FailsInTurkish", fail.DisplayName);
        Assert.Equal("Sample.NUnit.Tests", fail.TypeName);
        Assert.Equal("ToUpper_FailsInTurkish", fail.MethodName);
        Assert.Equal("\"FILE\"", fail.Expected);
        Assert.Equal("\"F\u0130LE\"", fail.Actual);

        ParsedTestResult paramTest = report.Tests[1];
        Assert.Equal("Sample.NUnit.Tests", paramTest.TypeName);
        Assert.Equal("Decimal_Parse", paramTest.MethodName);
        Assert.Equal("Sample.NUnit.Tests.Decimal_Parse(\"3.14\",3.14d)", paramTest.DisplayName);
        Assert.Equal("(\"3.14\",3.14d)", paramTest.Parameters);

        ParsedTestResult skip = report.Tests[2];
        Assert.Equal(TestOutcome.Skip, skip.Outcome);
        Assert.Equal("Ignored in NUnit", skip.SkipReason);
    }

    [Fact]
    public void ParseContent_MsTestTrxWithInnerResults_ExpandsDataRowsAndExtractsInlineExpectedActual()
    {
        const string trx = """
            <?xml version="1.0" encoding="utf-8"?>
            <TestRun id="run-mstest" name="mstest" xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010">
              <Results>
                <UnitTestResult executionId="e1" testId="t1" testName="ToUpper_FailsInTurkish" duration="00:00:00.0080000" outcome="Failed">
                  <Output>
                    <ErrorInfo>
                      <Message>Assert.AreEqual failed. Expected:&lt;FILE&gt;. Actual:&lt;FİLE&gt;.</Message>
                    </ErrorInfo>
                  </Output>
                </UnitTestResult>
                <UnitTestResult executionId="parent" testId="t2" testName="Decimal_Parse" duration="00:00:00.0120000" outcome="Failed">
                  <InnerResults>
                    <UnitTestResult executionId="c1" testId="t2" testName="Decimal_Parse (&quot;3.14&quot;,3,14)" duration="00:00:00.0060000" outcome="Failed">
                      <Output>
                        <ErrorInfo>
                          <Message>Assert.AreEqual failed. Expected:&lt;3,14&gt;. Actual:&lt;314&gt;.</Message>
                        </ErrorInfo>
                      </Output>
                    </UnitTestResult>
                    <UnitTestResult executionId="c2" testId="t2" testName="Decimal_Parse (&quot;10.5&quot;,10,5)" duration="00:00:00.0060000" outcome="Failed">
                      <Output>
                        <ErrorInfo>
                          <Message>Assert.AreEqual failed. Expected:&lt;10,5&gt;. Actual:&lt;105&gt;.</Message>
                        </ErrorInfo>
                      </Output>
                    </UnitTestResult>
                  </InnerResults>
                </UnitTestResult>
              </Results>
              <TestDefinitions>
                <UnitTest name="ToUpper_FailsInTurkish" storage="sample.mstest.dll" id="t1">
                  <TestMethod className="Sample.MSTest.Tests, Sample.MSTest, Version=1.0.0.0, Culture=neutral" name="ToUpper_FailsInTurkish" />
                </UnitTest>
                <UnitTest name="Decimal_Parse" storage="sample.mstest.dll" id="t2">
                  <TestMethod className="Sample.MSTest.Tests, Sample.MSTest, Version=1.0.0.0, Culture=neutral" name="Decimal_Parse" />
                </UnitTest>
              </TestDefinitions>
              <ResultSummary outcome="Failed">
                <Counters total="2" executed="2" passed="0" failed="2" />
              </ResultSummary>
            </TestRun>
            """;

        ParsedAssemblyReport report = TrxParser.ParseContent(trx, "tr-TR");

        // Parent wrapper is expanded into its 2 child rows -> 3 total leaf tests (1 + 2).
        Assert.Equal(3, report.Total);
        Assert.Equal(3, report.Failed);
        Assert.Equal(3, report.Tests.Count);

        ParsedTestResult casingFail = report.Tests[0];
        Assert.Equal("Sample.MSTest.Tests", casingFail.TypeName);
        Assert.Equal("ToUpper_FailsInTurkish", casingFail.MethodName);
        Assert.Equal("FILE", casingFail.Expected);
        Assert.Equal("F\u0130LE", casingFail.Actual);

        ParsedTestResult row1 = report.Tests[1];
        Assert.Equal("Sample.MSTest.Tests", row1.TypeName);
        Assert.Equal("Decimal_Parse", row1.MethodName);
        Assert.Equal("(\"3.14\",3,14)", row1.Parameters);
        Assert.Equal("3,14", row1.Expected);
        Assert.Equal("314", row1.Actual);

        ParsedTestResult row2 = report.Tests[2];
        Assert.Equal("(\"10.5\",10,5)", row2.Parameters);
    }

    [Fact]
    public void ParseAndAnalyze_VsTestTrxAcrossCultures_MatchesCommaAndDotParamsAndBuildsVsTestRerunCommand()
    {
        const string enTrx = """
            <TestRun xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010">
              <Results>
                <UnitTestResult testId="en-1" testName="Decimal_Parse (&quot;3.14&quot;,3.14)" duration="00:00:00.005" outcome="Passed" />
                <UnitTestResult testId="en-2" testName="NUnit_Parse(&quot;3.14&quot;,3.14d)" duration="00:00:00.005" outcome="Passed" />
                <UnitTestResult testId="en-3" testName="Quoted (&quot;0.01&quot;)" duration="00:00:00.001" outcome="Passed" />
                <UnitTestResult testId="en-4" testName="Quoted (&quot;0,01&quot;)" duration="00:00:00.001" outcome="Passed" />
                <UnitTestResult testId="en-5" testName="AlwaysFail" duration="00:00:00.001" outcome="Failed">
                  <Output><ErrorInfo><Message>Assert.AreEqual failed. Expected:&lt;1&gt;. Actual:&lt;2&gt;.</Message></ErrorInfo></Output>
                </UnitTestResult>
              </Results>
              <TestDefinitions>
                <UnitTest id="en-1" name="Decimal_Parse"><TestMethod className="Demo.Suite" name="Decimal_Parse" /></UnitTest>
                <UnitTest id="en-2" name="NUnit_Parse"><TestMethod className="Demo.Suite" name="NUnit_Parse(&quot;3.14&quot;,3.14d)" /></UnitTest>
                <UnitTest id="en-3" name="Quoted"><TestMethod className="Demo.Suite" name="Quoted" /></UnitTest>
                <UnitTest id="en-4" name="Quoted"><TestMethod className="Demo.Suite" name="Quoted" /></UnitTest>
                <UnitTest id="en-5" name="AlwaysFail"><TestMethod className="Demo.Suite" name="AlwaysFail" /></UnitTest>
              </TestDefinitions>
              <ResultSummary outcome="Failed" />
            </TestRun>
            """;

        const string trTrx = """
            <TestRun xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010">
              <Results>
                <UnitTestResult testId="tr-1" testName="Decimal_Parse (&quot;3.14&quot;,3,14)" duration="00:00:00.005" outcome="Failed">
                  <Output><ErrorInfo><Message>Assert.AreEqual failed. Expected:&lt;3,14&gt;. Actual:&lt;314&gt;.</Message></ErrorInfo></Output>
                </UnitTestResult>
                <UnitTestResult testId="tr-2" testName="NUnit_Parse(&quot;3.14&quot;,3,14d)" duration="00:00:00.005" outcome="Passed" />
                <UnitTestResult testId="tr-3" testName="Quoted (&quot;0.01&quot;)" duration="00:00:00.001" outcome="Passed" />
                <UnitTestResult testId="tr-4" testName="Quoted (&quot;0,01&quot;)" duration="00:00:00.001" outcome="Passed" />
                <UnitTestResult testId="tr-5" testName="AlwaysFail" duration="00:00:00.001" outcome="Failed">
                  <Output><ErrorInfo><Message>Assert.AreEqual failed. Expected:&lt;1&gt;. Actual:&lt;2&gt;.</Message></ErrorInfo></Output>
                </UnitTestResult>
              </Results>
              <TestDefinitions>
                <UnitTest id="tr-1" name="Decimal_Parse"><TestMethod className="Demo.Suite" name="Decimal_Parse" /></UnitTest>
                <UnitTest id="tr-2" name="NUnit_Parse"><TestMethod className="Demo.Suite" name="NUnit_Parse(&quot;3.14&quot;,3,14d)" /></UnitTest>
                <UnitTest id="tr-3" name="Quoted"><TestMethod className="Demo.Suite" name="Quoted" /></UnitTest>
                <UnitTest id="tr-4" name="Quoted"><TestMethod className="Demo.Suite" name="Quoted" /></UnitTest>
                <UnitTest id="tr-5" name="AlwaysFail"><TestMethod className="Demo.Suite" name="AlwaysFail" /></UnitTest>
              </TestDefinitions>
              <ResultSummary outcome="Failed" />
            </TestRun>
            """;

        ParsedAssemblyReport enParsed = TrxParser.ParseContent(enTrx, "en-US");
        ParsedAssemblyReport trParsed = TrxParser.ParseContent(trTrx, "tr-TR");

        ProjectMetadata metadata = new(
            ProjectPath: "C:\\demo\\Suite.csproj",
            AssemblyName: "Suite",
            TargetFramework: "net8.0",
            TargetPath: "C:\\demo\\bin\\Debug\\net8.0\\Suite.dll",
            OutputType: "Library",
            UsesMicrosoftTestingPlatformRunner: false,
            RunnerKind: TestRunnerKind.VsTest,
            FrameworkKind: TestFrameworkKind.MSTest);

        CliOptions options = CliParser.Parse([metadata.ProjectPath, "--cultures", "en-US,tr-TR"]);

        CultureRunResult enRun = new("en-US", 1, "dotnet vstest Suite.dll", 1, 0.1, enParsed.Total, enParsed.Passed, enParsed.Failed, enParsed.Skipped, enParsed.Errors, enParsed.Tests);
        CultureRunResult trRun = new("tr-TR", 1, "dotnet vstest Suite.dll", 1, 0.1, trParsed.Total, trParsed.Passed, trParsed.Failed, trParsed.Skipped, trParsed.Errors, trParsed.Tests);

        CultureGuardReport report = ResultAnalyzer.Analyze(metadata, options, ["en-US", "tr-TR"], [enRun, trRun], []);

        Assert.Equal(TestRunnerKind.VsTest, report.RunnerKind);
        Assert.Equal(TestFrameworkKind.MSTest, report.FrameworkKind);
        Assert.Equal(5, report.Summary.TotalTests);
        Assert.Equal(5, report.Summary.ComparisonEntries);
        Assert.Equal(3, report.Summary.PassedEverywhere);
        Assert.Equal(1, report.Summary.CultureDependent);
        Assert.Equal(1, report.Summary.AlwaysFailing);
        Assert.Equal(0, report.Summary.AmbiguousMatch);

        TestComparisonResult cultureDep = Assert.Single(report.Tests, t => t.Category == TestCategory.CultureDependent);
        Assert.Equal("Decimal_Parse", cultureDep.MethodName);
        Assert.Equal("en-US", Assert.Single(cultureDep.PassingCultures));
        Assert.Equal("tr-TR", Assert.Single(cultureDep.FailingCultures));
        Assert.True(cultureDep.RerunCommands.ContainsKey("tr-TR"));
        string command = cultureDep.RerunCommands["tr-TR"];
        Assert.StartsWith("cultureguard ", command);
        Assert.Contains("Suite.csproj", command);
        Assert.Contains("--no-build -f net8.0", command);
        Assert.EndsWith("--cultures tr-TR", command);

        List<TestComparisonResult> quotedRows = report.Tests.Where(t => t.MethodName == "Quoted").ToList();
        Assert.Equal(2, quotedRows.Count);
        Assert.NotEqual(quotedRows[0].MatchKey, quotedRows[1].MatchKey);
    }

    [Fact]
    public void ParseContent_AbortedRunWithRunInfoError_CapturesAssemblyErrors()
    {
        const string trx = """
            <TestRun xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010">
              <Results />
              <ResultSummary outcome="Aborted">
                <Counters total="0" executed="0" passed="0" failed="0" />
                <RunInfos>
                  <RunInfo outcome="Error">
                    <Text>The active test run was aborted. Reason: Test host process crashed</Text>
                  </RunInfo>
                </RunInfos>
              </ResultSummary>
            </TestRun>
            """;

        ParsedAssemblyReport report = TrxParser.ParseContent(trx, "en-US");
        Assert.Equal(1, report.Errors);
        Assert.Single(report.AssemblyErrors);
        Assert.Contains("Test host process crashed", report.AssemblyErrors[0]);
    }

    [Fact]
    public void ParseFile_MissingOrMalformedTrx_ThrowsMissingReport()
    {
        string missing = Path.Combine(Path.GetTempPath(), $"missing-{Guid.NewGuid():N}.trx");
        CultureGuardException missingEx = Assert.Throws<CultureGuardException>(() => TrxParser.ParseFile(missing, "en-US"));
        Assert.Equal(CultureGuardErrorCode.MissingReport, missingEx.Code);

        CultureGuardException malformedEx = Assert.Throws<CultureGuardException>(() => TrxParser.ParseContent("<TestRun><broken", "en-US"));
        Assert.Equal(CultureGuardErrorCode.MissingReport, malformedEx.Code);

        CultureGuardException wrongRootEx = Assert.Throws<CultureGuardException>(() => TrxParser.ParseContent("<assemblies />", "en-US"));
        Assert.Equal(CultureGuardErrorCode.MissingReport, wrongRootEx.Code);
    }
}
