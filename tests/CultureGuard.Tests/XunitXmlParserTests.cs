using CultureGuard.Core;
using CultureGuard.Models;
using Xunit;

namespace CultureGuard.Tests;

public sealed class XunitXmlParserTests
{
    [Fact]
    public void ParseContent_ValidXunitV3Xml_ExtractsIdsParametersFailuresAndSkips()
    {
        const string xml = """
            <assemblies timestamp="12/15/2026 00:00:00">
              <assembly name="Sample.dll" total="3" passed="1" failed="1" skipped="1" errors="0" time="0.123">
                <collection name="Default" total="3" passed="1" failed="1" skipped="1" time="0.123">
                  <test id="uid-1" name="Sample.StringTests.ToUpper_Test" type="Sample.StringTests" method="ToUpper_Test" time="0.010" result="Fail">
                    <failure exception-type="Xunit.Sdk.EqualException">
                      <message>Assert.Equal() Failure: Strings differ
            Expected: "FILE"
            Actual:   "FİLE"</message>
                      <stack-trace>at Sample.StringTests.ToUpper_Test()</stack-trace>
                    </failure>
                    <output>CurrentCulture=tr-TR</output>
                  </test>
                  <test id="uid-2" name="Sample.MathTests.Parse(input: &quot;3.14&quot;, expected: 3.14)" type="Sample.MathTests" method="Parse" time="0.005" result="Pass" />
                  <test id="uid-3" name="Sample.ControlTests.Skipped" type="Sample.ControlTests" method="Skipped" time="0" result="Skip">
                    <reason><![CDATA[Manual skip]]></reason>
                  </test>
                </collection>
              </assembly>
            </assemblies>
            """;

        ParsedAssemblyReport report = XunitXmlParser.ParseContent(xml, "tr-TR");

        Assert.Equal(3, report.Total);
        Assert.Equal(1, report.Passed);
        Assert.Equal(1, report.Failed);
        Assert.Equal(1, report.Skipped);
        Assert.Equal(0, report.Errors);
        Assert.Equal(3, report.Tests.Count);

        ParsedTestResult failTest = report.Tests[0];
        Assert.Equal("uid-1", failTest.UniqueId);
        Assert.Equal(TestOutcome.Fail, failTest.Outcome);
        Assert.Equal("\"FILE\"", failTest.Expected);
        Assert.Equal("\"F\u0130LE\"", failTest.Actual);
        Assert.Equal("CurrentCulture=tr-TR", failTest.Output);
        Assert.Null(failTest.Parameters);

        ParsedTestResult theoryTest = report.Tests[1];
        Assert.Equal("uid-2", theoryTest.UniqueId);
        Assert.Equal(TestOutcome.Pass, theoryTest.Outcome);
        Assert.Equal("(input: \"3.14\", expected: 3.14)", theoryTest.Parameters);

        ParsedTestResult skipTest = report.Tests[2];
        Assert.Equal(TestOutcome.Skip, skipTest.Outcome);
        Assert.Equal("Manual skip", skipTest.SkipReason);
    }

    [Fact]
    public void ParseContent_AssemblyErrors_Captured()
    {
        const string xml = """
            <assemblies>
              <assembly name="Broken.dll" total="0" passed="0" failed="0" skipped="0" errors="1" time="0.01">
                <errors>
                  <error type="assembly-cleanup" name="AssemblyCleanup">
                    <failure exception-type="System.InvalidOperationException">
                      <message>Fixture exploded</message>
                    </failure>
                  </error>
                </errors>
              </assembly>
            </assemblies>
            """;

        ParsedAssemblyReport report = XunitXmlParser.ParseContent(xml, "en-US");
        Assert.Equal(1, report.Errors);
        Assert.Single(report.AssemblyErrors);
        Assert.Contains("Fixture exploded", report.AssemblyErrors[0]);
    }

    [Fact]
    public void ParseFile_MissingFile_ThrowsMissingReport()
    {
        string missingPath = Path.Combine(Path.GetTempPath(), $"missing-{Guid.NewGuid():N}.xml");
        CultureGuardException ex = Assert.Throws<CultureGuardException>(() =>
            XunitXmlParser.ParseFile(missingPath, "en-US"));

        Assert.Equal(CultureGuardErrorCode.MissingReport, ex.Code);
    }

    [Fact]
    public void ParseContent_MalformedXml_ThrowsMissingReport()
    {
        CultureGuardException ex = Assert.Throws<CultureGuardException>(() =>
            XunitXmlParser.ParseContent("<assemblies><broken", "en-US"));

        Assert.Equal(CultureGuardErrorCode.MissingReport, ex.Code);
    }

    [Fact]
    public void ParseContent_GenericMethodAndParenthesizedStringArgs_AndCultureFormattedDuration()
    {
        const string xml = """
            <assemblies>
              <assembly name="Sample.dll" total="2" passed="2" failed="0" skipped="0" errors="0" time="0,025">
                <collection name="Default" total="2" passed="2" failed="0" skipped="0" time="0,025">
                  <test id="2be16da0-ddd7-4ef8-bb62-a096d5ce357d" name="Sample.MathTests.Parse&lt;System.Int32&gt;(input: &quot;(a)&quot;, expected: 3,14)" type="Sample.MathTests" method="Parse" time="0,015" result="Pass" />
                  <test id="050ba101-41b2-4969-a719-c9ab9920c098" name="Custom (v2)(input: &quot;hello&quot;)" type="Sample.MathTests" method="Custom" time="0.010" result="Pass" />
                </collection>
              </assembly>
            </assemblies>
            """;

        ParsedAssemblyReport report = XunitXmlParser.ParseContent(xml, "tr-TR");

        Assert.Equal(0.025, report.TimeSeconds, precision: 6);
        Assert.Equal(2, report.Tests.Count);
        Assert.Equal("(input: \"(a)\", expected: 3,14)", report.Tests[0].Parameters);
        Assert.Equal(0.015, report.Tests[0].DurationSeconds, precision: 6);
        Assert.Equal("(input: \"hello\")", report.Tests[1].Parameters);
        Assert.Equal(0.010, report.Tests[1].DurationSeconds, precision: 6);
    }
}
