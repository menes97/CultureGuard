using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using CultureGuard.Cli;
using CultureGuard.Models;

namespace CultureGuard.Core;

public static class TrxParser
{
    private sealed record UnitTestDefinition(
        string Id,
        string Name,
        string Storage,
        string ClassName,
        string MethodName);

    public static ParsedAssemblyReport ParseFile(string trxPath, string culture, CliLanguage language = CliLanguage.En)
    {
        if (!File.Exists(trxPath))
        {
            throw new CultureGuardException(
                CultureGuardErrorCode.MissingReport,
                CliMessages.ReportFileNotCreated(language, "TRX", culture, trxPath));
        }

        string trxContent;
        try
        {
            trxContent = File.ReadAllText(trxPath);
        }
        catch (IOException ex)
        {
            throw new CultureGuardException(
                CultureGuardErrorCode.MissingReport,
                CliMessages.ReportFileReadError(language, "TRX", culture, trxPath),
                ex.Message,
                ex);
        }

        if (string.IsNullOrWhiteSpace(trxContent))
        {
            throw new CultureGuardException(
                CultureGuardErrorCode.MissingReport,
                CliMessages.ReportFileEmpty(language, "TRX", culture, trxPath));
        }

        return ParseContent(trxContent, culture, language);
    }

    public static ParsedAssemblyReport ParseContent(string trxContent, string culture, CliLanguage language = CliLanguage.En)
    {
        XDocument doc;
        try
        {
            doc = XDocument.Parse(trxContent);
        }
        catch (XmlException ex)
        {
            throw new CultureGuardException(
                CultureGuardErrorCode.MissingReport,
                CliMessages.ReportInvalidXml(language, "TRX", culture),
                ex.Message,
                ex);
        }

        XElement? root = doc.Root;
        if (root is null || !string.Equals(root.Name.LocalName, "TestRun", StringComparison.OrdinalIgnoreCase))
        {
            throw new CultureGuardException(
                CultureGuardErrorCode.MissingReport,
                CliMessages.ReportMissingElement(language, "TRX", culture, "TestRun"));
        }

        XNamespace ns = root.Name.Namespace;
        Dictionary<string, UnitTestDefinition> definitions = ParseTestDefinitions(root, ns);

        List<ParsedTestResult> tests = [];
        XElement? resultsElement = root.Element(ns + "Results");
        if (resultsElement is not null)
        {
            foreach (XElement resultEl in resultsElement.Elements(ns + "UnitTestResult"))
            {
                CollectLeafResults(resultEl, ns, definitions, inheritedTestId: null, culture, tests);
            }
        }

        string assemblyName = definitions.Values
            .Select(d => d.Storage)
            .FirstOrDefault(s => !string.IsNullOrWhiteSpace(s))
            ?? string.Empty;

        XElement? summaryElement = root.Element(ns + "ResultSummary");
        string summaryOutcome = summaryElement?.Attribute("outcome")?.Value?.Trim() ?? string.Empty;
        XElement? countersElement = summaryElement?.Element(ns + "Counters");

        int total = tests.Count > 0 ? tests.Count : ParseInt(countersElement?.Attribute("total")?.Value);
        int passed = tests.Count > 0 ? tests.Count(t => t.Outcome == TestOutcome.Pass) : ParseInt(countersElement?.Attribute("passed")?.Value);
        int failed = tests.Count > 0 ? tests.Count(t => t.Outcome == TestOutcome.Fail) : ParseInt(countersElement?.Attribute("failed")?.Value);
        int skipped = tests.Count > 0 ? tests.Count(t => t.Outcome == TestOutcome.Skip) : ParseInt(countersElement?.Attribute("notExecuted")?.Value);

        List<string> assemblyErrors = [];
        bool fatalSummaryOutcome = string.Equals(summaryOutcome, "Error", StringComparison.OrdinalIgnoreCase)
            || string.Equals(summaryOutcome, "Aborted", StringComparison.OrdinalIgnoreCase);

        XElement? runInfosElement = summaryElement?.Element(ns + "RunInfos");
        if (runInfosElement is not null)
        {
            foreach (XElement runInfo in runInfosElement.Elements(ns + "RunInfo"))
            {
                string infoOutcome = runInfo.Attribute("outcome")?.Value?.Trim() ?? string.Empty;
                if (string.Equals(infoOutcome, "Error", StringComparison.OrdinalIgnoreCase)
                    && (fatalSummaryOutcome || tests.Count == 0))
                {
                    string text = runInfo.Element(ns + "Text")?.Value?.Trim() ?? runInfo.Value.Trim();
                    if (!string.IsNullOrWhiteSpace(text))
                    {
                        assemblyErrors.Add($"[RunInfo:{infoOutcome}] {text}");
                    }
                }
            }
        }

        if (fatalSummaryOutcome && assemblyErrors.Count == 0)
        {
            assemblyErrors.Add($"TRX ResultSummary outcome='{summaryOutcome}'.");
        }

        double totalTimeSeconds = ParseRunDurationSeconds(root, ns, tests);

        return new ParsedAssemblyReport(
            AssemblyName: assemblyName,
            Total: total,
            Passed: passed,
            Failed: failed,
            Skipped: skipped,
            Errors: assemblyErrors.Count,
            TimeSeconds: totalTimeSeconds,
            AssemblyErrors: assemblyErrors,
            Tests: tests);
    }

