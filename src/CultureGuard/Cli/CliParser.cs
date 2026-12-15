using CultureGuard.Models;

namespace CultureGuard.Cli;

public static class CliParser
{
    public const string ToolVersion = "0.3.0-preview.1";

    public static CliOptions Parse(string[] args)
    {
        if (args.Length == 0)
        {
            return new CliOptions(
                ProjectPath: string.Empty,
                Cultures: CliOptions.DefaultCultures,
                Configuration: "Debug",
                TargetFramework: null,
                JsonOutputPath: null,
                NoBuild: false,
                NoRerun: false,
                Verbose: false,
                TimeoutSeconds: 120,
                ShowHelp: true,
                ShowVersion: false,
                Language: CliLanguage.En);
        }

        CliLanguage errorLanguage = DetectLanguageHint(args);

        string? projectPath = null;
        List<string>? cultures = null;
        string configuration = "Debug";
        string? targetFramework = null;
        string? jsonOutputPath = null;
        bool noBuild = false;
        bool noRerun = false;
        bool verbose = false;
        int timeoutSeconds = 120;
        bool showHelp = false;
        bool showVersion = false;
        CliLanguage language = CliLanguage.En;

        for (int i = 0; i < args.Length; i++)
        {
            string arg = args[i];

            if (arg.StartsWith("--lang=", StringComparison.Ordinal))
            {
                string rawLang = arg["--lang=".Length..];
                if (string.IsNullOrWhiteSpace(rawLang))
                {
                    throw new CultureGuardException(
                        CultureGuardErrorCode.InvalidArguments,
                        CliMessages.OptionCannotBeEmpty(errorLanguage, "--lang"));
                }

                if (!TryParseLanguage(rawLang, out language))
                {
                    throw new CultureGuardException(
                        CultureGuardErrorCode.InvalidArguments,
                        CliMessages.InvalidLanguageValue(errorLanguage, rawLang));
                }

                continue;
            }

            switch (arg)
            {
                case "-h":
                case "--help":
                case "-?":
                    showHelp = true;
                    break;

                case "--version":
                    showVersion = true;
                    break;

                case "-p":
                case "--project":
                    projectPath = ReadRequiredValue(args, ref i, arg, errorLanguage);
                    break;

                case "--cultures":
                {
                    string raw = ReadRequiredValue(args, ref i, arg, errorLanguage);
                    cultures ??= [];
                    foreach (string part in raw.Split(',', StringSplitOptions.TrimEntries))
                    {
                        if (string.IsNullOrWhiteSpace(part))
                        {
                            throw new CultureGuardException(
                                CultureGuardErrorCode.InvalidArguments,
                                CliMessages.CulturesCannotContainEmptyItem(errorLanguage, raw));
                        }

                        cultures.Add(part);
                    }
                    break;
                }

                case "-c":
                case "--configuration":
                    configuration = ReadRequiredValue(args, ref i, arg, errorLanguage);
                    break;

                case "-f":
                case "--framework":
                    targetFramework = ReadRequiredValue(args, ref i, arg, errorLanguage);
                    break;

                case "--json":
                    jsonOutputPath = ReadRequiredValue(args, ref i, arg, errorLanguage);
                    break;

                case "--lang":
                {
                    string rawLang = ReadRequiredValue(args, ref i, arg, errorLanguage);
                    if (!TryParseLanguage(rawLang, out language))
                    {
                        throw new CultureGuardException(
                            CultureGuardErrorCode.InvalidArguments,
                            CliMessages.InvalidLanguageValue(errorLanguage, rawLang));
                    }
                    break;
                }

                case "--no-build":
                    noBuild = true;
                    break;

                case "--no-rerun":
                    noRerun = true;
                    break;

                case "-v":
                case "--verbose":
                    verbose = true;
                    break;

                case "--timeout":
                {
                    string rawTimeout = ReadRequiredValue(args, ref i, arg, errorLanguage);
                    if (!int.TryParse(rawTimeout, out timeoutSeconds) || timeoutSeconds <= 0)
                    {
                        throw new CultureGuardException(
                            CultureGuardErrorCode.InvalidArguments,
                            CliMessages.TimeoutMustBePositiveInteger(errorLanguage, rawTimeout));
                    }
                    break;
                }

                default:
                    if (arg.StartsWith('-'))
                    {
                        throw new CultureGuardException(
                            CultureGuardErrorCode.InvalidArguments,
                            CliMessages.UnknownOption(errorLanguage, arg));
                    }

                    if (projectPath is not null)
                    {
                        throw new CultureGuardException(
                            CultureGuardErrorCode.InvalidArguments,
                            CliMessages.MultipleProjectPaths(errorLanguage, projectPath, arg));
                    }

                    projectPath = arg;
                    break;
            }
        }

        if (showHelp || showVersion)
        {
            return new CliOptions(
                ProjectPath: projectPath ?? string.Empty,
                Cultures: cultures ?? CliOptions.DefaultCultures,
                Configuration: configuration,
                TargetFramework: targetFramework,
                JsonOutputPath: jsonOutputPath,
                NoBuild: noBuild,
                NoRerun: noRerun,
                Verbose: verbose,
                TimeoutSeconds: timeoutSeconds,
                ShowHelp: showHelp,
                ShowVersion: showVersion,
                Language: language);
        }

        if (string.IsNullOrWhiteSpace(projectPath))
        {
            throw new CultureGuardException(
                CultureGuardErrorCode.InvalidArguments,
                CliMessages.ProjectPathRequired(language));
        }

        IReadOnlyList<string> effectiveCultures = cultures is { Count: > 0 }
            ? cultures
            : CliOptions.DefaultCultures;

        return new CliOptions(
            ProjectPath: projectPath,
            Cultures: effectiveCultures,
            Configuration: configuration,
            TargetFramework: targetFramework,
            JsonOutputPath: jsonOutputPath,
            NoBuild: noBuild,
            NoRerun: noRerun,
            Verbose: verbose,
            TimeoutSeconds: timeoutSeconds,
            ShowHelp: false,
            ShowVersion: false,
            Language: language);
    }

