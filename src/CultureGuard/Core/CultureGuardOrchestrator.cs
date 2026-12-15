using CultureGuard.Cli;
using CultureGuard.Models;

namespace CultureGuard.Core;

public sealed class CultureGuardOrchestrator
{
    private const string TrxFileName = "results.trx";
    private const int MaxVsTestFilterMethods = 20;
    private const int MaxVsTestFilterLength = 1500;

    private readonly IProcessRunner _processRunner;
    private readonly ProjectInspector _projectInspector;
    private readonly string? _hookBaseDirectory;

    public CultureGuardOrchestrator(IProcessRunner processRunner, string? hookBaseDirectory = null)
    {
        _processRunner = processRunner;
        _projectInspector = new ProjectInspector(processRunner);
        _hookBaseDirectory = hookBaseDirectory;
    }

    public async Task<CultureGuardReport> ExecuteAsync(CliOptions options, CancellationToken cancellationToken = default)
    {
        CliLanguage language = options.Language;
        IReadOnlyList<string> cultures = CultureValidator.ValidateAndNormalize(options.Cultures, language: language);
        ProjectMetadata metadata = await _projectInspector.InspectAsync(options, cancellationToken);
        await _projectInspector.BuildAsync(metadata, options, cancellationToken);

        string? hookAssemblyPath = metadata.RunnerKind == TestRunnerKind.VsTest
            ? StartupHookSupport.ResolveHookAssemblyPath(_hookBaseDirectory, language)
            : null;

        string tempRoot = Path.Combine(
            Path.GetTempPath(),
            "cultureguard",
            Guid.NewGuid().ToString("N"));

        Directory.CreateDirectory(tempRoot);

        try
        {
            string pass1Dir = Path.Combine(tempRoot, "pass1");
            Directory.CreateDirectory(pass1Dir);

            List<CultureRunResult> pass1Runs = [];
            foreach (string culture in cultures)
            {
                CultureRunResult runResult = metadata.RunnerKind == TestRunnerKind.VsTest
                    ? await RunVsTestRequiredAsync(
                        metadata,
                        options,
                        hookAssemblyPath!,
                        culture,
                        passNumber: 1,
                        runRootDir: Path.Combine(pass1Dir, SanitizeFileName(culture)),
                        testCaseFilter: null,
                        cancellationToken: cancellationToken)
                    : await RunXunitV3ProcessAsync(
                        metadata,
                        options,
                        culture,
                        passNumber: 1,
                        xmlOutputPath: Path.Combine(pass1Dir, $"{SanitizeFileName(culture)}.xml"),
                        methodFilters: null,
                        cancellationToken: cancellationToken);

                if (runResult.Total == 0 || runResult.Tests.Count == 0)
                {
                    throw new CultureGuardException(
                        CultureGuardErrorCode.EmptyTestSuite,
                        CliMessages.EmptyTestSuite(language, culture),
                        CliMessages.CommandDetail(language, runResult.CommandLine));
                }

                pass1Runs.Add(runResult);
            }

            List<CultureRunResult> pass2Runs = [];
            if (!options.NoRerun)
            {
                IReadOnlyList<string> candidateMethods = ResultAnalyzer.FindCultureDependentCandidateMethods(pass1Runs);
                if (candidateMethods.Count > 0)
                {
                    string pass2Dir = Path.Combine(tempRoot, "pass2");
                    Directory.CreateDirectory(pass2Dir);

                    if (metadata.RunnerKind == TestRunnerKind.VsTest)
                    {
                        pass2Runs = await ExecuteVsTestPass2Async(
                            metadata,
                            options,
                            hookAssemblyPath!,
                            cultures,
                            candidateMethods,
                            pass2Dir,
                            cancellationToken);
                    }
                    else
                    {
                        foreach (string culture in cultures)
                        {
                            string xmlPath = Path.Combine(pass2Dir, $"{SanitizeFileName(culture)}.xml");
                            CultureRunResult rerunResult = await RunXunitV3ProcessAsync(
                                metadata,
                                options,
                                culture,
                                passNumber: 2,
                                xmlOutputPath: xmlPath,
                                methodFilters: candidateMethods,
                                cancellationToken: cancellationToken);

                            pass2Runs.Add(rerunResult);
                        }
                    }
                }
            }

            return ResultAnalyzer.Analyze(
                metadata,
                options,
                cultures,
                pass1Runs,
                pass2Runs);
        }
        finally
        {
            TryDeleteDirectory(tempRoot);
        }
    }

