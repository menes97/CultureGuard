using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using CultureGuard.Cli;
using CultureGuard.Models;

namespace CultureGuard.Core;

public static class XunitXmlParser
{
    public static ParsedAssemblyReport ParseFile(string xmlPath, string culture, CliLanguage language = CliLanguage.En)
    {
        if (!File.Exists(xmlPath))
        {
            throw new CultureGuardException(
                CultureGuardErrorCode.MissingReport,
                CliMessages.ReportFileNotCreated(language, "xUnit XML", culture, xmlPath));
        }

        string xmlContent;
        try
        {
            xmlContent = File.ReadAllText(xmlPath);
        }
        catch (IOException ex)
        {
            throw new CultureGuardException(
                CultureGuardErrorCode.MissingReport,
                CliMessages.ReportFileReadError(language, "xUnit XML", culture, xmlPath),
                ex.Message,
                ex);
        }

        if (string.IsNullOrWhiteSpace(xmlContent))
        {
            throw new CultureGuardException(
                CultureGuardErrorCode.MissingReport,
                CliMessages.ReportFileEmpty(language, "xUnit XML", culture, xmlPath));
        }

        return ParseContent(xmlContent, culture, language);
    }

    public static ParsedAssemblyReport ParseContent(string xmlContent, string culture, CliLanguage language = CliLanguage.En)
    {
        XDocument doc;
        try
        {
            doc = XDocument.Parse(xmlContent);
        }
        catch (XmlException ex)
        {
            throw new CultureGuardException(
                CultureGuardErrorCode.MissingReport,
                CliMessages.ReportInvalidXml(language, "xUnit XML", culture),
                ex.Message,
                ex);
        }

        XElement? root = doc.Root;
        if (root is null || !string.Equals(root.Name.LocalName, "assemblies", StringComparison.OrdinalIgnoreCase))
        {
            throw new CultureGuardException(
                CultureGuardErrorCode.MissingReport,
                CliMessages.ReportMissingElement(language, "xUnit XML", culture, "assemblies"));
        }

        XElement? assembly = root.Elements("assembly").FirstOrDefault();
        if (assembly is null)
        {
            throw new CultureGuardException(
                CultureGuardErrorCode.MissingReport,
                CliMessages.ReportMissingElement(language, "xUnit XML", culture, "assembly"));
        }

        string assemblyName = assembly.Attribute("name")?.Value ?? string.Empty;
        int total = ParseInt(assembly.Attribute("total")?.Value);
        int passed = ParseInt(assembly.Attribute("passed")?.Value);
        int failed = ParseInt(assembly.Attribute("failed")?.Value);
        int skipped = ParseInt(assembly.Attribute("skipped")?.Value);
        int errors = ParseInt(assembly.Attribute("errors")?.Value);
        double time = ParseDouble(assembly.Attribute("time")?.Value, culture);

        List<string> assemblyErrors = [];
        XElement? errorsElement = assembly.Element("errors");
        if (errorsElement is not null)
        {
            foreach (XElement errorEl in errorsElement.Elements("error"))
            {
                string errName = errorEl.Attribute("name")?.Value ?? "AssemblyError";
                string errType = errorEl.Attribute("type")?.Value ?? "error";
                string errMsg = errorEl.Element("failure")?.Element("message")?.Value?.Trim()
                    ?? errorEl.Value.Trim();
                assemblyErrors.Add($"[{errType}] {errName}: {errMsg}");
            }
        }

        List<ParsedTestResult> tests = [];
        foreach (XElement collection in assembly.Elements("collection"))
        {
            foreach (XElement testEl in collection.Elements("test"))
            {
                tests.Add(ParseTestElement(testEl, culture));
            }
        }

        if (total == 0 && tests.Count > 0)
        {
            total = tests.Count;
        }

        return new ParsedAssemblyReport(
            AssemblyName: assemblyName,
            Total: total,
            Passed: passed,
            Failed: failed,
            Skipped: skipped,
            Errors: Math.Max(errors, assemblyErrors.Count),
            TimeSeconds: time,
            AssemblyErrors: assemblyErrors,
            Tests: tests);
    }

    private static ParsedTestResult ParseTestElement(XElement testEl, string culture)
    {
        string? uniqueId = testEl.Attribute("id")?.Value?.Trim();
        if (string.IsNullOrEmpty(uniqueId))
        {
            uniqueId = null;
        }

        string displayName = testEl.Attribute("name")?.Value ?? string.Empty;
        string typeName = testEl.Attribute("type")?.Value ?? string.Empty;
        string methodName = testEl.Attribute("method")?.Value ?? string.Empty;
        double duration = ParseDouble(testEl.Attribute("time")?.Value, culture);
        TestOutcome outcome = ParseOutcome(testEl.Attribute("result")?.Value);

        string? parameters = ExtractParameters(displayName, typeName, methodName);

        XElement? failureEl = testEl.Element("failure");
        string? exceptionType = failureEl?.Attribute("exception-type")?.Value?.Trim();
        string? failureMessage = failureEl?.Element("message")?.Value?.Trim();
        string? stackTrace = failureEl?.Element("stack-trace")?.Value?.Trim();
        (string? expected, string? actual) = ExtractExpectedAndActual(failureMessage);

        string? skipReason = testEl.Element("reason")?.Value?.Trim();
        string? output = testEl.Element("output")?.Value?.Trim();
        if (string.IsNullOrEmpty(output))
        {
            output = null;
        }

        return new ParsedTestResult(
            UniqueId: uniqueId,
            DisplayName: displayName,
            TypeName: typeName,
            MethodName: methodName,
            Parameters: parameters,
            Outcome: outcome,
            DurationSeconds: duration,
            ExceptionType: exceptionType,
            FailureMessage: failureMessage,
            StackTrace: stackTrace,
            Expected: expected,
            Actual: actual,
            SkipReason: skipReason,
            Output: output);
    }

