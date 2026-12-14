using System.Globalization;
using CultureGuard.Models;

namespace CultureGuard.Reporting;

public static class TerminalReportWriter
{
    public static void Write(CultureGuardReport report, TextWriter writer, bool verbose = false)
    {
        writer.WriteLine("======================================================================");
        writer.WriteLine($"CultureGuard v{report.ToolVersion} — Çoklu Kültür Test Raporu");
        writer.WriteLine("======================================================================");
        writer.WriteLine($"Proje       : {report.ProjectPath}");
        writer.WriteLine($"Çalıştırıcı : {FormatRunnerLabel(report.RunnerKind, report.FrameworkKind)}");
        writer.WriteLine($"Framework   : {report.TargetFramework} ({report.Configuration})");
        writer.WriteLine($"Kültürler   : {string.Join(", ", report.Cultures)}");
        writer.WriteLine($"2. Tur Teyit: {(report.RerunEnabled ? "Etkin" : "Kapalı (--no-rerun)")}");
        writer.WriteLine();

        writer.WriteLine("Özet");
        writer.WriteLine("----------------------------------------------------------------------");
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
        writer.WriteLine();

        writer.WriteLine("Kültür Koşuları");
        writer.WriteLine("----------------------------------------------------------------------");
        foreach (CultureRunSummary run in report.CultureRuns)
        {
            writer.WriteLine(
                $"  [Tur {run.PassNumber}] {run.Culture,-10} | Toplam: {run.Total,3} | Geçen: {run.Passed,3} | Kırılan: {run.Failed,3} | Atlanan: {run.Skipped,3} | Çıkış: {run.ExitCode} | Süre: {run.ElapsedSeconds.ToString("0.00", CultureInfo.InvariantCulture)}s");
            if (verbose)
            {
                writer.WriteLine($"           Komut: {run.CommandLine}");
            }
        }
        writer.WriteLine();

        WriteCultureDependentSection(report, writer);
        WriteInconsistentSection(report, writer);
        WriteAlwaysFailingSection(report, writer);
        WriteAmbiguousMatchSection(report, writer);
        WriteSkippedSection(report, writer);

        if (verbose)
        {
            WritePassedEverywhereSection(report, writer);
        }
    }

    private static void WriteCultureDependentSection(CultureGuardReport report, TextWriter writer)
    {
        List<TestComparisonResult> items = report.Tests
            .Where(t => t.Category == TestCategory.CultureDependent)
            .ToList();

        writer.WriteLine($"[1] Yalnız Bazı Kültürlerde Kırılanlar ({items.Count})");
        writer.WriteLine("----------------------------------------------------------------------");
        if (items.Count == 0)
        {
            writer.WriteLine("  Yok.");
            writer.WriteLine();
            return;
        }

        foreach (TestComparisonResult test in items)
        {
            writer.WriteLine($"  * {test.DisplayName}");
            if (!string.IsNullOrEmpty(test.TestId))
            {
                writer.WriteLine($"    Kimlik     : {test.TestId}");
            }
            if (!string.IsNullOrEmpty(test.Parameters))
            {
                writer.WriteLine($"    Parametre  : {test.Parameters}");
            }
            writer.WriteLine($"    Geçenler   : {FormatCultureList(test.PassingCultures)}");
            writer.WriteLine($"    Kırılanlar : {FormatCultureList(test.FailingCultures)}");
            if (test.SkippedCultures.Count > 0)
            {
                writer.WriteLine($"    Atlananlar : {FormatCultureList(test.SkippedCultures)}");
            }

            if (test.NotRunCultures.Count > 0)
            {
                writer.WriteLine($"    Eksik      : {FormatCultureList(test.NotRunCultures)}");
            }

            foreach (string culture in test.FailingCultures)
            {
                if (test.ResultsByCulture.TryGetValue(culture, out CultureTestOutcome? outcome))
                {
                    WriteFailureDetails(writer, culture, outcome);
                }
            }

            WriteRerunCommands(writer, test.RerunCommands);
            writer.WriteLine();
        }
    }

    private static void WriteInconsistentSection(CultureGuardReport report, TextWriter writer)
    {
        List<TestComparisonResult> items = report.Tests
            .Where(t => t.Category == TestCategory.InconsistentOnRerun)
            .ToList();

        writer.WriteLine($"[2] İkinci Çalıştırmada Tutarsız Olanlar ({items.Count})");
        writer.WriteLine("----------------------------------------------------------------------");
        if (items.Count == 0)
        {
            writer.WriteLine("  Yok.");
            writer.WriteLine();
            return;
        }

        foreach (TestComparisonResult test in items)
        {
            writer.WriteLine($"  * {test.DisplayName}");
            if (!string.IsNullOrEmpty(test.TestId))
            {
                writer.WriteLine($"    Kimlik     : {test.TestId}");
            }
            if (!string.IsNullOrEmpty(test.Parameters))
            {
                writer.WriteLine($"    Parametre  : {test.Parameters}");
            }
            writer.WriteLine($"    Tutarsız   : {FormatCultureList(test.InconsistentCultures)}");

            foreach (string culture in report.Cultures)
            {
                if (test.ResultsByCulture.TryGetValue(culture, out CultureTestOutcome? outcome))
                {
                    string p2Text = outcome.Pass2Outcome.HasValue ? outcome.Pass2Outcome.Value.ToString() : "-";
                    string mark = outcome.Pass2Outcome.HasValue && outcome.Pass2Outcome.Value != outcome.Pass1Outcome
                        ? "  <-- TUTARSIZ"
                        : string.Empty;
                    writer.WriteLine($"    [{culture}] Tur 1: {outcome.Pass1Outcome} -> Tur 2: {p2Text}{mark}");
                    if (outcome.Pass1Outcome == TestOutcome.Fail)
                    {
                        WriteFailureDetails(writer, culture, outcome);
                    }
                }
            }

            WriteRerunCommands(writer, test.RerunCommands);
            writer.WriteLine();
        }
    }