    private static Dictionary<string, UnitTestDefinition> ParseTestDefinitions(XElement root, XNamespace ns)
    {
        Dictionary<string, UnitTestDefinition> definitions = new(StringComparer.OrdinalIgnoreCase);
        XElement? defsElement = root.Element(ns + "TestDefinitions");
        if (defsElement is null)
        {
            return definitions;
        }

        foreach (XElement unitTest in defsElement.Elements(ns + "UnitTest"))
        {
            string id = unitTest.Attribute("id")?.Value?.Trim() ?? string.Empty;
            if (string.IsNullOrEmpty(id))
            {
                continue;
            }

            string name = unitTest.Attribute("name")?.Value?.Trim() ?? string.Empty;
            string storage = unitTest.Attribute("storage")?.Value?.Trim() ?? string.Empty;
            XElement? testMethod = unitTest.Element(ns + "TestMethod");
            string className = NormalizeClassName(testMethod?.Attribute("className")?.Value);
            string methodName = testMethod?.Attribute("name")?.Value?.Trim() ?? string.Empty;

            if (string.IsNullOrEmpty(storage))
            {
                storage = testMethod?.Attribute("codeBase")?.Value?.Trim() ?? string.Empty;
            }

            definitions[id] = new UnitTestDefinition(id, name, storage, className, methodName);
        }

        return definitions;
    }

    private static void CollectLeafResults(
        XElement resultEl,
        XNamespace ns,
        IReadOnlyDictionary<string, UnitTestDefinition> definitions,
        string? inheritedTestId,
        string culture,
        List<ParsedTestResult> outputList)
    {
        string? testId = resultEl.Attribute("testId")?.Value?.Trim();
        if (string.IsNullOrEmpty(testId))
        {
            testId = inheritedTestId;
        }

        XElement? innerResults = resultEl.Element(ns + "InnerResults");
        if (innerResults is not null)
        {
            List<XElement> children = innerResults.Elements(ns + "UnitTestResult").ToList();
            if (children.Count > 0)
            {
                foreach (XElement child in children)
                {
                    CollectLeafResults(child, ns, definitions, testId, culture, outputList);
                }
                return;
            }
        }

        outputList.Add(ParseUnitTestResult(resultEl, ns, definitions, testId, culture));
    }

