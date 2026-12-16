using System.Globalization;
using CultureGuard.Cli;
using CultureGuard.Models;

namespace CultureGuard.Reporting;

public static class TerminalReportWriter
{
    public static void Write(
        CultureGuardReport report,
        TextWriter writer,
        bool verbose = false,
        CliLanguage language = CliLanguage.En)
    {
        bool tr = language == CliLanguage.Tr;

        writer.WriteLine("======================================================================");
        writer.WriteLine(tr
            ? $"CultureGuard v{report.ToolVersion} — Çoklu Kültür Test Raporu"
            : $"CultureGuard v{report.ToolVersion} — Multi-Culture Test Report");
        writer.WriteLine("======================================================================");
        writer.WriteLine(tr
            ? $"Proje       : {report.ProjectPath}"
            : $"Project     : {report.ProjectPath}");
        writer.WriteLine(tr
            ? $"Çalıştırıcı : {FormatRunnerLabel(report.RunnerKind, report.FrameworkKind)}"
            : $"Runner      : {FormatRunnerLabel(report.RunnerKind, report.FrameworkKind)}");
        writer.WriteLine($"Framework   : {report.TargetFramework} ({report.Configuration})");
        writer.WriteLine(tr
            ? $"Kültürler   : {string.Join(", ", report.Cultures)}"
            : $"Cultures    : {string.Join(", ", report.Cultures)}");
        writer.WriteLine(tr
            ? $"2. Tur Teyit: {(report.RerunEnabled ? "Etkin" : "Kapalı (--no-rerun)")}"
            : $"Pass 2 Rerun: {(report.RerunEnabled ? "Enabled" : "Disabled (--no-rerun)")}");
        writer.WriteLine();

        writer.WriteLine(tr ? "Özet" : "Summary");
        writer.WriteLine("----------------------------------------------------------------------");
        if (tr)
        {
            writer.WriteLine($"  Toplam test                   : {report.Summary.TotalTests}");
            writer.WriteLine($"  Her yerde geçen               : {report.Summary.PassedEverywhere}");
            writer.WriteLine($"  Yalnız bazı kültürlerde kırılan: {report.Summary.CultureDependent}");
            writer.WriteLine($"  İkinci çalıştırmada tutarsız  : {report.Summary.InconsistentOnRerun}");
            writer.WriteLine($"  Her yerde kırılan             : {report.Summary.AlwaysFailing}");
            writer.WriteLine($"  Eşleşme belirsiz (hata değil) : {report.Summary.AmbiguousMatch}");
            writer.WriteLine($"  Atlanan                       : {report.Summary.Skipped}");
            if (report.Summary.ComparisonEntries != report.Summary.TotalTests)
            {
                writer.WriteLine($"  Karşılaştırma kaydı           : {report.Summary.ComparisonEntries} (kısmi eşleşmeler nedeniyle)");
            }
        }
        else
        {
            writer.WriteLine($"  Total tests                     : {report.Summary.TotalTests}");
            writer.WriteLine($"  Passed everywhere               : {report.Summary.PassedEverywhere}");
            writer.WriteLine($"  Failed in specific cultures     : {report.Summary.CultureDependent}");
            writer.WriteLine($"  Inconsistent on rerun           : {report.Summary.InconsistentOnRerun}");
            writer.WriteLine($"  Failed everywhere               : {report.Summary.AlwaysFailing}");
            writer.WriteLine($"  Ambiguous match (not an error)  : {report.Summary.AmbiguousMatch}");
            writer.WriteLine($"  Skipped                         : {report.Summary.Skipped}");
            if (report.Summary.ComparisonEntries != report.Summary.TotalTests)
            {
                writer.WriteLine($"  Comparison entries              : {report.Summary.ComparisonEntries} (due to partial matches)");
            }
        }
        writer.WriteLine();

        writer.WriteLine(tr ? "Kültür Koşuları" : "Culture Runs");
        writer.WriteLine("----------------------------------------------------------------------");
        foreach (CultureRunSummary run in report.CultureRuns)
        {
            string elapsed = run.ElapsedSeconds.ToString("0.00", CultureInfo.InvariantCulture);
            writer.WriteLine(tr
                ? $"  [Tur {run.PassNumber}] {run.Culture,-10} | Toplam: {run.Total,3} | Geçen: {run.Passed,3} | Kırılan: {run.Failed,3} | Atlanan: {run.Skipped,3} | Çıkış: {run.ExitCode} | Süre: {elapsed}s"
                : $"  [Pass {run.PassNumber}] {run.Culture,-10} | Total: {run.Total,3} | Passed: {run.Passed,3} | Failed: {run.Failed,3} | Skipped: {run.Skipped,3} | Exit: {run.ExitCode} | Time: {elapsed}s");
            if (verbose)
            {
                writer.WriteLine(tr
                    ? $"           Komut: {run.CommandLine}"
                    : $"           Command: {run.CommandLine}");
            }
        }
        writer.WriteLine();

        WriteCultureDependentSection(report, writer, tr);
        WriteInconsistentSection(report, writer, tr);
        WriteAlwaysFailingSection(report, writer, tr);
        WriteAmbiguousMatchSection(report, writer, tr);
        WriteSkippedSection(report, writer, tr);

        if (verbose)
        {
            WritePassedEverywhereSection(report, writer, tr);
        }
    }