    private static void WriteAlwaysFailingSection(CultureGuardReport report, TextWriter writer)
    {
        List<TestComparisonResult> items = report.Tests
            .Where(t => t.Category == TestCategory.AlwaysFailing)
            .ToList();

        writer.WriteLine($"[3] Her Yerde Kırılanlar ({items.Count})");
        writer.WriteLine("----------------------------------------------------------------------");
        if (items.Count == 0)
        {
            writer.WriteLine("  Yok.");
            writer.WriteLine();
            return;
        }

        foreach (TestComparisonResult test in items)
        {
            writer.WriteLine($"  * {test.DisplayName}");
            if (!string.IsNullOrEmpty(test.TestId))
            {
                writer.WriteLine($"    Kimlik     : {test.TestId}");
            }
            writer.WriteLine($"    Kırılanlar : {FormatCultureList(test.FailingCultures)}");

            string? firstCulture = test.FailingCultures.FirstOrDefault();
            if (firstCulture is not null && test.ResultsByCulture.TryGetValue(firstCulture, out CultureTestOutcome? outcome))
            {
                WriteFailureDetails(writer, firstCulture, outcome);
            }

            WriteRerunCommands(writer, test.RerunCommands);
            writer.WriteLine();
        }
    }

    private static void WriteAmbiguousMatchSection(CultureGuardReport report, TextWriter writer)
    {
        List<TestComparisonResult> items = report.Tests
            .Where(t => t.Category == TestCategory.AmbiguousMatch)
            .ToList();

        writer.WriteLine($"[4] Eşleşme Belirsiz Olanlar ({items.Count})");
        writer.WriteLine("----------------------------------------------------------------------");
        if (items.Count == 0)
        {
            writer.WriteLine("  Yok.");
            writer.WriteLine();
            return;
        }

        writer.WriteLine("  Not: Bu kayıtlarda başarısız (Fail) koşu yoktur; yalnızca bazı kültürlerde eşleşemediği (NotRun) için ayrı raporlanır ve hata çıkışı üretmez.");
        foreach (TestComparisonResult test in items)
        {
            writer.WriteLine($"  * {test.DisplayName}");
            if (!string.IsNullOrEmpty(test.Parameters))
            {
                writer.WriteLine($"    Parametre  : {test.Parameters}");
            }
            if (test.PassingCultures.Count > 0)
            {
                writer.WriteLine($"    Geçenler   : {FormatCultureList(test.PassingCultures)}");
            }
            if (test.SkippedCultures.Count > 0)
            {
                writer.WriteLine($"    Atlananlar : {FormatCultureList(test.SkippedCultures)}");
            }
            if (test.NotRunCultures.Count > 0)
            {
                writer.WriteLine($"    Eşleşmeyen : {FormatCultureList(test.NotRunCultures)}");
            }
        }
        writer.WriteLine();
    }

    private static void WriteSkippedSection(CultureGuardReport report, TextWriter writer)
    {
        List<TestComparisonResult> items = report.Tests
            .Where(t => t.Category == TestCategory.Skipped)
            .ToList();

        writer.WriteLine($"[5] Atlananlar ({items.Count})");
        writer.WriteLine("----------------------------------------------------------------------");
        if (items.Count == 0)
        {
            writer.WriteLine("  Yok.");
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
                writer.WriteLine($"    Neden      : {reason}");
            }
        }
        writer.WriteLine();
    }

    private static void WritePassedEverywhereSection(CultureGuardReport report, TextWriter writer)
    {
        List<TestComparisonResult> items = report.Tests
            .Where(t => t.Category == TestCategory.PassedEverywhere)
            .ToList();

        writer.WriteLine($"[6] Her Yerde Geçenler ({items.Count})");
        writer.WriteLine("----------------------------------------------------------------------");
        foreach (TestComparisonResult test in items)
        {
            writer.WriteLine($"  * {test.DisplayName}");
        }
        writer.WriteLine();
    }

    private static void WriteFailureDetails(TextWriter writer, string culture, CultureTestOutcome outcome)
    {
        if (!string.IsNullOrWhiteSpace(outcome.Expected) || !string.IsNullOrWhiteSpace(outcome.Actual))
        {
            writer.WriteLine($"    [{culture}] Beklenen: {outcome.Expected ?? "(yok)"} | Gerçekleşen: {outcome.Actual ?? "(yok)"}");
        }
        else if (!string.IsNullOrWhiteSpace(outcome.FailureMessage))
        {
            string firstLine = outcome.FailureMessage
                .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
                .FirstOrDefault() ?? outcome.FailureMessage;
            writer.WriteLine($"    [{culture}] Hata: {firstLine}");
        }
    }

    private static void WriteRerunCommands(TextWriter writer, IReadOnlyDictionary<string, string> rerunCommands)
    {
        foreach ((string culture, string cmd) in rerunCommands)
        {
            writer.WriteLine($"    Tekrar ({culture}): {cmd}");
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
            _ => runnerKind.ToString()
        };
}
