using CultureGuard.Cli;
using CultureGuard.Models;
using Xunit;

namespace CultureGuard.Tests;

public sealed class CliParserTests
{
    private static readonly string[] ExpectedDefaultCultures = ["en-US", "tr-TR", "de-DE", "ar-SA", "th-TH"];

    [Fact]
    public void Parse_NoArgs_ShowsHelpInEnglishByDefault()
    {
        CliOptions options = CliParser.Parse([]);
        Assert.True(options.ShowHelp);
        Assert.Equal(CliLanguage.En, options.Language);
        Assert.Equal(CliOptions.DefaultCultures, options.Cultures);
    }

    [Fact]
    public void Parse_PositionalProject_UsesDefaultCulturesAndEnglishLanguage()
    {
        CliOptions options = CliParser.Parse(["MyTests.csproj"]);

        Assert.False(options.ShowHelp);
        Assert.Equal("MyTests.csproj", options.ProjectPath);
        Assert.Equal(ExpectedDefaultCultures, options.Cultures);
        Assert.Equal("Debug", options.Configuration);
        Assert.Equal(CliLanguage.En, options.Language);
        Assert.False(options.NoBuild);
        Assert.False(options.NoRerun);
        Assert.Null(options.JsonOutputPath);
    }

    [Fact]
    public void Parse_AllOptions_ParsedCorrectly()
    {
        CliOptions options = CliParser.Parse(
        [
            "--project", "Sample.csproj",
            "--cultures", "en-US, tr-TR",
            "-c", "Release",
            "-f", "net10.0",
            "--json", "out/report.json",
            "--lang", "tr",
            "--no-build",
            "--no-rerun",
            "--verbose",
            "--timeout", "45"
        ]);

        Assert.Equal("Sample.csproj", options.ProjectPath);
        Assert.Equal<string>(["en-US", "tr-TR"], options.Cultures);
        Assert.Equal("Release", options.Configuration);
        Assert.Equal("net10.0", options.TargetFramework);
        Assert.Equal("out/report.json", options.JsonOutputPath);
        Assert.Equal(CliLanguage.Tr, options.Language);
        Assert.True(options.NoBuild);
        Assert.True(options.NoRerun);
        Assert.True(options.Verbose);
        Assert.Equal(45, options.TimeoutSeconds);
    }

    [Theory]
    [InlineData("en", CliLanguage.En)]
    [InlineData("EN", CliLanguage.En)]
    [InlineData("tr", CliLanguage.Tr)]
    [InlineData("TR", CliLanguage.Tr)]
    public void Parse_LangOption_SupportsSpaceAndEqualsFormsAndPreservesDefaultCultures(string rawLang, CliLanguage expected)
    {
        CliOptions spaceForm = CliParser.Parse(["Sample.csproj", "--lang", rawLang]);
        Assert.Equal(expected, spaceForm.Language);
        Assert.Equal(ExpectedDefaultCultures, spaceForm.Cultures);

        CliOptions equalsForm = CliParser.Parse(["Sample.csproj", $"--lang={rawLang}"]);
        Assert.Equal(expected, equalsForm.Language);
        Assert.Equal(ExpectedDefaultCultures, equalsForm.Cultures);
    }

    [Theory]
    [InlineData("de")]
    [InlineData("tr-TR")]
    [InlineData("en-US")]
    [InlineData("invalid")]
    public void Parse_InvalidLangOption_ThrowsInvalidArguments(string invalidLang)
    {
        CultureGuardException ex1 = Assert.Throws<CultureGuardException>(() =>
            CliParser.Parse(["Sample.csproj", "--lang", invalidLang]));
        Assert.Equal(CultureGuardErrorCode.InvalidArguments, ex1.Code);
        Assert.Contains("Invalid value for --lang", ex1.Message);

        CultureGuardException ex2 = Assert.Throws<CultureGuardException>(() =>
            CliParser.Parse(["Sample.csproj", $"--lang={invalidLang}"]));
        Assert.Equal(CultureGuardErrorCode.InvalidArguments, ex2.Code);
    }

    [Fact]
    public void Parse_UnknownFlag_ThrowsInvalidArgumentsInSelectedLanguage()
    {
        CultureGuardException enEx = Assert.Throws<CultureGuardException>(() =>
            CliParser.Parse(["Sample.csproj", "--unknown-flag"]));

        Assert.Equal(CultureGuardErrorCode.InvalidArguments, enEx.Code);
        Assert.Contains("Unknown option", enEx.Message);

        CultureGuardException trEx = Assert.Throws<CultureGuardException>(() =>
            CliParser.Parse(["Sample.csproj", "--unknown-flag", "--lang", "tr"]));

        Assert.Equal(CultureGuardErrorCode.InvalidArguments, trEx.Code);
        Assert.Contains("Bilinmeyen seçenek", trEx.Message);
    }

    [Fact]
    public void Parse_MultipleProjects_ThrowsInvalidArguments()
    {
        CultureGuardException ex = Assert.Throws<CultureGuardException>(() =>
            CliParser.Parse(["One.csproj", "Two.csproj"]));

        Assert.Equal(CultureGuardErrorCode.InvalidArguments, ex.Code);
        Assert.Contains("Multiple project paths", ex.Message);
    }

    [Fact]
    public void Parse_InvalidTimeout_ThrowsInvalidArguments()
    {
        CultureGuardException ex = Assert.Throws<CultureGuardException>(() =>
            CliParser.Parse(["Sample.csproj", "--timeout", "0"]));

        Assert.Equal(CultureGuardErrorCode.InvalidArguments, ex.Code);
        Assert.Contains("positive integer", ex.Message);
    }

    [Fact]
    public void GetHelpText_DefaultsToEnglishAndSupportsTurkish()
    {
        string enHelp = CliParser.GetHelpText();
        Assert.Contains("Usage:", enHelp);
        Assert.Contains("Options:", enHelp);
        Assert.Contains("--lang <en|tr>", enHelp);
        Assert.Contains("Exit codes:", enHelp);

        string trHelp = CliParser.GetHelpText(CliLanguage.Tr);
        Assert.Contains("Kullanım:", trHelp);
        Assert.Contains("Seçenekler:", trHelp);
        Assert.Contains("--lang <en|tr>", trHelp);
        Assert.Contains("Çıkış kodları:", trHelp);
    }
}
