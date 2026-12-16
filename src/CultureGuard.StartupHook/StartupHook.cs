using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;

// Must be in the global namespace per the .NET DOTNET_STARTUP_HOOKS specification.
internal class StartupHook
{
    private const string CultureEnvVar = "CULTUREGUARD_CULTURE";
    private const string MarkerFileEnvVar = "CULTUREGUARD_HOOK_MARKER_FILE";
    private const string TargetDirEnvVar = "CULTUREGUARD_HOOK_TARGET_DIR";
    private const string TargetAssemblyEnvVar = "CULTUREGUARD_HOOK_TARGET_ASSEMBLY";

    public static void Initialize()
    {
        string? requestedCulture = Environment.GetEnvironmentVariable(CultureEnvVar);
        if (string.IsNullOrWhiteSpace(requestedCulture))
        {
            return;
        }

        string? targetAssembly = Environment.GetEnvironmentVariable(TargetAssemblyEnvVar);
        string hostIdentity;
        string entryName;
        string entryAssemblyPath;
        string processPath;
        string targetMode;
        bool matched = !string.IsNullOrWhiteSpace(targetAssembly)
            ? IsExactTargetAssemblyProcess(
                targetAssembly,
                out hostIdentity,
                out entryName,
                out entryAssemblyPath,
                out processPath,
                out targetMode)
            : IsTestHostProcess(
                out hostIdentity,
                out entryName,
                out entryAssemblyPath,
                out processPath,
                out targetMode);

        if (!matched)
        {
            // Do not alter dotnet / vstest.console / datacollector or unrelated child processes and never emit a fake marker.
            return;
        }

        string trimmedCulture = requestedCulture.Trim();
        string? markerPath = Environment.GetEnvironmentVariable(MarkerFileEnvVar);

        try
        {
            CultureInfo targetCulture = string.Equals(trimmedCulture, "invariant", StringComparison.OrdinalIgnoreCase)
                ? CultureInfo.InvariantCulture
                : CultureInfo.GetCultureInfo(trimmedCulture);

            CultureInfo.DefaultThreadCurrentCulture = targetCulture;
            CultureInfo.DefaultThreadCurrentUICulture = targetCulture;
            CultureInfo.CurrentCulture = targetCulture;
            CultureInfo.CurrentUICulture = targetCulture;
            Thread.CurrentThread.CurrentCulture = targetCulture;
            Thread.CurrentThread.CurrentUICulture = targetCulture;

            string expectedName = targetCulture.Name;
            string actualCurrent = CultureInfo.CurrentCulture.Name;
            string actualUi = CultureInfo.CurrentUICulture.Name;
            string actualDefault = CultureInfo.DefaultThreadCurrentCulture?.Name ?? "<null>";
            string actualDefaultUi = CultureInfo.DefaultThreadCurrentUICulture?.Name ?? "<null>";

            bool allMatch = string.Equals(actualCurrent, expectedName, StringComparison.OrdinalIgnoreCase)
                && string.Equals(actualUi, expectedName, StringComparison.OrdinalIgnoreCase)
                && string.Equals(actualDefault, expectedName, StringComparison.OrdinalIgnoreCase)
                && string.Equals(actualDefaultUi, expectedName, StringComparison.OrdinalIgnoreCase);

            if (!allMatch)
            {
                string mismatch = $"Expected='{expectedName}', Current='{actualCurrent}', CurrentUI='{actualUi}', Default='{actualDefault}', DefaultUI='{actualDefaultUi}'";
                TryWriteMarker(
                    markerPath,
                    status: "error",
                    targetMode: targetMode,
                    hostIdentity: hostIdentity,
                    entryName: entryName,
                    entryAssemblyPath: entryAssemblyPath,
                    processPath: processPath,
                    requestedCulture: trimmedCulture,
                    currentCulture: actualCurrent,
                    currentUiCulture: actualUi,
                    defaultCulture: actualDefault,
                    defaultUiCulture: actualDefaultUi,
                    error: $"CultureMismatch: {mismatch}");
                throw new InvalidOperationException($"CultureGuard StartupHook could not verify applied culture in target test process: {mismatch}");
            }

            TryWriteMarker(
                markerPath,
                status: "ok",
                targetMode: targetMode,
                hostIdentity: hostIdentity,
                entryName: entryName,
                entryAssemblyPath: entryAssemblyPath,
                processPath: processPath,
                requestedCulture: trimmedCulture,
                currentCulture: actualCurrent,
                currentUiCulture: actualUi,
                defaultCulture: actualDefault,
                defaultUiCulture: actualDefaultUi,
                error: null);
        }
        catch (Exception ex)
        {
            TryWriteMarker(
                markerPath,
                status: "error",
                targetMode: targetMode,
                hostIdentity: hostIdentity,
                entryName: entryName,
                entryAssemblyPath: entryAssemblyPath,
                processPath: processPath,
                requestedCulture: trimmedCulture,
                currentCulture: CultureInfo.CurrentCulture.Name,
                currentUiCulture: CultureInfo.CurrentUICulture.Name,
                defaultCulture: CultureInfo.DefaultThreadCurrentCulture?.Name ?? string.Empty,
                defaultUiCulture: CultureInfo.DefaultThreadCurrentUICulture?.Name ?? string.Empty,
                error: $"{ex.GetType().Name}: {ex.Message}");
            throw;
        }
    }

