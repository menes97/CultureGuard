using System.Text;
using CultureGuard.Cli;
using CultureGuard.Core;
using CultureGuard.Models;
using CultureGuard.Reporting;

namespace CultureGuard;

public static class Program
{
    public static async Task<int> Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        return await RunAsync(args, Console.Out, Console.Error, new ProcessRunner());
    }

    public static async Task<int> RunAsync(
        string[] args,
        TextWriter stdout,
        TextWriter stderr,
        IProcessRunner processRunner,
        CancellationToken cancellationToken = default)
    {
        CliOptions options;
        try
        {
            options = CliParser.Parse(args);
        }
        catch (CultureGuardException ex)
        {
            await WriteErrorAsync(stderr, ex);
            return 2;
        }

        if (options.ShowVersion)
        {
            await stdout.WriteLineAsync($"CultureGuard {CliParser.ToolVersion}");
            return 0;
        }

        if (options.ShowHelp)
        {
            await stdout.WriteLineAsync(CliParser.GetHelpText(options.Language));
            return 0;
        }

        try
        {
            CultureGuardOrchestrator orchestrator = new(processRunner);
            CultureGuardReport report = await orchestrator.ExecuteAsync(options, cancellationToken);

            bool jsonToStdout = string.Equals(options.JsonOutputPath, "-", StringComparison.Ordinal);
            if (jsonToStdout)
            {
                await stdout.WriteLineAsync(JsonReportWriter.Serialize(report));
            }
            else
            {
                TerminalReportWriter.Write(report, stdout, options.Verbose, options.Language);
                if (!string.IsNullOrWhiteSpace(options.JsonOutputPath))
                {
                    JsonReportWriter.WriteToFile(report, options.JsonOutputPath);
                    await stdout.WriteLineAsync(CliMessages.JsonReportWritten(options.Language, Path.GetFullPath(options.JsonOutputPath)));
                }
            }

            // AmbiguousMatch entries have zero Fail outcomes and must not cause a non-zero exit code.
            bool hasFindings = report.Summary.CultureDependent > 0
                || report.Summary.AlwaysFailing > 0
                || report.Summary.InconsistentOnRerun > 0;

            return hasFindings ? 1 : 0;
        }
        catch (CultureGuardException ex)
        {
            await WriteErrorAsync(stderr, ex);
            return 2;
        }
        catch (Exception ex)
        {
            await stderr.WriteLineAsync($"[CultureGuard:UnexpectedError] {CliMessages.UnexpectedError(options.Language, ex.Message)}");
            return 2;
        }
    }

    private static async Task WriteErrorAsync(TextWriter stderr, CultureGuardException ex)
    {
        await stderr.WriteLineAsync($"[CultureGuard:{ex.Code}] {ex.Message}");
        if (!string.IsNullOrWhiteSpace(ex.Details))
        {
            await stderr.WriteLineAsync(ex.Details);
        }
    }
}