    private async Task<List<CultureRunResult>> ExecuteVsTestPass2Async(
        ProjectMetadata metadata,
        CliOptions options,
        string hookAssemblyPath,
        IReadOnlyList<string> cultures,
        IReadOnlyList<string> candidateMethods,
        string pass2Dir,
        CancellationToken cancellationToken)
    {
        string? filter = TryBuildVsTestFilter(candidateMethods);
        bool useFilter = filter is not null;
        List<CultureRunResult> pass2Runs = [];

        foreach (string culture in cultures)
        {
            string safeCulture = SanitizeFileName(culture);
            CultureRunResult? rerunResult = null;

            if (useFilter)
            {
                CultureRunResult? filtered = await TryRunVsTestFilteredAsync(
                    metadata,
                    options,
                    hookAssemblyPath,
                    culture,
                    passNumber: 2,
                    runRootDir: Path.Combine(pass2Dir, "filtered", safeCulture),
                    testCaseFilter: filter!,
                    cancellationToken: cancellationToken);

                if (filtered is not null && CoversAllCandidateMethods(filtered, candidateMethods))
                {
                    rerunResult = filtered;
                }
                else
                {
                    // Filtered rerun did not cover all candidates; fall back to full suite for reliable Pass 2.
                    useFilter = false;
                }
            }

            rerunResult ??= await RunVsTestRequiredAsync(
                metadata,
                options,
                hookAssemblyPath,
                culture,
                passNumber: 2,
                runRootDir: Path.Combine(pass2Dir, "full", safeCulture),
                testCaseFilter: null,
                cancellationToken: cancellationToken);

            pass2Runs.Add(rerunResult);
        }

        return pass2Runs;
    }

    private async Task<CultureRunResult> RunVsTestRequiredAsync(
        ProjectMetadata metadata,
        CliOptions options,
        string hookAssemblyPath,
        string culture,
        int passNumber,
        string runRootDir,
        string? testCaseFilter,
        CancellationToken cancellationToken)
    {
        string resultsDir = Path.Combine(runRootDir, "results");
        string markerFilePath = Path.Combine(runRootDir, "testhost-marker.txt");
        Directory.CreateDirectory(resultsDir);

        string workingDir = Path.GetDirectoryName(metadata.TargetPath)
            ?? Path.GetDirectoryName(metadata.ProjectPath)!;

        (string fileName, List<string> args) = BuildVsTestInvocation(
            metadata.TargetPath,
            resultsDir,
            TrxFileName,
            testCaseFilter);

        Dictionary<string, string?> envVars = StartupHookSupport.BuildEnvironmentVariables(
            hookAssemblyPath,
            culture,
            markerFilePath,
            workingDir);

        CliLanguage language = options.Language;
        ProcessRunResult procResult = await _processRunner.RunAsync(
            new ProcessRunRequest(
                FileName: fileName,
                Arguments: args,
                WorkingDirectory: workingDir,
                Timeout: TimeSpan.FromSeconds(options.TimeoutSeconds),
                EnvironmentVariables: envVars,
                Language: language),
            cancellationToken);

        string diagnostics = FormatProcessDiagnostics(procResult, language);

        // Verify the startup hook genuinely executed inside testhost and applied all 4 culture properties.
        StartupHookSupport.ReadAndValidateMarker(markerFilePath, culture, diagnostics, language);

        string? trxPath = ResolveTrxPath(resultsDir);
        if (trxPath is null)
        {
            if (procResult.ExitCode != 0 && LooksLikeCultureError(diagnostics))
            {
                throw new CultureGuardException(
                    CultureGuardErrorCode.UnapplicableCulture,
                    CliMessages.VsTestCultureApplyFailed(language, culture, procResult.ExitCode),
                    diagnostics);
            }

            throw new CultureGuardException(
                CultureGuardErrorCode.MissingReport,
                CliMessages.VsTestTrxMissing(language, culture, passNumber, resultsDir),
                diagnostics);
        }

        ParsedAssemblyReport parsed = TrxParser.ParseFile(trxPath, culture, language);

        if (parsed.Errors > 0 || parsed.AssemblyErrors.Count > 0)
        {
            string errorSummary = parsed.AssemblyErrors.Count > 0
                ? string.Join(Environment.NewLine, parsed.AssemblyErrors)
                : $"TRX errors={parsed.Errors}";

            throw new CultureGuardException(
                CultureGuardErrorCode.RunnerError,
                CliMessages.VsTestRunnerError(language, culture, passNumber),
                errorSummary);
        }

        if (procResult.ExitCode != 0 && parsed.Failed == 0)
        {
            throw new CultureGuardException(
                CultureGuardErrorCode.RunnerError,
                CliMessages.VsTestUnexpectedExitCode(language, culture, passNumber, procResult.ExitCode),
                diagnostics);
        }

        return new CultureRunResult(
            Culture: culture,
            PassNumber: passNumber,
            CommandLine: procResult.CommandLine,
            ExitCode: procResult.ExitCode,
            ElapsedSeconds: procResult.ElapsedSeconds,
            Total: parsed.Total,
            Passed: parsed.Passed,
            Failed: parsed.Failed,
            Skipped: parsed.Skipped,
            Errors: parsed.Errors,
            Tests: parsed.Tests);
    }