    private static bool IsExactTargetAssemblyProcess(
        string targetAssembly,
        out string hostIdentity,
        out string entryName,
        out string entryAssemblyPath,
        out string processPath,
        out string targetMode)
    {
        processPath = Environment.ProcessPath ?? string.Empty;
        Assembly? entryAssembly = Assembly.GetEntryAssembly();
        entryName = entryAssembly?.GetName().Name ?? string.Empty;
        entryAssemblyPath = entryAssembly?.Location ?? string.Empty;
        targetMode = "exact-assembly";
        hostIdentity = string.Empty;

        string[] cmdArgs = Environment.GetCommandLineArgs();
        string arg0 = cmdArgs.Length > 0 ? cmdArgs[0] : string.Empty;
        string arg0Name = SafeGetFileNameWithoutExtension(arg0);

        if (IsExcludedHostName(entryName))
        {
            return false;
        }

        string expectedTargetPath;
        try
        {
            expectedTargetPath = Path.GetFullPath(targetAssembly.Trim());
        }
        catch
        {
            return false;
        }

        string expectedAssemblyName = SafeGetFileNameWithoutExtension(expectedTargetPath);
        string? expectedTargetDir = Path.GetDirectoryName(expectedTargetPath);

        bool exactLocationMatch = !string.IsNullOrWhiteSpace(entryAssemblyPath)
            && PathsEqual(entryAssemblyPath, expectedTargetPath);

        bool exactArg0FallbackMatch = string.IsNullOrWhiteSpace(entryAssemblyPath)
            && !string.IsNullOrWhiteSpace(expectedAssemblyName)
            && string.Equals(entryName, expectedAssemblyName, StringComparison.OrdinalIgnoreCase)
            && PathsEqual(AppContext.BaseDirectory, expectedTargetDir)
            && (PathsEqual(arg0, expectedTargetPath)
                || string.Equals(arg0Name, expectedAssemblyName, StringComparison.OrdinalIgnoreCase));

        if (!exactLocationMatch && !exactArg0FallbackMatch)
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(entryAssemblyPath) && !string.IsNullOrWhiteSpace(arg0))
        {
            entryAssemblyPath = arg0;
        }

        hostIdentity = !string.IsNullOrWhiteSpace(entryName)
            ? entryName
            : expectedAssemblyName;

