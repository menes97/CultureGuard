using System.Globalization;
using System.Text;
using CultureGuard.Cli;
using CultureGuard.Models;

namespace CultureGuard.Core;

public static class ResultAnalyzer
{
    public const string ReportSchemaVersion = "1.2";

    public static string BuildMatchKey(ParsedTestResult test) =>
        BuildMatchKey(test, culture: null);

    public static string BuildMatchKey(ParsedTestResult test, string? culture)
    {
        // xUnit v3 XML (-xml) emits per-execution random GUIDs in the 'id' attribute,
        // so cross-culture and cross-rerun matching must use a canonical method + parameter signature.
        string methodSignature = BuildMethodSignature(test);
        string? rawParameters = test.Parameters;
        if (string.IsNullOrWhiteSpace(rawParameters))
        {
            rawParameters = XunitXmlParser.ExtractParameters(test.DisplayName, test.TypeName, test.MethodName);
        }

        string normalizedParameters = NormalizeParameters(rawParameters, culture);
        return $"sig:{methodSignature}{normalizedParameters}";
    }

    public static IReadOnlyList<string> FindCultureDependentCandidateMethods(
        IReadOnlyList<CultureRunResult> pass1Runs)
    {
        HashSet<ExactRawIdentity> promotedExactIdentities = FindPromotedExactIdentities(pass1Runs);
        Dictionary<string, List<ParsedTestResult>> byKey = new(StringComparer.Ordinal);
        foreach (CultureRunResult run in pass1Runs)
        {
            foreach ((string key, ParsedTestResult test) in IndexRunTests(run.Tests, run.Culture, promotedExactIdentities))
            {
                if (!byKey.TryGetValue(key, out List<ParsedTestResult>? list))
                {
                    list = [];
                    byKey[key] = list;
                }
                list.Add(test);
            }
        }

        HashSet<string> candidateMethods = new(StringComparer.Ordinal);
        int expectedCultureCount = pass1Runs.Count;

        foreach (List<ParsedTestResult> observations in byKey.Values)
        {
            bool hasFailure = observations.Any(t => t.Outcome == TestOutcome.Fail);
            bool allFailed = observations.Count == expectedCultureCount
                && observations.All(t => t.Outcome == TestOutcome.Fail);
            bool mixedOutcomesAcrossAllCultures = observations.Count == expectedCultureCount
                && observations.Select(t => t.Outcome).Distinct().Count() > 1;

            // Partial NotRun matches with zero failures are AmbiguousMatch (not culture failures),
            // so they do not trigger a Pass 2 rerun unless a real failure occurred.
            if ((hasFailure && !allFailed) || mixedOutcomesAcrossAllCultures)
            {
                string fqn = observations[0].FullyQualifiedMethodName;
                if (!string.IsNullOrWhiteSpace(fqn))
                {
                    candidateMethods.Add(fqn);
                }
            }
        }

        return candidateMethods.OrderBy(m => m, StringComparer.Ordinal).ToList();
    }

