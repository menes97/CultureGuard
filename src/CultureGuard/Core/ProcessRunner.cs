using System.Diagnostics;
using System.Text;
using CultureGuard.Cli;
using CultureGuard.Models;

namespace CultureGuard.Core;

public sealed record ProcessRunRequest(
    string FileName,
    IReadOnlyList<string> Arguments,
    string WorkingDirectory,
    TimeSpan Timeout,
    IReadOnlyDictionary<string, string?>? EnvironmentVariables = null,
    CliLanguage Language = CliLanguage.En);

public sealed record ProcessRunResult(
    string CommandLine,
    int ExitCode,
    string StandardOutput,
    string StandardError,
    double ElapsedSeconds);

public interface IProcessRunner
{
    Task<ProcessRunResult> RunAsync(ProcessRunRequest request, CancellationToken cancellationToken = default);
}

public sealed class ProcessRunner : IProcessRunner
{
    public async Task<ProcessRunResult> RunAsync(ProcessRunRequest request, CancellationToken cancellationToken = default)
    {
        string commandLine = FormatCommandLine(request.FileName, request.Arguments);

        ProcessStartInfo startInfo = new()
        {
            FileName = request.FileName,
            WorkingDirectory = request.WorkingDirectory,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };

        foreach (string arg in request.Arguments)
        {
            startInfo.ArgumentList.Add(arg);
        }

        if (request.EnvironmentVariables is not null)
        {
            foreach ((string key, string? value) in request.EnvironmentVariables)
            {
                if (value is null)
                {
                    startInfo.Environment.Remove(key);
                }
                else
                {
                    startInfo.Environment[key] = value;
                }
            }
        }

        using Process process = new() { StartInfo = startInfo };
        Stopwatch stopwatch = Stopwatch.StartNew();

        try
        {
            if (!process.Start())
            {
                throw new CultureGuardException(
                    CultureGuardErrorCode.RunnerError,
                    CliMessages.FailedToStartProcess(request.Language, commandLine));
            }
        }
        catch (Exception ex) when (ex is not CultureGuardException)
        {
            throw new CultureGuardException(
                CultureGuardErrorCode.RunnerError,
                CliMessages.ErrorStartingProcess(request.Language, commandLine),
                ex.Message,
                ex);
        }

        Task<string> stdoutTask = process.StandardOutput.ReadToEndAsync(cancellationToken);
        Task<string> stderrTask = process.StandardError.ReadToEndAsync(cancellationToken);

        using CancellationTokenSource timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(request.Timeout);

        try
        {
            await process.WaitForExitAsync(timeoutCts.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            TryKill(process);
            throw new CultureGuardException(
                CultureGuardErrorCode.RunnerError,
                CliMessages.ProcessTimedOut(request.Language, request.Timeout.TotalSeconds, commandLine));
        }

        stopwatch.Stop();
        string stdout = await stdoutTask;
        string stderr = await stderrTask;

        return new ProcessRunResult(
            CommandLine: commandLine,
            ExitCode: process.ExitCode,
            StandardOutput: stdout,
            StandardError: stderr,
            ElapsedSeconds: stopwatch.Elapsed.TotalSeconds);
    }

    public static string FormatCommandLine(string fileName, IReadOnlyList<string> arguments)
    {
        StringBuilder sb = new();
        sb.Append(QuoteIfNeeded(fileName));
        foreach (string arg in arguments)
        {
            sb.Append(' ');
            sb.Append(QuoteIfNeeded(arg));
        }
        return sb.ToString();
    }

    public static string QuoteIfNeeded(string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return "\"\"";
        }

        if (!value.Any(c => char.IsWhiteSpace(c) || c == '"'))
        {
            return value;
        }

        return "\"" + value.Replace("\"", "\\\"") + "\"";
    }

    private static void TryKill(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
        catch
        {
            // Best-effort process cleanup on timeout.
        }
    }
}
