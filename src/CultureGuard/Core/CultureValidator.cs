using System.Globalization;
using System.Text.RegularExpressions;
using CultureGuard.Cli;
using CultureGuard.Models;

namespace CultureGuard.Core;

public static partial class CultureValidator
{
    private static readonly Lazy<Dictionary<string, string>> KnownCultures = new(BuildKnownCulturesMap);

    [GeneratedRegex("^[A-Za-z]{2,3}(-[A-Za-z0-9]{2,8})*$", RegexOptions.CultureInvariant)]
    private static partial Regex Bcp47Pattern();

    public static IReadOnlyList<string> ValidateAndNormalize(
        IReadOnlyList<string> requestedCultures,
        Func<string, string?>? getEnvironmentVariable = null,
        CliLanguage language = CliLanguage.En)
    {
        if (requestedCultures is null || requestedCultures.Count == 0)
        {
            throw new CultureGuardException(
                CultureGuardErrorCode.UnapplicableCulture,
                CliMessages.AtLeastOneCultureRequired(language));
        }

        getEnvironmentVariable ??= Environment.GetEnvironmentVariable;
        bool invariantMode = IsInvariantGlobalizationEnabled(getEnvironmentVariable);

        List<string> normalized = [];
        HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);

        foreach (string raw in requestedCultures)
        {
            string trimmed = (raw ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(trimmed))
            {
                throw new CultureGuardException(
                    CultureGuardErrorCode.UnapplicableCulture,
                    CliMessages.EmptyCultureName(language));
            }

            if (string.Equals(trimmed, "invariant", StringComparison.OrdinalIgnoreCase))
            {
                if (seen.Add("invariant"))
                {
                    normalized.Add("invariant");
                }
                continue;
            }

            if (invariantMode)
            {
                throw new CultureGuardException(
                    CultureGuardErrorCode.UnapplicableCulture,
                    CliMessages.InvariantGlobalizationEnabled(language, trimmed),
                    CliMessages.InvariantGlobalizationDetails(language));
            }

            if (!Bcp47Pattern().IsMatch(trimmed))
            {
                throw new CultureGuardException(
                    CultureGuardErrorCode.UnapplicableCulture,
                    CliMessages.InvalidCultureFormat(language, trimmed),
                    CliMessages.InvalidCultureFormatDetails(language));
            }

            if (!KnownCultures.Value.TryGetValue(trimmed, out string? canonicalName))
            {
                throw new CultureGuardException(
                    CultureGuardErrorCode.UnapplicableCulture,
                    CliMessages.UnknownCulture(language, trimmed),
                    CliMessages.UnknownCultureDetails(language));
            }

            try
            {
                CultureInfo resolved = CultureInfo.GetCultureInfo(canonicalName);
                if (string.IsNullOrEmpty(resolved.Name))
                {
                    throw new CultureGuardException(
                        CultureGuardErrorCode.UnapplicableCulture,
                        CliMessages.UnresolvedCultureName(language, trimmed));
                }
            }
            catch (CultureNotFoundException ex)
            {
                throw new CultureGuardException(
                    CultureGuardErrorCode.UnapplicableCulture,
                    CliMessages.CultureNotFoundOnSystem(language, trimmed),
                    ex.Message,
                    ex);
            }

            if (seen.Add(canonicalName))
            {
                normalized.Add(canonicalName);
            }
        }

        return normalized;
    }

    private static bool IsInvariantGlobalizationEnabled(Func<string, string?> getEnvironmentVariable)
    {
        string? value = getEnvironmentVariable("DOTNET_SYSTEM_GLOBALIZATION_INVARIANT");
        return string.Equals(value, "1", StringComparison.OrdinalIgnoreCase)
            || string.Equals(value, "true", StringComparison.OrdinalIgnoreCase);
    }

    private static Dictionary<string, string> BuildKnownCulturesMap()
    {
        Dictionary<string, string> map = new(StringComparer.OrdinalIgnoreCase);
        foreach (CultureInfo culture in CultureInfo.GetCultures(CultureTypes.AllCultures))
        {
            if (!string.IsNullOrEmpty(culture.Name))
            {
                map.TryAdd(culture.Name, culture.Name);
            }
        }
        return map;
    }
}
