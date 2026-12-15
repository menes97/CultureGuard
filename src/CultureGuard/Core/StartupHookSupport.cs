using CultureGuard.Cli;
using CultureGuard.Models;

namespace CultureGuard.Core;

public sealed record StartupHookMarkerData(
    string Status,
    bool IsTestHost,
    string Host,
    string EntryAssembly,
    string ProcessPath,
    string BaseDirectory,
    string Runtime,
    string RequestedCulture,
    string CurrentCulture,
    string CurrentUICulture,
    string DefaultThreadCurrentCulture,
    string DefaultThreadCurrentUICulture,
    string? Error);

public static class StartupHookSupport
{
    public const string HookAssemblyFileName = "CultureGuard.StartupHook.dll";
    public const string DotNetStartupHooksEnvVar = "DOTNET_STARTUP_HOOKS";
    public const string CultureEnvVar = "CULTUREGUARD_CULTURE";
    public const string MarkerFileEnvVar = "CULTUREGUARD_HOOK_MARKER_FILE";
    public const string TargetDirEnvVar = "CULTUREGUARD_HOOK_TARGET_DIR";

    public static string ResolveHookAssemblyPath(string? baseDirectory = null, CliLanguage language = CliLanguage.En)
    {
        string root = string.IsNullOrWhiteSpace(baseDirectory)
            ? AppContext.BaseDirectory
            : baseDirectory;

        string[] candidates =
        [
            Path.Combine(root, HookAssemblyFileName),
            Path.Combine(root, "hooks", "net8.0", HookAssemblyFileName)
        ];

        foreach (string candidate in candidates)
        {
            if (File.Exists(candidate))
            {
                return Path.GetFullPath(candidate);
            }
        }

        throw new CultureGuardException(
            CultureGuardErrorCode.RunnerError,
            CliMessages.StartupHookNotFound(language, HookAssemblyFileName),
            CliMessages.StartupHookSearchedPaths(language, candidates));
    }

    public static Dictionary<string, string?> BuildEnvironmentVariables(
        string hookAssemblyPath,
        string culture,
        string markerFilePath,
        string targetAssemblyDirectory,
        Func<string, string?>? getEnvironmentVariable = null)
    {
        getEnvironmentVariable ??= Environment.GetEnvironmentVariable;
        string mergedHooks = MergeStartupHooks(getEnvironmentVariable(DotNetStartupHooksEnvVar), hookAssemblyPath);

        return new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
        {
            // VSTest can reset DefaultThreadCurrentUICulture after the startup hook
            // if it inherits the SDK's UI language from the invoking shell.
            ["DOTNET_CLI_UI_LANGUAGE"] = culture == "invariant" ? null : culture,
            ["VSLANG"] = null,
            ["PreferredUILang"] = null,
            [DotNetStartupHooksEnvVar] = mergedHooks,
            [CultureEnvVar] = culture,
            [MarkerFileEnvVar] = markerFilePath,
            [TargetDirEnvVar] = targetAssemblyDirectory
        };
    }

    internal static string MergeStartupHooks(string? existingHooks, string hookAssemblyPath)
    {
        string fullHookPath = Path.GetFullPath(hookAssemblyPath);
        if (string.IsNullOrWhiteSpace(existingHooks))
        {
            return fullHookPath;
        }

        StringComparison comparison = OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;

        List<string> entries = existingHooks
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToList();

        if (!entries.Any(e => string.Equals(e, fullHookPath, comparison)))
        {
            entries.Insert(0, fullHookPath);
        }

        return string.Join(Path.PathSeparator, entries);
    }

    public static StartupHookMarkerData ReadAndValidateMarker(
        string markerFilePath,
        string expectedCulture,
        string processDiagnostics,
        CliLanguage language = CliLanguage.En)
    {
        if (!File.Exists(markerFilePath))
        {
            throw new CultureGuardException(
                CultureGuardErrorCode.RunnerError,
                CliMessages.StartupHookMarkerMissing(language, expectedCulture),
                processDiagnostics);
        }

        string content;
        try
        {
            content = File.ReadAllText(markerFilePath);
        }
        catch (IOException ex)
        {
            throw new CultureGuardException(
                CultureGuardErrorCode.RunnerError,
                CliMessages.StartupHookMarkerReadError(language, expectedCulture, markerFilePath),
                ex.Message,
                ex);
        }

        StartupHookMarkerData marker = ParseMarkerContent(content);
        ValidateMarker(marker, expectedCulture, processDiagnostics, language);
        return marker;
    }