    private static void WriteCultureDependentSection(CultureGuardReport report, TextWriter writer, bool tr)
    {
        List<TestComparisonResult> items = report.Tests
            .Where(t => t.Category == TestCategory.CultureDependent)
            .ToList();

        writer.WriteLine(tr
            ? $"[1] Yalnız Bazı Kültürlerde Kırılanlar ({items.Count})"
            : $"[1] Failed in Specific Cultures ({items.Count})");
        writer.WriteLine("----------------------------------------------------------------------");
        if (items.Count == 0)
        {
            writer.WriteLine(tr ? "  Yok." : "  None.");
            writer.WriteLine();
            return;
        }

        foreach (TestComparisonResult test in items)
        {
            writer.WriteLine($"  * {test.DisplayName}");
            if (!string.IsNullOrEmpty(test.TestId))
            {
                writer.WriteLine(tr
                    ? $"    Kimlik     : {test.TestId}"
                    : $"    ID         : {test.TestId}");
            }
            if (!string.IsNullOrEmpty(test.Parameters))
            {
                writer.WriteLine(tr
                    ? $"    Parametre  : {test.Parameters}"
                    : $"    Parameters : {test.Parameters}");
            }
            writer.WriteLine(tr
                ? $"    Geçenler   : {FormatCultureList(test.PassingCultures)}"
                : $"    Passed     : {FormatCultureList(test.PassingCultures)}");
            writer.WriteLine(tr
                ? $"    Kırılanlar : {FormatCultureList(test.FailingCultures)}"
                : $"    Failed     : {FormatCultureList(test.FailingCultures)}");
            if (test.SkippedCultures.Count > 0)
            {
                writer.WriteLine(tr
                    ? $"    Atlananlar : {FormatCultureList(test.SkippedCultures)}"
                    : $"    Skipped    : {FormatCultureList(test.SkippedCultures)}");
            }

            if (test.NotRunCultures.Count > 0)
            {
                writer.WriteLine(tr
                    ? $"    Eksik      : {FormatCultureList(test.NotRunCultures)}"
                    : $"    Missing    : {FormatCultureList(test.NotRunCultures)}");
            }

            foreach (string culture in test.FailingCultures)
            {
                if (test.ResultsByCulture.TryGetValue(culture, out CultureTestOutcome? outcome))
                {
                    WriteFailureDetails(writer, culture, outcome, tr);
                }
            }

            WriteRerunCommands(writer, test.RerunCommands, tr);
            writer.WriteLine();
        }
    }

    private static void WriteInconsistentSection(CultureGuardReport report, TextWriter writer, bool tr)
    {
        List<TestComparisonResult> items = report.Tests
            .Where(t => t.Category == TestCategory.InconsistentOnRerun)
            .ToList();

        writer.WriteLine(tr
            ? $"[2] İkinci Çalıştırmada Tutarsız Olanlar ({items.Count})"
            : $"[2] Inconsistent on Rerun ({items.Count})");
        writer.WriteLine("----------------------------------------------------------------------");
        if (items.Count == 0)
        {
            writer.WriteLine(tr ? "  Yok." : "  None.");
            writer.WriteLine();
            return;
        }

        foreach (TestComparisonResult test in items)
        {
            writer.WriteLine($"  * {test.DisplayName}");
            if (!string.IsNullOrEmpty(test.TestId))
            {
                writer.WriteLine(tr
                    ? $"    Kimlik     : {test.TestId}"
                    : $"    ID         : {test.TestId}");
            }
            if (!string.IsNullOrEmpty(test.Parameters))
            {
                writer.WriteLine(tr
                    ? $"    Parametre  : {test.Parameters}"
                    : $"    Parameters : {test.Parameters}");
            }
            writer.WriteLine(tr
                ? $"    Tutarsız   : {FormatCultureList(test.InconsistentCultures)}"
                : $"    Inconsistent: {FormatCultureList(test.InconsistentCultures)}");

            foreach (string culture in report.Cultures)
            {
                if (test.ResultsByCulture.TryGetValue(culture, out CultureTestOutcome? outcome))
                {
                    string p2Text = outcome.Pass2Outcome.HasValue ? outcome.Pass2Outcome.Value.ToString() : "-";
                    string mark = outcome.Pass2Outcome.HasValue && outcome.Pass2Outcome.Value != outcome.Pass1Outcome
                        ? (tr ? "  <-- TUTARSIZ" : "  <-- INCONSISTENT")
                        : string.Empty;
                    writer.WriteLine(tr
                        ? $"    [{culture}] Tur 1: {outcome.Pass1Outcome} -> Tur 2: {p2Text}{mark}"
                        : $"    [{culture}] Pass 1: {outcome.Pass1Outcome} -> Pass 2: {p2Text}{mark}");
                    if (outcome.Pass1Outcome == TestOutcome.Fail)
                    {
                        WriteFailureDetails(writer, culture, outcome, tr);
                    }
                }
            }

            WriteRerunCommands(writer, test.RerunCommands, tr);
            writer.WriteLine();
        }
    }