    private static ParsedTestResult ParseUnitTestResult(
        XElement resultEl,
        XNamespace ns,
        IReadOnlyDictionary<string, UnitTestDefinition> definitions,
        string? testId,
        string culture)
    {
        UnitTestDefinition? def = null;
        if (!string.IsNullOrWhiteSpace(testId))
        {
            definitions.TryGetValue(testId, out def);
        }

        string rawTestName = resultEl.Attribute("testName")?.Value?.Trim() ?? string.Empty;
        string typeName = def?.ClassName ?? string.Empty;
        string rawMethodSource = def is not null && !string.IsNullOrWhiteSpace(def.MethodName)
            ? def.MethodName
            : (!string.IsNullOrWhiteSpace(rawTestName) ? rawTestName : (def?.Name ?? string.Empty));

        string methodName = ExtractCleanMethodName(rawMethodSource, typeName);

        if (string.IsNullOrWhiteSpace(typeName))
        {
            (typeName, methodName) = SplitTypeAndMethod(rawTestName, methodName);
        }

        string displayName = !string.IsNullOrWhiteSpace(rawTestName)
            ? rawTestName
            : (def is not null && !string.IsNullOrWhiteSpace(def.Name) ? def.Name : BuildFallbackDisplayName(typeName, methodName));

        if (!string.IsNullOrWhiteSpace(typeName)
            && !displayName.StartsWith(typeName + ".", StringComparison.Ordinal))
        {
            displayName = $"{typeName}.{displayName}";
        }

        string? parameters = XunitXmlParser.ExtractParameters(displayName, typeName, methodName);
        double durationSeconds = ParseDurationSeconds(resultEl.Attribute("duration")?.Value, culture);
        TestOutcome outcome = ParseOutcome(resultEl.Attribute("outcome")?.Value);

        XElement? outputEl = resultEl.Element(ns + "Output");
        string? stdOut = outputEl?.Element(ns + "StdOut")?.Value?.Trim();
        string? stdErr = outputEl?.Element(ns + "StdErr")?.Value?.Trim();
        string? output = CombineOutputText(stdOut, stdErr);

        XElement? errorInfoEl = outputEl?.Element(ns + "ErrorInfo");
        string? errorMessage = errorInfoEl?.Element(ns + "Message")?.Value?.Trim();
        string? stackTrace = errorInfoEl?.Element(ns + "StackTrace")?.Value?.Trim();

        string? failureMessage = null;
        string? failureStack = null;
        string? exceptionType = null;
        string? expected = null;
        string? actual = null;
        string? skipReason = null;

        if (outcome == TestOutcome.Fail)
        {
            failureMessage = string.IsNullOrWhiteSpace(errorMessage) ? null : errorMessage;
            failureStack = string.IsNullOrWhiteSpace(stackTrace) ? null : stackTrace;
            exceptionType = ExtractExceptionType(failureMessage);
            (expected, actual) = XunitXmlParser.ExtractExpectedAndActual(failureMessage);
        }
        else if (outcome == TestOutcome.Skip)
        {
            skipReason = !string.IsNullOrWhiteSpace(errorMessage)
                ? errorMessage
                : output;
        }

        return new ParsedTestResult(
            UniqueId: string.IsNullOrWhiteSpace(testId) ? null : testId,
            DisplayName: displayName,
            TypeName: typeName,
            MethodName: methodName,
            Parameters: parameters,
            Outcome: outcome,
            DurationSeconds: durationSeconds,
            ExceptionType: exceptionType,
            FailureMessage: failureMessage,
            StackTrace: failureStack,
            Expected: expected,
            Actual: actual,
            SkipReason: skipReason,
            Output: output);
    }

    internal static string NormalizeClassName(string? rawClassName)
    {
        if (string.IsNullOrWhiteSpace(rawClassName))
        {
            return string.Empty;
        }

        string trimmed = rawClassName.Trim();
        int bracketDepth = 0;
        for (int i = 0; i < trimmed.Length; i++)
        {
            char c = trimmed[i];
            if (c == '[')
            {
                bracketDepth++;
            }
            else if (c == ']' && bracketDepth > 0)
            {
                bracketDepth--;
            }
            else if (c == ',' && bracketDepth == 0)
            {
                return trimmed[..i].Trim();
            }
        }

        return trimmed;
    }

    internal static string ExtractCleanMethodName(string rawMethodName, string typeName)
    {
        if (string.IsNullOrWhiteSpace(rawMethodName))
        {
            return string.Empty;
        }

        string candidate = rawMethodName.Trim();
        if (!string.IsNullOrWhiteSpace(typeName)
            && candidate.StartsWith(typeName + ".", StringComparison.Ordinal))
        {
            candidate = candidate[(typeName.Length + 1)..];
        }

        int parenIndex = FindFirstTopLevelOpenParen(candidate);
        if (parenIndex > 0)
        {
            candidate = candidate[..parenIndex].TrimEnd();
        }

        int genericIndex = candidate.IndexOf('<');
        if (genericIndex > 0)
        {
            candidate = candidate[..genericIndex].TrimEnd();
        }

        // If a runner put Class.Method inside TestMethod.name while ClassName was empty, take last segment.
        if (string.IsNullOrWhiteSpace(typeName))
        {
            int lastDot = candidate.LastIndexOf('.');
            if (lastDot >= 0 && lastDot + 1 < candidate.Length)
            {
                candidate = candidate[(lastDot + 1)..];
            }
        }

        return candidate;
    }