    public static CultureGuardReport Analyze(
        ProjectMetadata metadata,
        CliOptions options,
        IReadOnlyList<string> cultures,
        IReadOnlyList<CultureRunResult> pass1Runs,
        IReadOnlyList<CultureRunResult> pass2Runs,
        DateTimeOffset? timestampUtc = null)
    {
        HashSet<ExactRawIdentity> promotedExactIdentities = FindPromotedExactIdentities(pass1Runs);
        Dictionary<string, Dictionary<string, ParsedTestResult>> pass1ByKey = new(StringComparer.Ordinal);
        Dictionary<string, ParsedTestResult> representativeByKey = new(StringComparer.Ordinal);
        List<string> orderedKeys = [];

        foreach (CultureRunResult run in pass1Runs)
        {
            foreach ((string key, ParsedTestResult test) in IndexRunTests(run.Tests, run.Culture, promotedExactIdentities))
            {
                if (!pass1ByKey.TryGetValue(key, out Dictionary<string, ParsedTestResult>? perCulture))
                {
                    perCulture = new Dictionary<string, ParsedTestResult>(StringComparer.OrdinalIgnoreCase);
                    pass1ByKey[key] = perCulture;
                    representativeByKey[key] = test;
                    orderedKeys.Add(key);
                }
                perCulture[run.Culture] = test;
            }
        }

        Dictionary<string, Dictionary<string, ParsedTestResult>> pass2ByKey = new(StringComparer.Ordinal);
        foreach (CultureRunResult run in pass2Runs)
        {
            foreach ((string key, ParsedTestResult test) in IndexRunTests(run.Tests, run.Culture, promotedExactIdentities))
            {
                if (!pass2ByKey.TryGetValue(key, out Dictionary<string, ParsedTestResult>? perCulture))
                {
                    perCulture = new Dictionary<string, ParsedTestResult>(StringComparer.OrdinalIgnoreCase);
                    pass2ByKey[key] = perCulture;
                }
                perCulture[run.Culture] = test;
            }
        }

        List<TestComparisonResult> comparisons = [];

        foreach (string key in orderedKeys)
        {
            ParsedTestResult rep = representativeByKey[key];
            Dictionary<string, ParsedTestResult> p1Map = pass1ByKey[key];
            pass2ByKey.TryGetValue(key, out Dictionary<string, ParsedTestResult>? p2Map);

            List<string> passing = [];
            List<string> failing = [];
            List<string> skipped = [];
            List<string> notRun = [];
            List<string> inconsistent = [];
            Dictionary<string, CultureTestOutcome> resultsByCulture = new(StringComparer.OrdinalIgnoreCase);

            foreach (string culture in cultures)
            {
                bool hasP1 = p1Map.TryGetValue(culture, out ParsedTestResult? p1);
                TestOutcome p1Outcome = hasP1 ? p1!.Outcome : TestOutcome.NotRun;

                TestOutcome? p2Outcome = null;
                ParsedTestResult? p2 = null;
                if (p2Map is not null && p2Map.TryGetValue(culture, out p2))
                {
                    p2Outcome = p2.Outcome;
                }

                bool cultureInconsistent = p2Outcome.HasValue && p2Outcome.Value != p1Outcome;
                if (cultureInconsistent)
                {
                    inconsistent.Add(culture);
                }

                switch (p1Outcome)
                {
                    case TestOutcome.Pass:
                        passing.Add(culture);
                        break;
                    case TestOutcome.Fail:
                        failing.Add(culture);
                        break;
                    case TestOutcome.Skip:
                        skipped.Add(culture);
                        break;
                    case TestOutcome.NotRun:
                        notRun.Add(culture);
                        break;
                }

                resultsByCulture[culture] = new CultureTestOutcome(
                    Culture: culture,
                    Pass1Outcome: p1Outcome,
                    Pass2Outcome: p2Outcome,
                    DurationSeconds: p1?.DurationSeconds ?? 0.0,
                    ExceptionType: p1?.ExceptionType,
                    FailureMessage: p1?.FailureMessage,
                    Expected: p1?.Expected,
                    Actual: p1?.Actual,
                    SkipReason: p1?.SkipReason,
                    Output: p1?.Output,
                    Pass2FailureMessage: p2?.FailureMessage,
                    Pass2Expected: p2?.Expected,
                    Pass2Actual: p2?.Actual);
            }

            TestCategory category = ClassifyTest(
                cultures.Count,
                passing.Count,
                failing.Count,
                skipped.Count,
                notRun.Count,
                inconsistent.Count);

            Dictionary<string, string> rerunCommands = BuildRerunCommands(
                metadata,
                options,
                rep.FullyQualifiedMethodName,
                category,
                failing,
                inconsistent,
                cultures);

            comparisons.Add(new TestComparisonResult(
                MatchKey: key,
                TestId: rep.UniqueId,
                DisplayName: rep.DisplayName,
                TypeName: rep.TypeName,
                MethodName: rep.MethodName,
                FullyQualifiedMethodName: rep.FullyQualifiedMethodName,
                Parameters: rep.Parameters,
                Category: category,
                PassingCultures: passing,
                FailingCultures: failing,
                SkippedCultures: skipped,
                NotRunCultures: notRun,
                InconsistentCultures: inconsistent,
                ResultsByCulture: resultsByCulture,
                RerunCommands: rerunCommands));
        }

        comparisons.Sort(CompareForDisplay);

        int actualTotalTests = ComputeActualTotalTests(pass1Runs, comparisons.Count);

        ReportSummary summary = new(
            TotalTests: actualTotalTests,
            PassedEverywhere: comparisons.Count(t => t.Category == TestCategory.PassedEverywhere),
            CultureDependent: comparisons.Count(t => t.Category == TestCategory.CultureDependent),
            AlwaysFailing: comparisons.Count(t => t.Category == TestCategory.AlwaysFailing),
            Skipped: comparisons.Count(t => t.Category == TestCategory.Skipped),
            InconsistentOnRerun: comparisons.Count(t => t.Category == TestCategory.InconsistentOnRerun),
            AmbiguousMatch: comparisons.Count(t => t.Category == TestCategory.AmbiguousMatch),
            ComparisonEntries: comparisons.Count);

        List<CultureRunSummary> runSummaries = pass1Runs
            .Concat(pass2Runs)
            .Select(r => new CultureRunSummary(
                Culture: r.Culture,
                PassNumber: r.PassNumber,
                CommandLine: r.CommandLine,
                ExitCode: r.ExitCode,
                ElapsedSeconds: Math.Round(r.ElapsedSeconds, 4),
                Total: r.Total,
                Passed: r.Passed,
                Failed: r.Failed,
                Skipped: r.Skipped,
                Errors: r.Errors))
            .ToList();

        return new CultureGuardReport(
            SchemaVersion: ReportSchemaVersion,
            ToolVersion: CliParser.ToolVersion,
            TimestampUtc: timestampUtc ?? DateTimeOffset.UtcNow,
            ProjectPath: metadata.ProjectPath,
            TargetFramework: metadata.TargetFramework,
            TargetAssemblyPath: metadata.TargetPath,
            Configuration: options.Configuration,
            Cultures: cultures,
            RerunEnabled: !options.NoRerun,
            Summary: summary,
            CultureRuns: runSummaries,
            Tests: comparisons,
            RunnerKind: metadata.RunnerKind,
            FrameworkKind: metadata.FrameworkKind);
    }