        return !string.IsNullOrWhiteSpace(hostIdentity);
    }

    private static bool IsTestHostProcess(
        out string hostIdentity,
        out string entryName,
        out string entryAssemblyPath,
        out string processPath,
        out string targetMode)
    {
        processPath = Environment.ProcessPath ?? string.Empty;
        string processName = SafeGetFileNameWithoutExtension(processPath);
        Assembly? entryAssembly = Assembly.GetEntryAssembly();
        entryName = entryAssembly?.GetName().Name ?? string.Empty;
        entryAssemblyPath = entryAssembly?.Location ?? string.Empty;
        string friendlyName = AppDomain.CurrentDomain.FriendlyName ?? string.Empty;
        targetMode = "testhost";

        string[] cmdArgs = Environment.GetCommandLineArgs();
        string arg0Name = cmdArgs.Length > 0 ? SafeGetFileNameWithoutExtension(cmdArgs[0]) : string.Empty;

        // Explicitly exclude non-testhost .NET SDK/VSTest orchestrator processes.
        if (IsExcludedHostName(entryName) || IsExcludedHostName(arg0Name))
        {
            hostIdentity = string.Empty;
            return false;
        }

        if (IsTestHostName(entryName))
        {
            hostIdentity = entryName;
            return true;
        }

        if (IsTestHostName(arg0Name))
        {
            hostIdentity = arg0Name;
            return true;
        }

        if (IsTestHostName(processName))
        {
            hostIdentity = processName;
            return true;
        }

        if (IsTestHostName(friendlyName))
        {
            hostIdentity = friendlyName;
            return true;
        }

        // Fallback for custom testhost executables launched directly from the target test output directory.
        string? targetDir = Environment.GetEnvironmentVariable(TargetDirEnvVar);
        if (!string.IsNullOrWhiteSpace(targetDir)
            && !IsExcludedHostName(processName)
            && PathsEqual(AppContext.BaseDirectory, targetDir))
        {
            hostIdentity = !string.IsNullOrEmpty(entryName)
                ? entryName
                : (!string.IsNullOrEmpty(arg0Name) ? arg0Name : processName);
            return !string.IsNullOrEmpty(hostIdentity);
        }

        hostIdentity = string.Empty;
        return false;
    }

    private static bool IsTestHostName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return false;
        }

        return string.Equals(name, "testhost", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("testhost.", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("testhost-", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsExcludedHostName(string name)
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

    private static string SafeGetFileNameWithoutExtension(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return string.Empty;
        }

        try
        {
            return Path.GetFileNameWithoutExtension(path);
        }
        catch
        {
            return string.Empty;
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

    private static void TryWriteMarker(
        string? markerPath,
        string status,
        string targetMode,
        string hostIdentity,
        string entryName,
        string entryAssemblyPath,
        string processPath,
        string requestedCulture,
        string currentCulture,
        string currentUiCulture,
        string defaultCulture,
        string defaultUiCulture,
        string? error)
    {
        if (string.IsNullOrWhiteSpace(markerPath))
        {
            return;
        }

        try
        {
            string fullPath = Path.GetFullPath(markerPath);
            string? directory = Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            StringBuilder sb = new();
            sb.Append("status=").AppendLine(SanitizeLineValue(status));
            sb.Append("isTestHost=true").AppendLine();
            sb.Append("targetMode=").AppendLine(SanitizeLineValue(targetMode));
            sb.Append("pid=").AppendLine(Environment.ProcessId.ToString(CultureInfo.InvariantCulture));
            sb.Append("host=").AppendLine(SanitizeLineValue(hostIdentity));
            sb.Append("entryAssembly=").AppendLine(SanitizeLineValue(entryName));
            sb.Append("entryAssemblyPath=").AppendLine(SanitizeLineValue(entryAssemblyPath));
            sb.Append("processPath=").AppendLine(SanitizeLineValue(processPath));
            sb.Append("baseDirectory=").AppendLine(SanitizeLineValue(AppContext.BaseDirectory));
            sb.Append("runtime=").AppendLine(SanitizeLineValue(RuntimeInformation.FrameworkDescription));
            sb.Append("requestedCulture=").AppendLine(SanitizeLineValue(requestedCulture));
            sb.Append("currentCulture=").AppendLine(SanitizeLineValue(currentCulture));
            sb.Append("currentUICulture=").AppendLine(SanitizeLineValue(currentUiCulture));
            sb.Append("defaultThreadCurrentCulture=").AppendLine(SanitizeLineValue(defaultCulture));
            sb.Append("defaultThreadCurrentUICulture=").AppendLine(SanitizeLineValue(defaultUiCulture));
            if (!string.IsNullOrWhiteSpace(error))
            {
                sb.Append("error=").AppendLine(SanitizeLineValue(error));
            }

            string tempFile = $"{fullPath}.{Environment.ProcessId}.{Guid.NewGuid():N}.tmp";
            File.WriteAllText(tempFile, sb.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            File.Move(tempFile, fullPath, overwrite: true);
        }
        catch
        {
            // If writing fails, the parent orchestrator will detect the missing marker and fail explicitly.
        }
    }

    private static string SanitizeLineValue(string value) =>
        value.Replace('\r', ' ').Replace('\n', ' ').Trim();
}