    private static (string TypeName, string MethodName) SplitTypeAndMethod(string rawTestName, string fallbackMethod)
    {
        if (string.IsNullOrWhiteSpace(rawTestName))
        {
            return (string.Empty, fallbackMethod);
        }

        string head = rawTestName.Trim();
        int parenIndex = FindFirstTopLevelOpenParen(head);
        if (parenIndex > 0)
        {
            head = head[..parenIndex].TrimEnd();
        }

        int genericIndex = head.IndexOf('<');
        if (genericIndex > 0)
        {
            head = head[..genericIndex].TrimEnd();
        }

        int lastDot = head.LastIndexOf('.');
        if (lastDot > 0 && lastDot + 1 < head.Length)
        {
            return (head[..lastDot], head[(lastDot + 1)..]);
        }

        return (string.Empty, string.IsNullOrWhiteSpace(fallbackMethod) ? head : fallbackMethod);
    }

    private static int FindFirstTopLevelOpenParen(string text)
    {
        bool inDoubleQuote = false;
        bool inSingleQuote = false;
        bool escaped = false;

        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (escaped)
            {
                escaped = false;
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

            if (c == '"')
            {
                inDoubleQuote = true;
            }
            else if (c == '\'')
            {
                inSingleQuote = true;
            }
            else if (c == '(')
            {
                return i;
            }
        }

        return -1;
    }

    private static string BuildFallbackDisplayName(string typeName, string methodName) =>
        string.IsNullOrWhiteSpace(typeName) ? methodName : $"{typeName}.{methodName}";

    private static TestOutcome ParseOutcome(string? raw) =>
        raw?.Trim().ToLowerInvariant() switch
        {
            "passed" or "warning" => TestOutcome.Pass,
            "failed" or "error" or "timeout" or "aborted" or "passedbutrunaborted" or "notrunnable" => TestOutcome.Fail,
            "notexecuted" or "inconclusive" or "skipped" => TestOutcome.Skip,
            _ => TestOutcome.NotRun
        };

    private static double ParseDurationSeconds(string? raw, string culture)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return 0.0;
        }

        if (TimeSpan.TryParse(raw, CultureInfo.InvariantCulture, out TimeSpan ts))
        {
            return Math.Max(0.0, ts.TotalSeconds);
        }

        if (double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out double seconds))
        {
            return Math.Max(0.0, seconds);
        }

        if (!string.IsNullOrWhiteSpace(culture) && !string.Equals(culture, "invariant", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                CultureInfo ci = CultureInfo.GetCultureInfo(culture);
                if (double.TryParse(raw, NumberStyles.Float, ci, out double cultureSeconds))
                {
                    return Math.Max(0.0, cultureSeconds);
                }
            }
            catch (CultureNotFoundException)
            {
                // Ignore unknown culture name.
            }
        }

        return 0.0;
    }

    private static double ParseRunDurationSeconds(XElement root, XNamespace ns, IReadOnlyList<ParsedTestResult> tests)
    {
        XElement? times = root.Element(ns + "Times");
        if (times is not null
            && DateTimeOffset.TryParse(times.Attribute("start")?.Value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTimeOffset start)
            && DateTimeOffset.TryParse(times.Attribute("finish")?.Value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTimeOffset finish)
            && finish >= start)
        {
            return (finish - start).TotalSeconds;
        }

        return tests.Sum(t => t.DurationSeconds);
    }

    private static string? CombineOutputText(string? stdOut, string? stdErr)
    {
        if (string.IsNullOrWhiteSpace(stdOut) && string.IsNullOrWhiteSpace(stdErr))
        {
            return null;
        }

        if (string.IsNullOrWhiteSpace(stdErr))
        {
            return stdOut;
        }

        if (string.IsNullOrWhiteSpace(stdOut))
        {
            return stdErr;
        }

        return $"{stdOut}{Environment.NewLine}{stdErr}";
    }

    private static string? ExtractExceptionType(string? failureMessage)
    {
        if (string.IsNullOrWhiteSpace(failureMessage))
        {
            return null;
        }

        string firstLine = failureMessage.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.Trim() ?? string.Empty;
        int sepIdx = firstLine.IndexOf(" : ", StringComparison.Ordinal);
        if (sepIdx > 0)
        {
            string prefix = firstLine[..sepIdx].Trim();
            if (!prefix.Contains(' ') && prefix.Contains('.'))
            {
                return prefix;
            }
        }

        return null;
    }

    private static int ParseInt(string? raw) =>
        int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value) ? value : 0;
}