    internal static bool TryParseLanguage(string? value, out CliLanguage language)
    {
        string trimmed = (value ?? string.Empty).Trim();
        if (string.Equals(trimmed, "en", StringComparison.OrdinalIgnoreCase))
        {
            language = CliLanguage.En;
            return true;
        }

        if (string.Equals(trimmed, "tr", StringComparison.OrdinalIgnoreCase))
        {
            language = CliLanguage.Tr;
            return true;
        }

        language = CliLanguage.En;
        return false;
    }

    private static CliLanguage DetectLanguageHint(string[] args)
    {
        CliLanguage detected = CliLanguage.En;
        for (int i = 0; i < args.Length; i++)
        {
            string arg = args[i];
            if (string.Equals(arg, "--lang", StringComparison.Ordinal))
            {
                if (i + 1 < args.Length && TryParseLanguage(args[i + 1], out CliLanguage parsed))
                {
                    detected = parsed;
                }
                i++;
            }
            else if (arg.StartsWith("--lang=", StringComparison.Ordinal))
            {
                if (TryParseLanguage(arg["--lang=".Length..], out CliLanguage parsed))
                {
                    detected = parsed;
                }
            }
        }

        return detected;
    }

    private static string ReadRequiredValue(string[] args, ref int index, string optionName, CliLanguage errorLanguage)
    {
        if (index + 1 >= args.Length)
        {
            throw new CultureGuardException(
                CultureGuardErrorCode.InvalidArguments,
                CliMessages.OptionRequiresValue(errorLanguage, optionName));
        }

        index++;
        string value = args[index];
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new CultureGuardException(
                CultureGuardErrorCode.InvalidArguments,
                CliMessages.OptionCannotBeEmpty(errorLanguage, optionName));
        }

        return value;
    }

    public static string GetHelpText(CliLanguage language = CliLanguage.En) =>
        CliMessages.HelpText(language);
}