    private static void WriteAlwaysFailingSection(CultureGuardReport report, TextWriter writer, bool tr)
    {
        List<TestComparisonResult> items = report.Tests
            .Where(t => t.Category == TestCategory.AlwaysFailing)
            .ToList();

        writer.WriteLine(tr
            ? $"[3] Her Yerde Kırılanlar ({items.Count})"
            : $"[3] Failed Everywhere ({items.Count})");
        writer.WriteLine("----------------------------------------------------------------------");
        if (items.Count == 0)
        {
            writer.WriteLine(tr ? "  Yok." : "  None.");
            writer.WriteLine();
            return;
        }

        foreach (TestComparisonResult test in items)
        {
            writer.WriteLine($"  * {test.DisplayName}");
            if (!string.IsNullOrEmpty(test.TestId))
            {
                writer.WriteLine(tr
                    ? $"    Kimlik     : {test.TestId}"
                    : $"    ID         : {test.TestId}");
            }
            writer.WriteLine(tr
                ? $"    Kırılanlar : {FormatCultureList(test.FailingCultures)}"
                : $"    Failed     : {FormatCultureList(test.FailingCultures)}");

            string? firstCulture = test.FailingCultures.FirstOrDefault();
            if (firstCulture is not null && test.ResultsByCulture.TryGetValue(firstCulture, out CultureTestOutcome? outcome))
            {
                WriteFailureDetails(writer, firstCulture, outcome, tr);
            }

            WriteRerunCommands(writer, test.RerunCommands, tr);
            writer.WriteLine();
        }
    }

    private static void WriteAmbiguousMatchSection(CultureGuardReport report, TextWriter writer, bool tr)
    {
        List<TestComparisonResult> items = report.Tests
            .Where(t => t.Category == TestCategory.AmbiguousMatch)
            .ToList();

        writer.WriteLine(tr
            ? $"[4] Eşleşme Belirsiz Olanlar ({items.Count})"
            : $"[4] Ambiguous Matches ({items.Count})");
        writer.WriteLine("----------------------------------------------------------------------");
        if (items.Count == 0)
        {
            writer.WriteLine(tr ? "  Yok." : "  None.");
            writer.WriteLine();
            return;
        }

        writer.WriteLine(tr
            ? "  Not: Bu kayıtlarda başarısız (Fail) koşu yoktur; yalnızca bazı kültürlerde eşleşemediği (NotRun) için ayrı raporlanır ve hata çıkışı üretmez."
            : "  Note: These entries have zero failed runs; they are reported separately only because they could not be matched in some cultures (NotRun) and do not cause a non-zero exit code.");
        foreach (TestComparisonResult test in items)
        {
            writer.WriteLine($"  * {test.DisplayName}");
            if (!string.IsNullOrEmpty(test.Parameters))
            {
                writer.WriteLine(tr
                    ? $"    Parametre  : {test.Parameters}"
                    : $"    Parameters : {test.Parameters}");
            }
            if (test.PassingCultures.Count > 0)
            {
                writer.WriteLine(tr
                    ? $"    Geçenler   : {FormatCultureList(test.PassingCultures)}"
                    : $"    Passed     : {FormatCultureList(test.PassingCultures)}");
            }
            if (test.SkippedCultures.Count > 0)
            {
                writer.WriteLine(tr
                    ? $"    Atlananlar : {FormatCultureList(test.SkippedCultures)}"
                    : $"    Skipped    : {FormatCultureList(test.SkippedCultures)}");
            }
            if (test.NotRunCultures.Count > 0)
            {
                writer.WriteLine(tr
                    ? $"    Eşleşmeyen : {FormatCultureList(test.NotRunCultures)}"
                    : $"    Unmatched  : {FormatCultureList(test.NotRunCultures)}");
            }
        }
        writer.WriteLine();
    }