    internal static int ComputeActualTotalTests(
        IReadOnlyList<CultureRunResult> pass1Runs,
        int fallbackComparisonCount)
    {
        if (pass1Runs.Count == 0)
        {
            return fallbackComparisonCount;
        }

        return pass1Runs.Max(run => run.Total > 0 ? run.Total : run.Tests.Count);
    }

    internal static TestCategory ClassifyTest(
        int cultureCount,
        int passingCount,
        int failingCount,
        int skippedCount,
        int notRunCount,
        int inconsistentCount)
    {
        if (inconsistentCount > 0)
        {
            return TestCategory.InconsistentOnRerun;
        }

        if (skippedCount == cultureCount && cultureCount > 0)
        {
            return TestCategory.Skipped;
        }

        if (failingCount == cultureCount && cultureCount > 0)
        {
            return TestCategory.AlwaysFailing;
        }

        if (passingCount == cultureCount && cultureCount > 0)
        {
            return TestCategory.PassedEverywhere;
        }

        if (failingCount == 0 && notRunCount > 0)
        {
            return TestCategory.AmbiguousMatch;
        }

        return TestCategory.CultureDependent;
    }

    internal static string BuildRerunCommand(
        ProjectMetadata metadata,
        CliOptions options,
        string culture,
        string fullyQualifiedMethodName)
    {
        if (metadata.RunnerKind == TestRunnerKind.VsTest)
        {
            // Route through the tool so that the testhost gets the hook and its marker.
            return ProcessRunner.FormatCommandLine("cultureguard",
                [metadata.ProjectPath, "--no-build", "-f", metadata.TargetFramework,
                 "-c", options.Configuration, "--cultures", culture]);
        }

        List<string> args =
        [
            "run",
            "--project",
            metadata.ProjectPath,
            "-c",
            options.Configuration
        ];

        if (!string.IsNullOrWhiteSpace(options.TargetFramework))
        {
            args.Add("-f");
            args.Add(options.TargetFramework);
        }

        args.Add("--");
        args.Add("-culture");
        args.Add(culture);
        args.Add("-method");
        args.Add(fullyQualifiedMethodName);

        return ProcessRunner.FormatCommandLine("dotnet", args);
    }