    internal static StartupHookMarkerData ParseMarkerContent(string content)
    {
        Dictionary<string, string> map = new(StringComparer.OrdinalIgnoreCase);
        foreach (string rawLine in content.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            int eq = rawLine.IndexOf('=');
            if (eq <= 0)
            {
                continue;
            }

            string key = rawLine[..eq].Trim();
            string value = rawLine[(eq + 1)..].Trim();
            map[key] = value;
        }

        return new StartupHookMarkerData(
            Status: map.GetValueOrDefault("status", string.Empty),
            IsTestHost: string.Equals(map.GetValueOrDefault("isTestHost", string.Empty), "true", StringComparison.OrdinalIgnoreCase),
            Host: map.GetValueOrDefault("host", string.Empty),
            EntryAssembly: map.GetValueOrDefault("entryAssembly", string.Empty),
            ProcessPath: map.GetValueOrDefault("processPath", string.Empty),
            BaseDirectory: map.GetValueOrDefault("baseDirectory", string.Empty),
            Runtime: map.GetValueOrDefault("runtime", string.Empty),
            RequestedCulture: map.GetValueOrDefault("requestedCulture", string.Empty),
            CurrentCulture: map.GetValueOrDefault("currentCulture", string.Empty),
            CurrentUICulture: map.GetValueOrDefault("currentUICulture", string.Empty),
            DefaultThreadCurrentCulture: map.GetValueOrDefault("defaultThreadCurrentCulture", string.Empty),
            DefaultThreadCurrentUICulture: map.GetValueOrDefault("defaultThreadCurrentUICulture", string.Empty),
            Error: map.TryGetValue("error", out string? err) && !string.IsNullOrWhiteSpace(err) ? err : null);
    }

    internal static void ValidateMarker(
        StartupHookMarkerData marker,
        string expectedCulture,
        string processDiagnostics,
        CliLanguage language = CliLanguage.En)
    {
        if (!string.Equals(marker.Status, "ok", StringComparison.OrdinalIgnoreCase))
        {
            bool cultureError = !string.IsNullOrWhiteSpace(marker.Error)
                && (marker.Error.Contains("CultureNotFoundException", StringComparison.OrdinalIgnoreCase)
                    || marker.Error.Contains("CultureMismatch", StringComparison.OrdinalIgnoreCase)
                    || marker.Error.Contains("culture", StringComparison.OrdinalIgnoreCase));

            throw new CultureGuardException(
                cultureError ? CultureGuardErrorCode.UnapplicableCulture : CultureGuardErrorCode.RunnerError,
                CliMessages.StartupHookReportedError(language, expectedCulture, marker.Error),
                processDiagnostics);
        }

        if (!marker.IsTestHost || string.IsNullOrWhiteSpace(marker.Host) || IsNonTestHost(marker.Host) || IsNonTestHost(marker.EntryAssembly))
        {
            throw new CultureGuardException(
                CultureGuardErrorCode.RunnerError,
                CliMessages.StartupHookNonTestHost(language, marker.Host, marker.EntryAssembly),
                processDiagnostics);
        }

        string expectedName = string.Equals(expectedCulture, "invariant", StringComparison.OrdinalIgnoreCase)
            ? string.Empty
            : expectedCulture;

        bool matchesAll = string.Equals(marker.CurrentCulture, expectedName, StringComparison.OrdinalIgnoreCase)
            && string.Equals(marker.CurrentUICulture, expectedName, StringComparison.OrdinalIgnoreCase)
            && string.Equals(marker.DefaultThreadCurrentCulture, expectedName, StringComparison.OrdinalIgnoreCase)
            && string.Equals(marker.DefaultThreadCurrentUICulture, expectedName, StringComparison.OrdinalIgnoreCase);

        if (!matchesAll)
        {
            throw new CultureGuardException(
                CultureGuardErrorCode.UnapplicableCulture,
                CliMessages.StartupHookCultureMismatch(
                    language,
                    expectedCulture,
                    expectedName,
                    marker.CurrentCulture,
                    marker.CurrentUICulture,
                    marker.DefaultThreadCurrentCulture,
                    marker.DefaultThreadCurrentUICulture),
                processDiagnostics);
        }
    }

    private static bool IsNonTestHost(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return false;
        }

        return string.Equals(name, "vstest.console", StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, "dotnet", StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, "datacollector", StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, "msbuild", StringComparison.OrdinalIgnoreCase);
    }
}