    private static void WriteSkippedSection(CultureGuardReport report, TextWriter writer, bool tr)
    {
        List<TestComparisonResult> items = report.Tests
            .Where(t => t.Category == TestCategory.Skipped)
            .ToList();

        writer.WriteLine(tr
            ? $"[5] Atlananlar ({items.Count})"
            : $"[5] Skipped ({items.Count})");
        writer.WriteLine("----------------------------------------------------------------------");
        if (items.Count == 0)
        {
            writer.WriteLine(tr ? "  Yok." : "  None.");
            writer.WriteLine();
            return;
        }

        foreach (TestComparisonResult test in items)
        {
            string? reason = test.ResultsByCulture.Values
                .Select(r => r.SkipReason)
                .FirstOrDefault(r => !string.IsNullOrWhiteSpace(r));

            writer.WriteLine($"  * {test.DisplayName}");
            if (!string.IsNullOrWhiteSpace(reason))
            {
                writer.WriteLine(tr
                    ? $"    Neden      : {reason}"
                    : $"    Reason     : {reason}");
            }
        }
        writer.WriteLine();
    }

    private static void WritePassedEverywhereSection(CultureGuardReport report, TextWriter writer, bool tr)
    {
        List<TestComparisonResult> items = report.Tests
            .Where(t => t.Category == TestCategory.PassedEverywhere)
            .ToList();

        writer.WriteLine(tr
            ? $"[6] Her Yerde Geçenler ({items.Count})"
            : $"[6] Passed Everywhere ({items.Count})");
        writer.WriteLine("----------------------------------------------------------------------");
        foreach (TestComparisonResult test in items)
        {
            writer.WriteLine($"  * {test.DisplayName}");
        }
        writer.WriteLine();
    }

    private static void WriteFailureDetails(TextWriter writer, string culture, CultureTestOutcome outcome, bool tr)
    {
        if (!string.IsNullOrWhiteSpace(outcome.Expected) || !string.IsNullOrWhiteSpace(outcome.Actual))
        {
            writer.WriteLine(tr
                ? $"    [{culture}] Beklenen: {outcome.Expected ?? "(yok)"} | Gerçekleşen: {outcome.Actual ?? "(yok)"}"
                : $"    [{culture}] Expected: {outcome.Expected ?? "(none)"} | Actual: {outcome.Actual ?? "(none)"}");
        }
        else if (!string.IsNullOrWhiteSpace(outcome.FailureMessage))
        {
            string firstLine = outcome.FailureMessage
                .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
                .FirstOrDefault() ?? outcome.FailureMessage;
            writer.WriteLine(tr
                ? $"    [{culture}] Hata: {firstLine}"
                : $"    [{culture}] Error: {firstLine}");
        }
    }

    private static void WriteRerunCommands(TextWriter writer, IReadOnlyDictionary<string, string> rerunCommands, bool tr)
    {
        foreach ((string culture, string cmd) in rerunCommands)
        {
            writer.WriteLine(tr
                ? $"    Tekrar ({culture}): {cmd}"
                : $"    Rerun ({culture}): {cmd}");
        }
    }

    private static string FormatCultureList(IReadOnlyList<string> cultures) =>
        cultures.Count == 0 ? "-" : string.Join(", ", cultures);

    private static string FormatRunnerLabel(TestRunnerKind runnerKind, TestFrameworkKind frameworkKind) =>
        runnerKind switch
        {
            TestRunnerKind.XunitV3Cli => "xUnit v3 CLI",
            TestRunnerKind.VsTest => frameworkKind switch
            {
                TestFrameworkKind.XunitV2 => "VSTest (xUnit v2)",
                TestFrameworkKind.NUnit => "VSTest (NUnit)",
                TestFrameworkKind.MSTest => "VSTest (MSTest)",
                _ => "VSTest"
            },
            TestRunnerKind.MicrosoftTestingPlatform => frameworkKind switch
            {
                TestFrameworkKind.TUnit => "Microsoft.Testing.Platform (TUnit)",
                _ => "Microsoft.Testing.Platform"
            },
            _ => runnerKind.ToString()
        };
}