    private static Dictionary<string, string> BuildRerunCommands(
        ProjectMetadata metadata,
        CliOptions options,
        string fullyQualifiedMethodName,
        TestCategory category,
        IReadOnlyList<string> failingCultures,
        IReadOnlyList<string> inconsistentCultures,
        IReadOnlyList<string> allCultures)
    {
        Dictionary<string, string> commands = new(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(fullyQualifiedMethodName))
        {
            return commands;
        }

        IEnumerable<string> targetCultures = category switch
        {
            TestCategory.CultureDependent => failingCultures.Count > 0 ? failingCultures : allCultures,
            TestCategory.InconsistentOnRerun => inconsistentCultures.Concat(failingCultures).Distinct(StringComparer.OrdinalIgnoreCase),
            TestCategory.AlwaysFailing => allCultures.Take(1),
            _ => []
        };

        foreach (string culture in targetCultures)
        {
            commands[culture] = BuildRerunCommand(metadata, options, culture, fullyQualifiedMethodName);
        }

        return commands;
    }

    private readonly record struct ExactRawIdentity(
        string UniqueId,
        string MethodSignature,
        string DisplayName,
        string RawParameters);

    private static HashSet<ExactRawIdentity> FindPromotedExactIdentities(
        IReadOnlyList<CultureRunResult> pass1Runs)
    {
        // Only promote exact raw (id + method + display name + raw parameters) matches when the
        // exact tuple appears uniquely (count == 1) in every Pass 1 culture run. Requiring full
        // cross-culture coverage prevents comma-decimal subsets (e.g., tr-TR + de-DE) from
        // peeling away from dot-decimal cultures (e.g., en-US) before numeric normalization runs.
        if (pass1Runs.Count < 2)
        {
            return [];
        }

        HashSet<ExactRawIdentity>? candidates = null;

        foreach (CultureRunResult run in pass1Runs)
        {
            Dictionary<ExactRawIdentity, int> countsInRun = CountExactIdentitiesInRun(run.Tests);
            HashSet<ExactRawIdentity> uniqueInRun = [];

            foreach ((ExactRawIdentity identity, int count) in countsInRun)
            {
                if (count == 1)
                {
                    uniqueInRun.Add(identity);
                }
            }

            if (candidates is null)
            {
                candidates = uniqueInRun;
            }
            else
            {
                candidates.IntersectWith(uniqueInRun);
            }

            if (candidates.Count == 0)
            {
                break;
            }
        }

        return candidates ?? [];
    }

    private static Dictionary<ExactRawIdentity, int> CountExactIdentitiesInRun(
        IReadOnlyList<ParsedTestResult> tests)
    {
        Dictionary<ExactRawIdentity, int> counts = [];
        foreach (ParsedTestResult test in tests)
        {
            if (TryCreateExactRawIdentity(test, out ExactRawIdentity identity))
            {
                counts.TryGetValue(identity, out int count);
                counts[identity] = count + 1;
            }
        }

        return counts;
    }

    private static bool TryCreateExactRawIdentity(ParsedTestResult test, out ExactRawIdentity identity)
    {
        string? uniqueId = test.UniqueId?.Trim();
        if (string.IsNullOrEmpty(uniqueId))
        {
            identity = default;
            return false;
        }

        string methodSignature = BuildMethodSignature(test).Trim();
        string displayName = test.DisplayName.Trim();
        if (string.IsNullOrEmpty(methodSignature) || string.IsNullOrEmpty(displayName))
        {
            identity = default;
            return false;
        }

        string rawParameters = ExtractRawParameters(test);
        identity = new ExactRawIdentity(uniqueId, methodSignature, displayName, rawParameters);
        return true;
    }

    private static string ExtractRawParameters(ParsedTestResult test)
    {
        if (!string.IsNullOrWhiteSpace(test.Parameters))
        {
            return test.Parameters.Trim();
        }

        return XunitXmlParser.ExtractParameters(test.DisplayName, test.TypeName, test.MethodName)?.Trim()
            ?? string.Empty;
    }

    private static string BuildExactMatchKey(ExactRawIdentity identity)
    {
        string id = EscapeExactKeySegment(identity.UniqueId);
        string method = EscapeExactKeySegment(identity.MethodSignature);
        string displayName = EscapeExactKeySegment(identity.DisplayName);
        string parameters = EscapeExactKeySegment(identity.RawParameters);
        return string.IsNullOrEmpty(parameters)
            ? $"exact:{id}|{method}|{displayName}"
            : $"exact:{id}|{method}|{displayName}|{parameters}";
    }

    private static string EscapeExactKeySegment(string value)
    {
        if (value.IndexOfAny(['\\', '|']) < 0)
        {
            return value;
        }

        StringBuilder sb = new(value.Length + 4);
        foreach (char c in value)
        {
            if (c is '\\' or '|')
            {
                sb.Append('\\');
            }

            sb.Append(c);
        }

        return sb.ToString();
    }

