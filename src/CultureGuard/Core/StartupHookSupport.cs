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
    string? Error,
    string TargetMode = "",
    string EntryAssemblyPath = "");

public static class StartupHookSupport
{
    public const string HookAssemblyFileName = "CultureGuard.StartupHook.dll";
    public const string DotNetStartupHooksEnvVar = "DOTNET_STARTUP_HOOKS";
    public const string CultureEnvVar = "CULTUREGUARD_CULTURE";
    public const string MarkerFileEnvVar = "CULTUREGUARD_HOOK_MARKER_FILE";
    public const string TargetDirEnvVar = "CULTUREGUARD_HOOK_TARGET_DIR";
    public const string TargetAssemblyEnvVar = "CULTUREGUARD_HOOK_TARGET_ASSEMBLY";
    public const string TestingPlatformTelemetryOptOutEnvVar = "TESTINGPLATFORM_TELEMETRY_OPTOUT";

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
        Func<string, string?>? getEnvironmentVariable = null,
        string? targetAssemblyPath = null)
    {
        getEnvironmentVariable ??= Environment.GetEnvironmentVariable;
        string mergedHooks = MergeStartupHooks(getEnvironmentVariable(DotNetStartupHooksEnvVar), hookAssemblyPath);
        string? fullTargetAssemblyPath = string.IsNullOrWhiteSpace(targetAssemblyPath)
            ? null
            : Path.GetFullPath(targetAssemblyPath);

        Dictionary<string, string?> env = new(StringComparer.OrdinalIgnoreCase)
        {
            // VSTest and MTP can reset DefaultThreadCurrentUICulture after the startup hook
            // if they inherit the SDK's UI language from the invoking shell.
            ["DOTNET_CLI_UI_LANGUAGE"] = culture == "invariant" ? null : culture,
            ["VSLANG"] = null,
            ["PreferredUILang"] = null,
            [DotNetStartupHooksEnvVar] = mergedHooks,
            [CultureEnvVar] = culture,
            [MarkerFileEnvVar] = markerFilePath,
            [TargetDirEnvVar] = targetAssemblyDirectory,
            [TargetAssemblyEnvVar] = fullTargetAssemblyPath
        };

        if (fullTargetAssemblyPath is not null)
        {
            env[TestingPlatformTelemetryOptOutEnvVar] = "1";
        }

        return env;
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
        CliLanguage language = CliLanguage.En,
        string? expectedTargetAssemblyPath = null)
    {
        if (!File.Exists(markerFilePath))
        {
            string missingMessage = string.IsNullOrWhiteSpace(expectedTargetAssemblyPath)
                ? CliMessages.StartupHookMarkerMissing(language, expectedCulture)
                : CliMessages.StartupHookTargetProcessMarkerMissing(language, expectedCulture, Path.GetFileName(expectedTargetAssemblyPath));

            throw new CultureGuardException(
                CultureGuardErrorCode.RunnerError,
                missingMessage,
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
        ValidateMarker(marker, expectedCulture, processDiagnostics, language, expectedTargetAssemblyPath);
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
            Error: map.TryGetValue("error", out string? err) && !string.IsNullOrWhiteSpace(err) ? err : null,
            TargetMode: map.GetValueOrDefault("targetMode", string.Empty),
            EntryAssemblyPath: map.GetValueOrDefault("entryAssemblyPath", string.Empty));
    }

    internal static void ValidateMarker(
        StartupHookMarkerData marker,
        string expectedCulture,
        string processDiagnostics,
        CliLanguage language = CliLanguage.En,
        string? expectedTargetAssemblyPath = null)
    {
        bool scopedExactTarget = !string.IsNullOrWhiteSpace(expectedTargetAssemblyPath);
        string? expectedFullTargetPath = scopedExactTarget ? Path.GetFullPath(expectedTargetAssemblyPath!) : null;
        string? expectedTargetFileName = scopedExactTarget ? Path.GetFileName(expectedFullTargetPath!) : null;

        if (!string.Equals(marker.Status, "ok", StringComparison.OrdinalIgnoreCase))
        {
            bool cultureError = !string.IsNullOrWhiteSpace(marker.Error)
                && (marker.Error.Contains("CultureNotFoundException", StringComparison.OrdinalIgnoreCase)
                    || marker.Error.Contains("CultureMismatch", StringComparison.OrdinalIgnoreCase)
                    || marker.Error.Contains("culture", StringComparison.OrdinalIgnoreCase));

            string errorMessage = scopedExactTarget
                ? CliMessages.StartupHookTargetProcessReportedError(language, expectedCulture, expectedTargetFileName!, marker.Error)
                : CliMessages.StartupHookReportedError(language, expectedCulture, marker.Error);

            throw new CultureGuardException(
                cultureError ? CultureGuardErrorCode.UnapplicableCulture : CultureGuardErrorCode.RunnerError,
                errorMessage,
                processDiagnostics);
        }

        if (!marker.IsTestHost || string.IsNullOrWhiteSpace(marker.Host) || IsNonTestHost(marker.Host) || IsNonTestHost(marker.EntryAssembly))
        {
            string hostMessage = scopedExactTarget
                ? CliMessages.StartupHookWrongTargetProcess(language, expectedFullTargetPath!, marker.EntryAssembly, marker.EntryAssemblyPath)
                : CliMessages.StartupHookNonTestHost(language, marker.Host, marker.EntryAssembly);

            throw new CultureGuardException(
                CultureGuardErrorCode.RunnerError,
                hostMessage,
                processDiagnostics);
        }

        if (scopedExactTarget)
        {
            if (!string.IsNullOrWhiteSpace(marker.TargetMode)
                && !string.Equals(marker.TargetMode, "exact-assembly", StringComparison.OrdinalIgnoreCase))
            {
                throw new CultureGuardException(
                    CultureGuardErrorCode.RunnerError,
                    CliMessages.StartupHookWrongTargetProcess(language, expectedFullTargetPath!, marker.EntryAssembly, marker.EntryAssemblyPath),
                    processDiagnostics);
            }

            string expectedAssemblyName = Path.GetFileNameWithoutExtension(expectedFullTargetPath!);
            string? expectedTargetDir = Path.GetDirectoryName(expectedFullTargetPath!);

            bool entryNameMatches = string.Equals(marker.EntryAssembly, expectedAssemblyName, StringComparison.OrdinalIgnoreCase);
            bool pathMatches = !string.IsNullOrWhiteSpace(marker.EntryAssemblyPath)
                ? PathsEqual(marker.EntryAssemblyPath, expectedFullTargetPath)
                : PathsEqual(marker.BaseDirectory, expectedTargetDir);

            if (!entryNameMatches || !pathMatches)
            {
                throw new CultureGuardException(
                    CultureGuardErrorCode.RunnerError,
                    CliMessages.StartupHookWrongTargetProcess(language, expectedFullTargetPath!, marker.EntryAssembly, marker.EntryAssemblyPath),
                    processDiagnostics);
            }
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
            string mismatchMessage = scopedExactTarget
                ? CliMessages.StartupHookTargetProcessCultureMismatch(
                    language,
                    expectedCulture,
                    expectedTargetFileName!,
                    expectedName,
                    marker.CurrentCulture,
                    marker.CurrentUICulture,
                    marker.DefaultThreadCurrentCulture,
                    marker.DefaultThreadCurrentUICulture)
                : CliMessages.StartupHookCultureMismatch(
                    language,
                    expectedCulture,
                    expectedName,
                    marker.CurrentCulture,
                    marker.CurrentUICulture,
                    marker.DefaultThreadCurrentCulture,
                    marker.DefaultThreadCurrentUICulture);

            throw new CultureGuardException(
                CultureGuardErrorCode.UnapplicableCulture,
                mismatchMessage,
                processDiagnostics);
        }
    }

    private static bool PathsEqual(string? left, string? right)
    {
        if (string.IsNullOrWhiteSpace(left) || string.IsNullOrWhiteSpace(right))
        {
            return false;
        }

        try
        {
            string normalizedLeft = Path.GetFullPath(left).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string normalizedRight = Path.GetFullPath(right).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            StringComparison comparison = OperatingSystem.IsWindows()
                ? StringComparison.OrdinalIgnoreCase
                : StringComparison.Ordinal;
            return string.Equals(normalizedLeft, normalizedRight, comparison);
        }
        catch
        {
            return false;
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
            || string.Equals(name, "msbuild", StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, "CultureGuard", StringComparison.OrdinalIgnoreCase);
    }
}
