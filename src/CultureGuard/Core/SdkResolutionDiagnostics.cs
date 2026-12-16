using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using CultureGuard.Cli;

namespace CultureGuard.Core;

internal sealed record MissingSdkDiagnosticInfo(
    string? RequestedSdkVersion,
    string? GlobalJsonPath,
    string? RollForward,
    bool? AllowPrerelease,
    IReadOnlyList<string> InstalledSdks);

internal static partial class SdkResolutionDiagnostics
{
    internal const int HostFxrSdkResolveFailureExitCode = unchecked((int)0x8000809B); // -2147450725
    internal const int HostFxrSdkFindFailureExitCode = unchecked((int)0x80008091);    // -2147450735

    [GeneratedRegex(@"Requested SDK version:\s*(?<ver>[^\r\n]+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RequestedSdkVersionRegex();

    [GeneratedRegex(@"Install the \[(?<ver>[^\]]+)\]\s*\.NET SDK", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex InstallSdkBracketRegex();

    [GeneratedRegex(@"global\.json file:\s*(?<path>[^\r\n]+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex GlobalJsonFileRegex();

    [GeneratedRegex(@"update \[(?<path>[^\]]+global\.json)\]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex UpdateGlobalJsonBracketRegex();

    [GeneratedRegex(@"^\s*(?<ver>\d+\.\d+\.\d+[^\s\[]*)\s+\[.+?\]\s*$", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex InstalledSdkLineRegex();

    internal static MissingSdkDiagnosticInfo? TryDetect(
        string projectPath,
        int exitCode,
        string combinedOutput)
    {
        bool isSdkExitCode = exitCode == HostFxrSdkResolveFailureExitCode
            || exitCode == HostFxrSdkFindFailureExitCode;

        bool hasSdkOutputMarker = !string.IsNullOrWhiteSpace(combinedOutput)
            && (combinedOutput.Contains("Requested SDK version:", StringComparison.OrdinalIgnoreCase)
                || combinedOutput.Contains("A compatible .NET SDK was not found", StringComparison.OrdinalIgnoreCase)
                || combinedOutput.Contains("aka.ms/dotnet/sdk-not-found", StringComparison.OrdinalIgnoreCase)
                || (combinedOutput.Contains("global.json file:", StringComparison.OrdinalIgnoreCase)
                    && combinedOutput.Contains("SDK", StringComparison.OrdinalIgnoreCase)));

        if (!isSdkExitCode && !hasSdkOutputMarker)
        {
            return null;
        }

        string? requestedVersion = ExtractFirstGroup(combinedOutput, RequestedSdkVersionRegex(), "ver")
            ?? ExtractFirstGroup(combinedOutput, InstallSdkBracketRegex(), "ver");

        string? globalJsonPath = ExtractFirstGroup(combinedOutput, GlobalJsonFileRegex(), "path")
            ?? ExtractFirstGroup(combinedOutput, UpdateGlobalJsonBracketRegex(), "path");

        if (string.IsNullOrWhiteSpace(globalJsonPath))
        {
            globalJsonPath = FindNearestGlobalJsonWithSdk(projectPath);
        }

        string? rollForward = null;
        bool? allowPrerelease = null;
        if (!string.IsNullOrWhiteSpace(globalJsonPath) && File.Exists(globalJsonPath))
        {
            (string? fileSdkVersion, string? fileRollForward, bool? fileAllowPrerelease) = TryReadGlobalJsonSdk(globalJsonPath);
            if (string.IsNullOrWhiteSpace(requestedVersion) && !string.IsNullOrWhiteSpace(fileSdkVersion))
            {
                requestedVersion = fileSdkVersion;
            }
            rollForward = fileRollForward;
            allowPrerelease = fileAllowPrerelease;
        }

        List<string> installedSdks = ExtractInstalledSdks(combinedOutput);

        if (string.IsNullOrWhiteSpace(requestedVersion)
            && string.IsNullOrWhiteSpace(globalJsonPath)
            && !hasSdkOutputMarker)
        {
            return null;
        }

        return new MissingSdkDiagnosticInfo(
            RequestedSdkVersion: requestedVersion,
            GlobalJsonPath: globalJsonPath,
            RollForward: rollForward,
            AllowPrerelease: allowPrerelease,
            InstalledSdks: installedSdks);
    }

    internal static bool TryFormatFriendlyError(
        string projectPath,
        int exitCode,
        string combinedOutput,
        CliLanguage language,
        out string message,
        out string details)
    {
        MissingSdkDiagnosticInfo? info = TryDetect(projectPath, exitCode, combinedOutput);
        if (info is null)
        {
            message = string.Empty;
            details = string.Empty;
            return false;
        }

        message = CliMessages.MissingPinnedSdkMessage(
            language,
            projectPath,
            info.RequestedSdkVersion,
            info.GlobalJsonPath);

        details = BuildDetails(info, combinedOutput, language);
        return true;
    }

    private static string BuildDetails(
        MissingSdkDiagnosticInfo info,
        string combinedOutput,
        CliLanguage language)
    {
        bool tr = CliMessages.IsTurkish(language);
        StringBuilder sb = new();

        if (!string.IsNullOrWhiteSpace(info.RequestedSdkVersion))
        {
            string policySuffix = BuildPolicySuffix(info.RollForward, info.AllowPrerelease);
            sb.AppendLine(tr
                ? $"Gereken SDK    : {info.RequestedSdkVersion}{policySuffix}"
                : $"Required SDK   : {info.RequestedSdkVersion}{policySuffix}");
        }

        if (!string.IsNullOrWhiteSpace(info.GlobalJsonPath))
        {
            sb.AppendLine($"global.json    : {info.GlobalJsonPath}");
        }

        if (info.InstalledSdks.Count > 0)
        {
            string sdkList = string.Join(", ", info.InstalledSdks);
            sb.AppendLine(tr
                ? $"Kurulu SDK'lar : {sdkList}"
                : $"Installed SDKs : {sdkList}");
        }

        bool hasMatchingPrerelease = !string.IsNullOrWhiteSpace(info.RequestedSdkVersion)
            && !info.RequestedSdkVersion.Contains('-', StringComparison.Ordinal)
            && info.InstalledSdks.Any(s => s.StartsWith(info.RequestedSdkVersion + "-", StringComparison.OrdinalIgnoreCase));

        sb.AppendLine(tr ? "Çözüm:" : "How to fix:");

        if (!string.IsNullOrWhiteSpace(info.RequestedSdkVersion))
        {
            sb.AppendLine(tr
                ? $"  1. .NET SDK {info.RequestedSdkVersion} sürümünü kurun (https://dotnet.microsoft.com/download/dotnet)."
                : $"  1. Install .NET SDK {info.RequestedSdkVersion} (https://dotnet.microsoft.com/download/dotnet).");
        }
        else
        {
            sb.AppendLine(tr
                ? "  1. Proje için uyumlu bir .NET SDK kurun (https://dotnet.microsoft.com/download/dotnet)."
                : "  1. Install a compatible .NET SDK for this project (https://dotnet.microsoft.com/download/dotnet).");
        }

        if (!string.IsNullOrWhiteSpace(info.GlobalJsonPath))
        {
            if (hasMatchingPrerelease)
            {
                sb.AppendLine(tr
                    ? $"  2. Veya izole test kopyasında '{info.GlobalJsonPath}' dosyasını güncelleyin (ör. kurulu bir SDK sürümü seçin, 'rollForward' ayarını gevşetin veya ön sürüm SDK için '\"allowPrerelease\": true' ekleyin)."
                    : $"  2. Or update '{info.GlobalJsonPath}' in an isolated test copy (for example, set an installed SDK version, relax 'rollForward', or set '\"allowPrerelease\": true' for an installed prerelease SDK).");
            }
            else
            {
                sb.AppendLine(tr
                    ? $"  2. Veya izole test kopyasında '{info.GlobalJsonPath}' dosyasını kurulu bir SDK ile eşleşecek şekilde güncelleyin (ör. sürümü değiştirin veya 'rollForward' ayarını 'latestFeature' / 'latestMajor' yapın)."
                    : $"  2. Or update '{info.GlobalJsonPath}' in an isolated test copy to match an installed SDK (for example, change 'sdk.version' or relax 'rollForward' to 'latestFeature' / 'latestMajor').");
            }
        }
        else
        {
            sb.AppendLine(tr
                ? "  2. Proje üst dizinlerindeki global.json SDK sabitlemesini kurulu bir SDK ile eşleşecek şekilde güncelleyin."
                : "  2. Or update the pinned SDK version in global.json to match an installed SDK.");
        }

        sb.AppendLine(tr
            ? "  3. Kurulu SDK'ları doğrulamak için 'dotnet --list-sdks' komutunu çalıştırın."
            : "  3. Run 'dotnet --list-sdks' to inspect installed SDKs.");

        if (!string.IsNullOrWhiteSpace(combinedOutput))
        {
            sb.AppendLine(tr ? "--- MSBuild çıktısı ---" : "--- MSBuild output ---");
            sb.Append(combinedOutput.Trim());
        }

        return sb.ToString().TrimEnd();
    }

    private static string BuildPolicySuffix(string? rollForward, bool? allowPrerelease)
    {
        List<string> parts = [];
        if (!string.IsNullOrWhiteSpace(rollForward))
        {
            parts.Add($"rollForward: {rollForward}");
        }
        if (allowPrerelease.HasValue)
        {
            parts.Add($"allowPrerelease: {(allowPrerelease.Value ? "true" : "false")}");
        }
        return parts.Count > 0 ? $" ({string.Join(", ", parts)})" : string.Empty;
    }

    private static string? ExtractFirstGroup(string? input, Regex regex, string groupName)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return null;
        }

        Match match = regex.Match(input);
        if (!match.Success)
        {
            return null;
        }

        string value = match.Groups[groupName].Value.Trim();
        return string.IsNullOrWhiteSpace(value) ? null : value;
    }

    private static List<string> ExtractInstalledSdks(string? output)
    {
        List<string> sdks = [];
        if (string.IsNullOrWhiteSpace(output))
        {
            return sdks;
        }

        HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);
        foreach (Match match in InstalledSdkLineRegex().Matches(output))
        {
            string version = match.Groups["ver"].Value.Trim();
            if (!string.IsNullOrWhiteSpace(version) && seen.Add(version))
            {
                sdks.Add(version);
            }
        }

        return sdks;
    }

    private static string? FindNearestGlobalJsonWithSdk(string projectPath)
    {
        try
        {
            string? dir = Path.GetDirectoryName(Path.GetFullPath(projectPath));
            while (!string.IsNullOrWhiteSpace(dir))
            {
                string candidate = Path.Combine(dir, "global.json");
                if (File.Exists(candidate))
                {
                    (string? sdkVersion, string? rollForward, bool? allowPrerelease) = TryReadGlobalJsonSdk(candidate);
                    if (!string.IsNullOrWhiteSpace(sdkVersion)
                        || !string.IsNullOrWhiteSpace(rollForward)
                        || allowPrerelease.HasValue)
                    {
                        return candidate;
                    }
                }

                dir = Path.GetDirectoryName(dir);
            }
        }
        catch
        {
            // Best-effort global.json lookup.
        }

        return null;
    }

    private static (string? Version, string? RollForward, bool? AllowPrerelease) TryReadGlobalJsonSdk(string globalJsonPath)
    {
        try
        {
            string text = File.ReadAllText(globalJsonPath);
            using JsonDocument doc = JsonDocument.Parse(
                text,
                new JsonDocumentOptions
                {
                    CommentHandling = JsonCommentHandling.Skip,
                    AllowTrailingCommas = true
                });

            if (doc.RootElement.ValueKind != JsonValueKind.Object
                || !doc.RootElement.TryGetProperty("sdk", out JsonElement sdkElement)
                || sdkElement.ValueKind != JsonValueKind.Object)
            {
                return (null, null, null);
            }

            string? version = sdkElement.TryGetProperty("version", out JsonElement verEl) && verEl.ValueKind == JsonValueKind.String
                ? verEl.GetString()?.Trim()
                : null;

            string? rollForward = sdkElement.TryGetProperty("rollForward", out JsonElement rfEl) && rfEl.ValueKind == JsonValueKind.String
                ? rfEl.GetString()?.Trim()
                : null;

            bool? allowPrerelease = null;
            if (sdkElement.TryGetProperty("allowPrerelease", out JsonElement preEl)
                && preEl.ValueKind is JsonValueKind.True or JsonValueKind.False)
            {
                allowPrerelease = preEl.GetBoolean();
            }

            return (
                string.IsNullOrWhiteSpace(version) ? null : version,
                string.IsNullOrWhiteSpace(rollForward) ? null : rollForward,
                allowPrerelease);
        }
        catch
        {
            return (null, null, null);
        }
    }
}