    private static IReadOnlyList<(string Key, ParsedTestResult Test)> IndexRunTests(
        IReadOnlyList<ParsedTestResult> tests,
        string? culture,
        IReadOnlySet<ExactRawIdentity>? promotedExactIdentities = null)
    {
        List<(string, ParsedTestResult)> indexed = new(tests.Count);
        Dictionary<ExactRawIdentity, int>? exactCountsInRun =
            promotedExactIdentities is { Count: > 0 }
                ? CountExactIdentitiesInRun(tests)
                : null;
        Dictionary<string, int> occurrences = new(StringComparer.Ordinal);

        foreach (ParsedTestResult test in tests)
        {
            string baseKey;
            if (promotedExactIdentities is { Count: > 0 }
                && exactCountsInRun is not null
                && TryCreateExactRawIdentity(test, out ExactRawIdentity exactIdentity)
                && promotedExactIdentities.Contains(exactIdentity)
                && exactCountsInRun.TryGetValue(exactIdentity, out int exactCount)
                && exactCount == 1)
            {
                baseKey = BuildExactMatchKey(exactIdentity);
            }
            else
            {
                baseKey = BuildMatchKey(test, culture);
            }

            occurrences.TryGetValue(baseKey, out int count);
            count++;
            occurrences[baseKey] = count;

            string finalKey = count == 1 ? baseKey : $"{baseKey}#{count}";
            indexed.Add((finalKey, test));
        }

        return indexed;
    }

    internal static string NormalizeParameters(string? parameters, string? culture)
    {
        if (string.IsNullOrWhiteSpace(parameters))
        {
            return string.Empty;
        }

        string trimmed = parameters.Trim();
        if (trimmed.Length < 2 || trimmed[0] != '(' || trimmed[^1] != ')')
        {
            return trimmed;
        }

        string inner = trimmed[1..^1];
        if (string.IsNullOrWhiteSpace(inner))
        {
            return "()";
        }

        CultureInfo cultureInfo = ResolveCultureInfo(culture);
        List<string> parts = SplitTopLevelArguments(inner);
        List<string> normalized = new(parts.Count);

        foreach (string part in parts)
        {
            normalized.Add(NormalizeArgumentToken(part, cultureInfo));
        }

        return $"({string.Join(", ", normalized)})";
    }

    private static string BuildMethodSignature(ParsedTestResult test)
    {
        string fqn = test.FullyQualifiedMethodName;
        if (string.IsNullOrWhiteSpace(fqn))
        {
            return test.DisplayName;
        }

        if (!string.IsNullOrEmpty(test.DisplayName)
            && test.DisplayName.StartsWith(fqn, StringComparison.Ordinal))
        {
            string suffix = test.DisplayName[fqn.Length..];
            if (suffix.StartsWith('<'))
            {
                int genericEnd = FindGenericArgumentsEnd(suffix);
                if (genericEnd > 0)
                {
                    return $"{fqn}{suffix[..(genericEnd + 1)]}";
                }
            }
        }

        return fqn;
    }