    private async Task<CultureRunResult?> TryRunVsTestFilteredAsync(
        ProjectMetadata metadata,
        CliOptions options,
        string hookAssemblyPath,
        string culture,
        int passNumber,
        string runRootDir,
        string testCaseFilter,
        CancellationToken cancellationToken)
    {
        try
        {
            CultureRunResult result = await RunVsTestRequiredAsync(
                metadata,
                options,
                hookAssemblyPath,
                culture,
                passNumber,
                runRootDir,
                testCaseFilter,
                cancellationToken);

            return result.Tests.Count > 0 ? result : null;
        }
        catch (CultureGuardException ex) when (ex.Code is CultureGuardErrorCode.MissingReport or CultureGuardErrorCode.RunnerError)
        {
            // Filter may have matched zero tests or been rejected by an adapter; let caller fall back to full suite.
            return null;
        }
    }

    private async Task<CultureRunResult> RunXunitV3ProcessAsync(
        ProjectMetadata metadata,
        CliOptions options,
        string culture,
        int passNumber,
        string xmlOutputPath,
        IReadOnlyList<string>? methodFilters,
        CancellationToken cancellationToken)
    {
        (string fileName, List<string> args) = BuildRunnerInvocation(
            metadata.TargetPath,
            culture,
            xmlOutputPath,
            methodFilters);

        string workingDir = Path.GetDirectoryName(metadata.TargetPath)
            ?? Path.GetDirectoryName(metadata.ProjectPath)!;

        CliLanguage language = options.Language;
        ProcessRunResult procResult = await _processRunner.RunAsync(
            new ProcessRunRequest(
                FileName: fileName,
                Arguments: args,
                WorkingDirectory: workingDir,
                Timeout: TimeSpan.FromSeconds(options.TimeoutSeconds),
                Language: language),
            cancellationToken);

        if (!File.Exists(xmlOutputPath))
        {
            string details = FormatProcessDiagnostics(procResult, language);
            if (procResult.ExitCode != 0 && LooksLikeCultureError(details))
            {
                throw new CultureGuardException(
                    CultureGuardErrorCode.UnapplicableCulture,
                    CliMessages.XunitCultureApplyFailed(language, culture, procResult.ExitCode),
                    details);
            }

            if (procResult.ExitCode != 0)
            {
                throw new CultureGuardException(
                    CultureGuardErrorCode.MissingReport,
                    CliMessages.XunitXmlMissingNonZeroExit(language, culture, passNumber, procResult.ExitCode),
                    details);
            }

            throw new CultureGuardException(
                CultureGuardErrorCode.MissingReport,
                CliMessages.XunitXmlMissingZeroExit(language, culture, passNumber, xmlOutputPath),
                details);
        }

        ParsedAssemblyReport parsed = XunitXmlParser.ParseFile(xmlOutputPath, culture, language);

        if (parsed.Errors > 0 || parsed.AssemblyErrors.Count > 0)
        {
            string errorSummary = parsed.AssemblyErrors.Count > 0
                ? string.Join(Environment.NewLine, parsed.AssemblyErrors)
                : $"Assembly errors={parsed.Errors}";

            throw new CultureGuardException(
                CultureGuardErrorCode.RunnerError,
                CliMessages.XunitRunnerError(language, culture, passNumber),
                errorSummary);
        }

        if (procResult.ExitCode != 0 && parsed.Failed == 0)
        {
            throw new CultureGuardException(
                CultureGuardErrorCode.RunnerError,
                CliMessages.XunitUnexpectedExitCode(language, culture, passNumber, procResult.ExitCode),
                FormatProcessDiagnostics(procResult, language));
        }

        return new CultureRunResult(
            Culture: culture,
            PassNumber: passNumber,
            CommandLine: procResult.CommandLine,
            ExitCode: procResult.ExitCode,
            ElapsedSeconds: procResult.ElapsedSeconds,
            Total: parsed.Total,
            Passed: parsed.Passed,
            Failed: parsed.Failed,
            Skipped: parsed.Skipped,
            Errors: parsed.Errors,
            Tests: parsed.Tests);
    }