    internal static string? ExtractParameters(string displayName, string typeName, string methodName)
    {
        if (string.IsNullOrWhiteSpace(displayName))
        {
            return null;
        }

        string fqn = string.IsNullOrWhiteSpace(typeName) ? methodName : $"{typeName}.{methodName}";
        if (!string.IsNullOrEmpty(fqn) && displayName.StartsWith(fqn, StringComparison.Ordinal))
        {
            string suffix = displayName[fqn.Length..].Trim();
            if (suffix.StartsWith('(') && suffix.EndsWith(')'))
            {
                return suffix;
            }
        }

        if (!displayName.EndsWith(')'))
        {
            return null;
        }

        int depth = 0;
        int lastTopLevelOpen = -1;
        bool inDoubleQuote = false;
        bool inEscapedDoubleQuote = false;
        bool inSingleQuote = false;
        bool escaped = false;

        for (int i = 0; i < displayName.Length; i++)
        {
            char c = displayName[i];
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
                    while (i + bsCount < displayName.Length && displayName[i + bsCount] == '\\')
                    {
                        bsCount++;
                    }

                    if (i + bsCount < displayName.Length && displayName[i + bsCount] == '"')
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

            if (c == '\\' && i + 1 < displayName.Length && displayName[i + 1] == '"')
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
            else if (c == '(')
            {
                if (depth == 0)
                {
                    lastTopLevelOpen = i;
                }
                depth++;
            }
            else if (c == ')')
            {
                if (depth > 0)
                {
                    depth--;
                    if (depth == 0 && i == displayName.Length - 1 && lastTopLevelOpen >= 0)
                    {
                        return displayName[lastTopLevelOpen..];
                    }
                }
            }
        }

        return null;
    }

    internal static (string? Expected, string? Actual) ExtractExpectedAndActual(string? failureMessage)
    {
        if (string.IsNullOrWhiteSpace(failureMessage))
        {
            return (null, null);
        }

        string? expected = null;
        string? actual = null;

        string[] lines = failureMessage.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
        foreach (string rawLine in lines)
        {
            string trimmed = rawLine.Trim();
            if (expected is null && trimmed.StartsWith("Expected:", StringComparison.OrdinalIgnoreCase))
            {
                string rest = trimmed["Expected:".Length..].Trim();
                if (!TryExtractInlineMsTestExpectedActual(trimmed, out expected, out actual))
                {
                    expected = rest;
                }
            }
            else if (actual is null && trimmed.StartsWith("Actual:", StringComparison.OrdinalIgnoreCase))
            {
                actual = trimmed["Actual:".Length..].Trim();
            }
            else if (actual is null && trimmed.StartsWith("But was:", StringComparison.OrdinalIgnoreCase))
            {
                actual = trimmed["But was:".Length..].Trim();
            }
            else if (actual is null && trimmed.StartsWith("Received:", StringComparison.OrdinalIgnoreCase))
            {
                actual = trimmed["Received:".Length..].Trim();
            }
            else if (actual is null && trimmed.StartsWith("But found:", StringComparison.OrdinalIgnoreCase))
            {
                actual = trimmed["But found:".Length..].Trim();
            }
            else if (expected is null && actual is null && TryExtractInlineMsTestExpectedActual(trimmed, out string? msExpected, out string? msActual))
            {
                expected = msExpected;
                actual = msActual;
            }
        }

        return (expected, actual);
    }

    private static bool TryExtractInlineMsTestExpectedActual(string line, out string? expected, out string? actual)
    {
        expected = null;
        actual = null;

        int expIdx = line.IndexOf("Expected:<", StringComparison.OrdinalIgnoreCase);
        if (expIdx < 0)
        {
            return false;
        }

        int expValueStart = expIdx + "Expected:<".Length;
        int actMarker = line.IndexOf(">. Actual:<", expValueStart, StringComparison.OrdinalIgnoreCase);
        if (actMarker < 0)
        {
            actMarker = line.IndexOf(">, Actual:<", expValueStart, StringComparison.OrdinalIgnoreCase);
        }

        if (actMarker < 0)
        {
            return false;
        }

        int actValueStart = actMarker + ">. Actual:<".Length;
        int actValueEnd = line.IndexOf('>', actValueStart);
        if (actValueEnd < actValueStart)
        {
            return false;
        }

        expected = line[expValueStart..actMarker];
        actual = line[actValueStart..actValueEnd];
        return true;
    }

    private static TestOutcome ParseOutcome(string? raw) =>
        raw?.Trim().ToLowerInvariant() switch
        {
            "pass" => TestOutcome.Pass,
            "fail" => TestOutcome.Fail,
            "skip" => TestOutcome.Skip,
            _ => TestOutcome.NotRun
        };

    private static int ParseInt(string? raw) =>
        int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value) ? value : 0;

    private static double ParseDouble(string? raw, string? culture)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return 0.0;
        }

        if (double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out double invariantValue))
        {
            return invariantValue;
        }

        if (!string.IsNullOrWhiteSpace(culture) && !string.Equals(culture, "invariant", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                CultureInfo ci = CultureInfo.GetCultureInfo(culture);
                if (double.TryParse(raw, NumberStyles.Float, ci, out double cultureValue))
                {
                    return cultureValue;
                }
            }
            catch (CultureNotFoundException)
            {
                // Ignore unknown culture name when parsing report duration.
            }
        }

        return 0.0;
    }
}