    private static int FindGenericArgumentsEnd(string text)
    {
        int depth = 0;
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] == '<')
            {
                depth++;
            }
            else if (text[i] == '>')
            {
                depth--;
                if (depth == 0)
                {
                    return i;
                }
            }
        }

        return -1;
    }

    private static List<string> SplitTopLevelArguments(string input)
    {
        List<string> results = [];
        int start = 0;
        int parenDepth = 0;
        int bracketDepth = 0;
        int braceDepth = 0;
        bool inDoubleQuote = false;
        bool inEscapedDoubleQuote = false;
        bool inSingleQuote = false;
        bool escaped = false;

        for (int i = 0; i < input.Length; i++)
        {
            char c = input[i];
            if (escaped)
            {
                escaped = false;
                continue;
            }

            if (inEscapedDoubleQuote)
            {
                if (c == '\\')
                {
                    int bsCount = 1;
                    while (i + bsCount < input.Length && input[i + bsCount] == '\\')
                    {
                        bsCount++;
                    }

                    if (i + bsCount < input.Length && input[i + bsCount] == '"')
                    {
                        if (bsCount == 1)
                        {
                            inEscapedDoubleQuote = false;
                        }
                        i += bsCount;
                        continue;
                    }

                    i += bsCount - 1;
                }
                continue;
            }

            if (inDoubleQuote)
            {
                if (c == '\\')
                {
                    escaped = true;
                }
                else if (c == '"')
                {
                    inDoubleQuote = false;
                }
                continue;
            }

            if (inSingleQuote)
            {
                if (c == '\\')
                {
                    escaped = true;
                }
                else if (c == '\'')
                {
                    inSingleQuote = false;
                }
                continue;
            }

            if (c == '\\' && i + 1 < input.Length && input[i + 1] == '"')
            {
                inEscapedDoubleQuote = true;
                i++;
                continue;
            }

            switch (c)
            {
                case '"':
                    inDoubleQuote = true;
                    break;
                case '\'':
                    inSingleQuote = true;
                    break;
                case '(':
                    parenDepth++;
                    break;
                case ')':
                    if (parenDepth > 0)
                    {
                        parenDepth--;
                    }
                    break;
                case '[':
                    bracketDepth++;
                    break;
                case ']':
                    if (bracketDepth > 0)
                    {
                        bracketDepth--;
                    }
                    break;
                case '{':
                    braceDepth++;
                    break;
                case '}':
                    if (braceDepth > 0)
                    {
                        braceDepth--;
                    }
                    break;
                case ',' when parenDepth == 0 && bracketDepth == 0 && braceDepth == 0:
                    if (IsArgumentSeparatorComma(input, i))
                    {
                        results.Add(input[start..i].Trim());
                        start = i + 1;
                    }
                    break;
            }
        }

        if (start <= input.Length)
        {
            results.Add(input[start..].Trim());
        }

        return results;
    }

    private static string NormalizeArgumentToken(string token, CultureInfo cultureInfo)
    {
        string trimmed = token.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return trimmed;
        }

        int colonIndex = FindParameterNameColon(trimmed);
        if (colonIndex > 0)
        {
            string paramName = trimmed[..colonIndex];
            string rawValue = trimmed[(colonIndex + 1)..].Trim();
            string normalizedValue = NormalizeParameterValue(rawValue, cultureInfo);
            return $"{paramName}: {normalizedValue}";
        }

        return NormalizeParameterValue(trimmed, cultureInfo);
    }

    private static int FindParameterNameColon(string token)
    {
        int colonIndex = token.IndexOf(": ", StringComparison.Ordinal);
        if (colonIndex <= 0)
        {
            return -1;
        }

        string candidateName = token[..colonIndex];
        return IsParameterIdentifier(candidateName) ? colonIndex : -1;
    }

    private static bool IsParameterIdentifier(string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return false;
        }

        int start = value[0] == '@' ? 1 : 0;
        if (start >= value.Length)
        {
            return false;
        }

        if (!(char.IsLetter(value[start]) || value[start] == '_'))
        {
            return false;
        }

        for (int i = start + 1; i < value.Length; i++)
        {
            if (!(char.IsLetterOrDigit(value[i]) || value[i] == '_'))
            {
                return false;
            }
        }

        return true;
    }

    private static string NormalizeParameterValue(string rawValue, CultureInfo cultureInfo)
    {
        string value = rawValue.Trim();
        if (string.IsNullOrEmpty(value))
        {
            return value;
        }

        if ((value.Length >= 2 && value[0] == '"' && value[^1] == '"')
            || (value.Length >= 4 && value.StartsWith("\\\"", StringComparison.Ordinal) && value.EndsWith("\\\"", StringComparison.Ordinal))
            || (value.Length >= 2 && value[0] == '\'' && value[^1] == '\''))
        {
            return value;
        }

        if (HasMatchingOuterDelimiters(value, '[', ']'))
        {
            string inner = value[1..^1];
            if (string.IsNullOrWhiteSpace(inner))
            {
                return "[]";
            }

            List<string> items = SplitTopLevelArguments(inner);
            List<string> normalizedItems = items.Select(item => NormalizeParameterValue(item, cultureInfo)).ToList();
            return $"[{string.Join(", ", normalizedItems)}]";
        }

        if (HasMatchingOuterDelimiters(value, '(', ')'))
        {
            string inner = value[1..^1];
            if (string.IsNullOrWhiteSpace(inner))
            {
                return "()";
            }

            List<string> items = SplitTopLevelArguments(inner);
            List<string> normalizedItems = items.Select(item => NormalizeParameterValue(item, cultureInfo)).ToList();
            return $"({string.Join(", ", normalizedItems)})";
        }

        if (TryNormalizeNumber(value, cultureInfo, out string normalizedNumber))
        {
            return normalizedNumber;
        }

        if (TryNormalizeDateTime(value, cultureInfo, out string normalizedDateTime))
        {
            return normalizedDateTime;
        }

        return value;
    }

    private static bool HasMatchingOuterDelimiters(string value, char open, char close)
    {
        if (value.Length < 2 || value[0] != open || value[^1] != close)
        {
            return false;
        }

        int depth = 0;
        bool inDoubleQuote = false;
        bool inEscapedDoubleQuote = false;
        bool inSingleQuote = false;
        bool escaped = false;

        for (int i = 0; i < value.Length; i++)
        {
            char c = value[i];
            if (escaped)
            {
                escaped = false;
                continue;
            }

            if (inEscapedDoubleQuote)
            {
                if (c == '\\')
                {
                    int bsCount = 1;
                    while (i + bsCount < value.Length && value[i + bsCount] == '\\')
                    {
                        bsCount++;
                    }

                    if (i + bsCount < value.Length && value[i + bsCount] == '"')
                    {
                        if (bsCount == 1)
                        {
                            inEscapedDoubleQuote = false;
                        }
                        i += bsCount;
                        continue;
                    }

                    i += bsCount - 1;
                }
                continue;
            }

            if (inDoubleQuote)
            {
                if (c == '\\')
                {
                    escaped = true;
                }
                else if (c == '"')
                {
                    inDoubleQuote = false;
                }
                continue;
            }

            if (inSingleQuote)
            {
                if (c == '\\')
                {
                    escaped = true;
                }
                else if (c == '\'')
                {
                    inSingleQuote = false;
                }
                continue;
            }

            if (c == '\\' && i + 1 < value.Length && value[i + 1] == '"')
            {
                inEscapedDoubleQuote = true;
                i++;
                continue;
            }

            if (c == '"')
            {
                inDoubleQuote = true;
            }
            else if (c == '\'')
            {
                inSingleQuote = true;
            }
            else if (c == open)
            {
                depth++;
            }
            else if (c == close)
            {
                depth--;
                if (depth == 0)
                {
                    return i == value.Length - 1;
                }
            }
        }

        return false;
    }

    private static bool IsArgumentSeparatorComma(string input, int commaIndex)
    {
        if (commaIndex + 1 < input.Length && char.IsWhiteSpace(input[commaIndex + 1]))
        {
            return true;
        }

        int prevIdx = commaIndex - 1;
        while (prevIdx >= 0 && char.IsWhiteSpace(input[prevIdx]))
        {
            prevIdx--;
        }

        int nextIdx = commaIndex + 1;
        while (nextIdx < input.Length && char.IsWhiteSpace(input[nextIdx]))
        {
            nextIdx++;
        }

        bool prevIsDigit = prevIdx >= 0 && IsNumericDigitChar(input[prevIdx]);
        bool nextIsDigit = nextIdx < input.Length && IsNumericDigitChar(input[nextIdx]);
        return !(prevIsDigit && nextIsDigit);
    }

    private static bool IsNumericDigitChar(char c) =>
        (c >= '0' && c <= '9')
        || (c >= '\u0660' && c <= '\u0669')
        || (c >= '\u06F0' && c <= '\u06F9');

    private static bool TryNormalizeNumber(string rawValue, CultureInfo cultureInfo, out string normalized)
    {
        string cleaned = NormalizeNumericGlyphs(rawValue);
        if (string.IsNullOrEmpty(cleaned))
        {
            normalized = rawValue;
            return false;
        }

        string suffix = string.Empty;
        string numberCandidate = cleaned;
        if (cleaned.Length >= 2
            && cleaned[^1] is 'd' or 'D' or 'f' or 'F' or 'm' or 'M'
            && IsNumericDigitChar(cleaned[^2]))
        {
            suffix = char.ToLowerInvariant(cleaned[^1]).ToString();
            numberCandidate = cleaned[..^1];
        }

        if (decimal.TryParse(numberCandidate, NumberStyles.Float, cultureInfo, out decimal cultureDecimal))
        {
            normalized = cultureDecimal.ToString("G", CultureInfo.InvariantCulture) + suffix;
            return true;
        }

        string arabicDotNormalized = numberCandidate.Replace('\u066B', '.');
        if (decimal.TryParse(arabicDotNormalized, NumberStyles.Float, CultureInfo.InvariantCulture, out decimal invariantDecimal))
        {
            normalized = invariantDecimal.ToString("G", CultureInfo.InvariantCulture) + suffix;
            return true;
        }

        if (double.TryParse(numberCandidate, NumberStyles.Float, cultureInfo, out double cultureDouble))
        {
            normalized = cultureDouble.ToString("G17", CultureInfo.InvariantCulture) + suffix;
            return true;
        }

        if (double.TryParse(arabicDotNormalized, NumberStyles.Float, CultureInfo.InvariantCulture, out double invariantDouble))
        {
            normalized = invariantDouble.ToString("G17", CultureInfo.InvariantCulture) + suffix;
            return true;
        }

        normalized = rawValue;
        return false;
    }

    private static string NormalizeNumericGlyphs(string value)
    {
        StringBuilder sb = new(value.Length);
        foreach (char c in value)
        {
            if (c is '\u200E' or '\u200F' or '\u061C')
            {
                continue;
            }

            if (c == '\u2212')
            {
                sb.Append('-');
            }
            else if (c is >= '\u0660' and <= '\u0669')
            {
                sb.Append((char)('0' + (c - '\u0660')));
            }
            else if (c is >= '\u06F0' and <= '\u06F9')
            {
                sb.Append((char)('0' + (c - '\u06F0')));
            }
            else
            {
                sb.Append(c);
            }
        }

        return sb.ToString().Trim();
    }

    private static bool TryNormalizeDateTime(string rawValue, CultureInfo cultureInfo, out string normalized)
    {
        int sepIdx = rawValue.IndexOfAny([' ', 'T']);
        if (sepIdx <= 0 || !rawValue.Contains(':'))
        {
            normalized = rawValue;
            return false;
        }

        string datePart = rawValue[..sepIdx];
        if (datePart.IndexOfAny(['/', '.', '-']) < 0)
        {
            normalized = rawValue;
            return false;
        }

        bool hasTimeZone = rawValue.EndsWith('Z') || rawValue.Contains('+') || rawValue.LastIndexOf('-') > sepIdx;
        if (hasTimeZone)
        {
            if (DateTimeOffset.TryParseExact(rawValue, "O", CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTimeOffset isoDto))
            {
                normalized = isoDto.ToString("O", CultureInfo.InvariantCulture);
                return true;
            }

            if (DateTimeOffset.TryParse(rawValue, cultureInfo, DateTimeStyles.RoundtripKind, out DateTimeOffset cultureDto))
            {
                normalized = cultureDto.ToString("O", CultureInfo.InvariantCulture);
                return true;
            }
        }

        if (DateTime.TryParseExact(rawValue, "O", CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTime isoDt))
        {
            normalized = isoDt.ToString("O", CultureInfo.InvariantCulture);
            return true;
        }

        if (DateTime.TryParse(rawValue, cultureInfo, DateTimeStyles.RoundtripKind, out DateTime cultureDt))
        {
            normalized = cultureDt.ToString("O", CultureInfo.InvariantCulture);
            return true;
        }

        normalized = rawValue;
        return false;
    }

    private static CultureInfo ResolveCultureInfo(string? culture)
    {
        if (string.IsNullOrWhiteSpace(culture)
            || string.Equals(culture, "invariant", StringComparison.OrdinalIgnoreCase))
        {
            return CultureInfo.InvariantCulture;
        }

        try
        {
            return CultureInfo.GetCultureInfo(culture);
        }
        catch (CultureNotFoundException)
        {
            return CultureInfo.InvariantCulture;
        }
    }

    private static int CompareForDisplay(TestComparisonResult a, TestComparisonResult b)
    {
        int catCompare = CategoryOrder(a.Category).CompareTo(CategoryOrder(b.Category));
        if (catCompare != 0)
        {
            return catCompare;
        }

        return string.Compare(a.DisplayName, b.DisplayName, StringComparison.Ordinal);
    }

    private static int CategoryOrder(TestCategory category) => category switch
    {
        TestCategory.CultureDependent => 0,
        TestCategory.InconsistentOnRerun => 1,
        TestCategory.AlwaysFailing => 2,
        TestCategory.AmbiguousMatch => 3,
        TestCategory.Skipped => 4,
        TestCategory.PassedEverywhere => 5,
        _ => 6
    };
}