    internal static (string FileName, List<string> Arguments) BuildRunnerInvocation(
        string targetPath,
        string culture,
        string xmlOutputPath,
        IReadOnlyList<string>? methodFilters)
    {
        bool isDll = targetPath.EndsWith(".dll", StringComparison.OrdinalIgnoreCase);
        string fileName = isDll ? "dotnet" : targetPath;
        List<string> args = [];

        if (isDll)
        {
            args.Add(targetPath);
        }

        args.Add("-nologo");
        args.Add("-nocolor");
        args.Add("-culture");
        args.Add(culture);
        args.Add("-xml");
        args.Add(xmlOutputPath);

        if (methodFilters is not null)
        {
            foreach (string method in methodFilters)
            {
                args.Add("-method");
                args.Add(method);
            }
        }

        return (fileName, args);
    }

    internal static (string FileName, List<string> Arguments) BuildVsTestInvocation(
        string targetPath,
        string resultsDirectory,
        string trxFileName,
        string? testCaseFilter)
    {
        List<string> args =
        [
            "vstest",
            targetPath,
            $"--logger:trx;LogFileName={trxFileName}",
            $"--ResultsDirectory:{resultsDirectory}"
        ];

        if (!string.IsNullOrWhiteSpace(testCaseFilter))
        {
            args.Add($"--TestCaseFilter:{testCaseFilter}");
        }

        return ("dotnet", args);
    }

    internal static string? TryBuildVsTestFilter(IReadOnlyList<string> candidateMethods)
    {
        if (candidateMethods.Count == 0 || candidateMethods.Count > MaxVsTestFilterMethods)
        {
            return null;
        }

        List<string> clauses = new(candidateMethods.Count);
        foreach (string method in candidateMethods)
        {
            if (string.IsNullOrWhiteSpace(method) || !IsSafeVsTestFilterToken(method))
            {
                return null;
            }

            clauses.Add($"FullyQualifiedName~{method}");
        }

        string expression = string.Join("|", clauses);
        return expression.Length <= MaxVsTestFilterLength ? expression : null;
    }

    private static bool IsSafeVsTestFilterToken(string value)
    {
        foreach (char c in value)
        {
            bool allowed = (c >= 'A' && c <= 'Z')
                || (c >= 'a' && c <= 'z')
                || (c >= '0' && c <= '9')
                || c is '.' or '_' or '+';

            if (!allowed)
            {
                return false;
            }
        }

        return true;
    }

    private static bool CoversAllCandidateMethods(CultureRunResult runResult, IReadOnlyList<string> candidateMethods)
    {
        HashSet<string> executedMethods = new(
            runResult.Tests.Select(t => t.FullyQualifiedMethodName),
            StringComparer.OrdinalIgnoreCase);

        foreach (string method in candidateMethods)
        {
            if (!executedMethods.Contains(method))
            {
                return false;
            }
        }

        return true;
    }

    private static string? ResolveTrxPath(string resultsDirectory)
    {
        string preferred = Path.Combine(resultsDirectory, TrxFileName);
        if (File.Exists(preferred))
        {
            return preferred;
        }

        if (!Directory.Exists(resultsDirectory))
        {
            return null;
        }

        return Directory.GetFiles(resultsDirectory, "*.trx", SearchOption.AllDirectories)
            .OrderByDescending(File.GetLastWriteTimeUtc)
            .FirstOrDefault();
    }

    private static bool LooksLikeCultureError(string output) =>
        output.Contains("culture", StringComparison.OrdinalIgnoreCase)
        && (output.Contains("not found", StringComparison.OrdinalIgnoreCase)
            || output.Contains("invalid", StringComparison.OrdinalIgnoreCase)
            || output.Contains("CultureNotFoundException", StringComparison.OrdinalIgnoreCase));

    private static string FormatProcessDiagnostics(ProcessRunResult result, CliLanguage language)
    {
        List<string> lines =
        [
            CliMessages.CommandDetail(language, result.CommandLine),
            CliMessages.ExitCodeDetail(language, result.ExitCode)
        ];
        if (!string.IsNullOrWhiteSpace(result.StandardOutput))
        {
            lines.Add("--- stdout ---");
            lines.Add(result.StandardOutput.Trim());
        }
        if (!string.IsNullOrWhiteSpace(result.StandardError))
        {
            lines.Add("--- stderr ---");
            lines.Add(result.StandardError.Trim());
        }
        return string.Join(Environment.NewLine, lines);
    }

    private static string SanitizeFileName(string value)
    {
        char[] invalid = Path.GetInvalidFileNameChars();
        char[] buffer = value.ToCharArray();
        for (int i = 0; i < buffer.Length; i++)
        {
            if (Array.IndexOf(invalid, buffer[i]) >= 0)
            {
                buffer[i] = '_';
            }
        }
        return new string(buffer);
    }

    private static void TryDeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
        }
        catch
        {
            // Best-effort cleanup of temp directory.
        }
    }
}
