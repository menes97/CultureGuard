namespace CultureGuard.Cli;

public sealed record CliOptions(
    string ProjectPath,
    IReadOnlyList<string> Cultures,
    string Configuration,
    string? TargetFramework,
    string? JsonOutputPath,
    bool NoBuild,
    bool NoRerun,
    bool Verbose,
    int TimeoutSeconds,
    bool ShowHelp,
    bool ShowVersion,
    CliLanguage Language = CliLanguage.En)
{
    public static readonly IReadOnlyList<string> DefaultCultures =
    [
        "en-US",
        "tr-TR",
        "de-DE",
        "ar-SA",
        "th-TH"
    ];
}
