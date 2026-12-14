using CultureGuard.Cli;
using CultureGuard.Models;
using Xunit;

namespace CultureGuard.Tests;

public sealed class CliParserTests
{
    [Fact]
    public void Parse_NoArgs_ShowsHelp()
    {
        CliOptions options = CliParser.Parse([]);
        Assert.True(options.ShowHelp);
        Assert.Equal(CliOptions.DefaultCultures, options.Cultures);
    }

    [Fact]
    public void Parse_PositionalProject_UsesDefaultCulturesAndOptions()
    {
        CliOptions options = CliParser.Parse(["MyTests.csproj"]);

        Assert.False(options.ShowHelp);
        Assert.Equal("MyTests.csproj", options.ProjectPath);
        Assert.Equal(new[] { "en-US", "tr-TR", "de-DE", "ar-SA" }, options.Cultures);
        Assert.Equal("Debug", options.Configuration);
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
            "--no-build",
            "--no-rerun",
            "--verbose",
            "--timeout", "45"
        ]);

        Assert.Equal("Sample.csproj", options.ProjectPath);
        Assert.Equal(new[] { "en-US", "tr-TR" }, options.Cultures);
        Assert.Equal("Release", options.Configuration);
        Assert.Equal("net10.0", options.TargetFramework);
        Assert.Equal("out/report.json", options.JsonOutputPath);
        Assert.True(options.NoBuild);
        Assert.True(options.NoRerun);
        Assert.True(options.Verbose);
        Assert.Equal(45, options.TimeoutSeconds);
    }

    [Fact]
    public void Parse_UnknownFlag_ThrowsInvalidArguments()
    {
        CultureGuardException ex = Assert.Throws<CultureGuardException>(() =>
            CliParser.Parse(["Sample.csproj", "--unknown-flag"]));

        Assert.Equal(CultureGuardErrorCode.InvalidArguments, ex.Code);
    }

    [Fact]
    public void Parse_MultipleProjects_ThrowsInvalidArguments()
    {
        CultureGuardException ex = Assert.Throws<CultureGuardException>(() =>
            CliParser.Parse(["One.csproj", "Two.csproj"]));

        Assert.Equal(CultureGuardErrorCode.InvalidArguments, ex.Code);
    }

    [Fact]
    public void Parse_InvalidTimeout_ThrowsInvalidArguments()
    {
        CultureGuardException ex = Assert.Throws<CultureGuardException>(() =>
            CliParser.Parse(["Sample.csproj", "--timeout", "0"]));

        Assert.Equal(CultureGuardErrorCode.InvalidArguments, ex.Code);
    }
}
