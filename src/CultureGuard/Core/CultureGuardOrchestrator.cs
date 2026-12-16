using CultureGuard.Cli;
using CultureGuard.Models;

namespace CultureGuard.Core;

public sealed class CultureGuardOrchestrator
{
    private const string TrxFileName = "results.trx";
    private const int MaxVsTestFilterMethods = 20;
    private const int MaxVsTestFilterLength = 1500;
    private const int MtpSuccessExitCode = 0;
    private const int MtpTestFailureExitCode = 2;
    private const int MtpInvalidCommandLineExitCode = 4;
    private const int MtpZeroTestsRanExitCode = 8;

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

        bool usesStartupHook = metadata.RunnerKind is TestRunnerKind.VsTest or TestRunnerKind.MicrosoftTestingPlatform;
        string? hookAssemblyPath = usesStartupHook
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
                CultureRunResult runResult = metadata.RunnerKind switch
                {
                    TestRunnerKind.VsTest => await RunVsTestRequiredAsync(
                        metadata,
                        options,
                        hookAssemblyPath!,
                        culture,
                        passNumber: 1,
                        runRootDir: Path.Combine(pass1Dir, SanitizeFileName(culture)),
                        testCaseFilter: null,
                        cancellationToken: cancellationToken),
                    TestRunnerKind.MicrosoftTestingPlatform => await RunTUnitMtpRequiredAsync(
                        metadata,
                        options,
                        hookAssemblyPath!,
                        culture,
                        passNumber: 1,
                        runRootDir: Path.Combine(pass1Dir, SanitizeFileName(culture)),
                        treeNodeFilter: null,
                        cancellationToken: cancellationToken),
                    _ => await RunXunitV3ProcessAsync(
                        metadata,
                        options,
                        culture,
                        passNumber: 1,
                        xmlOutputPath: Path.Combine(pass1Dir, $"{SanitizeFileName(culture)}.xml"),
                        methodFilters: null,
                        cancellationToken: cancellationToken)
                };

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
                    else if (metadata.RunnerKind == TestRunnerKind.MicrosoftTestingPlatform)
                    {
                        pass2Runs = await ExecuteTUnitMtpPass2Async(
                            metadata,
                            options,
                            hookAssemblyPath!,
                            cultures,
                            pass1Runs,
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

            CultureGuardReport report = ResultAnalyzer.Analyze(
                metadata,
                options,
                cultures,
                pass1Runs,
                pass2Runs);

            if (metadata.RunnerKind == TestRunnerKind.MicrosoftTestingPlatform)
            {
                report = RewriteMtpRerunCommands(report, metadata, options);
            }

            return report;
        }
        finally
        {
            TryDeleteDirectory(tempRoot);
        }
    }

    private async Task<List<CultureRunResult>> ExecuteTUnitMtpPass2Async(
        ProjectMetadata metadata,
        CliOptions options,
        string hookAssemblyPath,
        IReadOnlyList<string> cultures,
        IReadOnlyList<CultureRunResult> pass1Runs,
        IReadOnlyList<string> candidateMethods,
        string pass2Dir,
        CancellationToken cancellationToken)
    {
        string? filter = TryBuildTUnitTreeNodeFilter(candidateMethods);
        bool useFilter = filter is not null;
        Dictionary<string, Dictionary<string, int>> pass1CandidateCountsByCulture = BuildPass1CandidateCounts(pass1Runs, candidateMethods);
        List<CultureRunResult> pass2Runs = [];

        foreach (string culture in cultures)
        {
            string safeCulture = SanitizeFileName(culture);
            CultureRunResult? rerunResult = null;

            if (useFilter)
            {
                CultureRunResult? filtered = await RunTUnitMtpCoreAsync(
                    metadata,
                    options,
                    hookAssemblyPath,
                    culture,
                    passNumber: 2,
                    runRootDir: Path.Combine(pass2Dir, "filtered", safeCulture),
                    treeNodeFilter: filter,
                    allowFilterFallback: true,
                    cancellationToken: cancellationToken);

                pass1CandidateCountsByCulture.TryGetValue(culture, out Dictionary<string, int>? expectedCounts);
                if (filtered is not null
                    && CoversAllCandidateMethods(filtered, candidateMethods)
                    && CoversCandidateCaseCounts(filtered, expectedCounts))
                {
                    rerunResult = filtered;
                }
                else
                {
                    // Filtered rerun returned empty, was rejected, or missed candidate cases; fall back to full suite.
                    useFilter = false;
                }
            }

            rerunResult ??= await RunTUnitMtpRequiredAsync(
                metadata,
                options,
                hookAssemblyPath,
                culture,
                passNumber: 2,
                runRootDir: Path.Combine(pass2Dir, "full", safeCulture),
                treeNodeFilter: null,
                cancellationToken: cancellationToken);

            pass2Runs.Add(rerunResult);
        }

        return pass2Runs;
    }

    private async Task<CultureRunResult> RunTUnitMtpRequiredAsync(
        ProjectMetadata metadata,
        CliOptions options,
        string hookAssemblyPath,
        string culture,
        int passNumber,
        string runRootDir,
        string? treeNodeFilter,
        CancellationToken cancellationToken)
    {
        CultureRunResult? result = await RunTUnitMtpCoreAsync(
            metadata,
            options,
            hookAssemblyPath,
            culture,
            passNumber,
            runRootDir,
            treeNodeFilter,
            allowFilterFallback: false,
            cancellationToken);

        return result!;
    }

    private async Task<CultureRunResult?> RunTUnitMtpCoreAsync(
        ProjectMetadata metadata,
        CliOptions options,
        string hookAssemblyPath,
        string culture,
        int passNumber,
        string runRootDir,
        string? treeNodeFilter,
        bool allowFilterFallback,
        CancellationToken cancellationToken)
    {
        string resultsDir = Path.Combine(runRootDir, "results");
        string markerFilePath = Path.Combine(runRootDir, "target-hook-marker.txt");
        Directory.CreateDirectory(resultsDir);

        string workingDir = Path.GetDirectoryName(metadata.TargetPath)
            ?? Path.GetDirectoryName(metadata.ProjectPath)!;

        (string fileName, List<string> args) = BuildTUnitMtpInvocation(
            metadata.TargetPath,
            resultsDir,
            TrxFileName,
            treeNodeFilter);

        Dictionary<string, string?> envVars = StartupHookSupport.BuildEnvironmentVariables(
            hookAssemblyPath,
            culture,
            markerFilePath,
            workingDir,
            targetAssemblyPath: metadata.TargetPath);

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

        // Verify the startup hook genuinely executed inside the exact target test assembly process and applied all 4 cultures.
        StartupHookSupport.ReadAndValidateMarker(
            markerFilePath,
            culture,
            diagnostics,
            language,
            expectedTargetAssemblyPath: metadata.TargetPath);

        if (allowFilterFallback && procResult.ExitCode is MtpZeroTestsRanExitCode or MtpInvalidCommandLineExitCode)
        {
            return null;
        }

        if (procResult.ExitCode == MtpZeroTestsRanExitCode)
        {
            string? zeroTrxPath = ResolveTrxPath(resultsDir);
            if (zeroTrxPath is null)
            {
                throw new CultureGuardException(
                    CultureGuardErrorCode.EmptyTestSuite,
                    CliMessages.EmptyTestSuite(language, culture),
                    diagnostics);
            }

            ParsedAssemblyReport zeroParsed = TrxParser.ParseFile(zeroTrxPath, culture, language);
            if (zeroParsed.Errors > 0 || zeroParsed.AssemblyErrors.Count > 0)
            {
                string errorSummary = zeroParsed.AssemblyErrors.Count > 0
                    ? string.Join(Environment.NewLine, zeroParsed.AssemblyErrors)
                    : $"TRX errors={zeroParsed.Errors}";

                throw new CultureGuardException(
                    CultureGuardErrorCode.RunnerError,
                    CliMessages.TUnitRunnerError(language, culture, passNumber),
                    errorSummary);
            }

            if (zeroParsed.Total == 0 || zeroParsed.Tests.Count == 0)
            {
                throw new CultureGuardException(
                    CultureGuardErrorCode.EmptyTestSuite,
                    CliMessages.EmptyTestSuite(language, culture),
                    diagnostics);
            }

            throw new CultureGuardException(
                CultureGuardErrorCode.RunnerError,
                CliMessages.TUnitRunnerErrorExitCode(language, culture, passNumber, procResult.ExitCode),
                diagnostics);
        }

        if (procResult.ExitCode is not (MtpSuccessExitCode or MtpTestFailureExitCode))
        {
            if (LooksLikeCultureError(diagnostics))
            {
                throw new CultureGuardException(
                    CultureGuardErrorCode.UnapplicableCulture,
                    CliMessages.TUnitCultureApplyFailed(language, culture, procResult.ExitCode),
                    diagnostics);
            }

            throw new CultureGuardException(
                CultureGuardErrorCode.RunnerError,
                CliMessages.TUnitRunnerErrorExitCode(language, culture, passNumber, procResult.ExitCode),
                diagnostics);
        }

        string? trxPath = ResolveTrxPath(resultsDir);
        if (trxPath is null)
        {
            if (allowFilterFallback && procResult.ExitCode == MtpSuccessExitCode)
            {
                return null;
            }

            if (procResult.ExitCode != MtpSuccessExitCode && LooksLikeCultureError(diagnostics))
            {
                throw new CultureGuardException(
                    CultureGuardErrorCode.UnapplicableCulture,
                    CliMessages.TUnitCultureApplyFailed(language, culture, procResult.ExitCode),
                    diagnostics);
            }

            throw new CultureGuardException(
                CultureGuardErrorCode.MissingReport,
                CliMessages.TUnitTrxMissing(language, culture, passNumber, resultsDir),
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
                CliMessages.TUnitRunnerError(language, culture, passNumber),
                errorSummary);
        }

        if (allowFilterFallback && (parsed.Total == 0 || parsed.Tests.Count == 0))
        {
            return null;
        }

        if (procResult.ExitCode == MtpTestFailureExitCode && parsed.Failed == 0)
        {
            throw new CultureGuardException(
                CultureGuardErrorCode.RunnerError,
                CliMessages.TUnitUnexpectedExitCode(language, culture, passNumber, procResult.ExitCode),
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

    private static CultureGuardReport RewriteMtpRerunCommands(
        CultureGuardReport report,
        ProjectMetadata metadata,
        CliOptions options)
    {
        List<TestComparisonResult> updatedTests = new(report.Tests.Count);
        foreach (TestComparisonResult test in report.Tests)
        {
            if (test.RerunCommands.Count == 0)
            {
                updatedTests.Add(test);
                continue;
            }

            Dictionary<string, string> rewritten = new(StringComparer.OrdinalIgnoreCase);
            foreach (string culture in test.RerunCommands.Keys)
            {
                rewritten[culture] = ProcessRunner.FormatCommandLine(
                    "cultureguard",
                    [
                        metadata.ProjectPath,
                        "--no-build",
                        "-f",
                        metadata.TargetFramework,
                        "-c",
                        options.Configuration,
                        "--cultures",
                        culture
                    ]);
            }

            updatedTests.Add(test with { RerunCommands = rewritten });
        }

        return report with { Tests = updatedTests };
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

    internal static (string FileName, List<string> Arguments) BuildTUnitMtpInvocation(
        string targetPath,
        string resultsDirectory,
        string trxFileName,
        string? treeNodeFilter)
    {
        bool isDll = targetPath.EndsWith(".dll", StringComparison.OrdinalIgnoreCase);
        string fileName = isDll ? "dotnet" : targetPath;
        List<string> args = [];

        if (isDll)
        {
            args.Add(targetPath);
        }

        args.Add("--report-trx");
        args.Add("--report-trx-filename");
        args.Add(trxFileName);
        args.Add("--results-directory");
        args.Add(resultsDirectory);

        if (!string.IsNullOrWhiteSpace(treeNodeFilter))
        {
            args.Add("--treenode-filter");
            args.Add(treeNodeFilter);
        }

        return (fileName, args);
    }

    internal static string? TryBuildTUnitTreeNodeFilter(IReadOnlyList<string> candidateMethods)
    {
        if (candidateMethods.Count == 0 || candidateMethods.Count > MaxVsTestFilterMethods)
        {
            return null;
        }

        List<string> clauses = new(candidateMethods.Count);
        foreach (string method in candidateMethods)
        {
            if (string.IsNullOrWhiteSpace(method) || !IsSafeTUnitFilterToken(method))
            {
                return null;
            }

            int lastDot = method.LastIndexOf('.');
            if (lastDot <= 0 || lastDot + 1 >= method.Length)
            {
                return null;
            }

            string typeName = method[..lastDot];
            string methodName = method[(lastDot + 1)..];
            int typeLastDot = typeName.LastIndexOf('.');

            string clause = typeLastDot > 0 && typeLastDot + 1 < typeName.Length
                ? $"/*/{typeName[..typeLastDot]}/{typeName[(typeLastDot + 1)..]}/{methodName}"
                : $"/*/*/{typeName}/{methodName}";

            clauses.Add(clause);
        }

        string expression = string.Join("|", clauses);
        return expression.Length <= MaxVsTestFilterLength ? expression : null;
    }

    private static bool IsSafeTUnitFilterToken(string value)
    {
        foreach (char c in value)
        {
            bool allowed = (c >= 'A' && c <= 'Z')
                || (c >= 'a' && c <= 'z')
                || (c >= '0' && c <= '9')
                || c is '.' or '_';

            if (!allowed)
            {
                return false;
            }
        }

        return true;
    }

    private static Dictionary<string, Dictionary<string, int>> BuildPass1CandidateCounts(
        IReadOnlyList<CultureRunResult> pass1Runs,
        IReadOnlyList<string> candidateMethods)
    {
        HashSet<string> candidateSet = new(candidateMethods, StringComparer.OrdinalIgnoreCase);
        Dictionary<string, Dictionary<string, int>> countsByCulture = new(StringComparer.OrdinalIgnoreCase);

        foreach (CultureRunResult run in pass1Runs)
        {
            Dictionary<string, int> counts = new(StringComparer.OrdinalIgnoreCase);
            foreach (ParsedTestResult test in run.Tests)
            {
                string fqn = test.FullyQualifiedMethodName;
                if (candidateSet.Contains(fqn))
                {
                    counts[fqn] = counts.GetValueOrDefault(fqn) + 1;
                }
            }

            countsByCulture[run.Culture] = counts;
        }

        return countsByCulture;
    }

    private static bool CoversCandidateCaseCounts(
        CultureRunResult runResult,
        IReadOnlyDictionary<string, int>? expectedCounts)
    {
        if (expectedCounts is null || expectedCounts.Count == 0)
        {
            return true;
        }

        Dictionary<string, int> actualCounts = new(StringComparer.OrdinalIgnoreCase);
        foreach (ParsedTestResult test in runResult.Tests)
        {
            string fqn = test.FullyQualifiedMethodName;
            if (!string.IsNullOrWhiteSpace(fqn))
            {
                actualCounts[fqn] = actualCounts.GetValueOrDefault(fqn) + 1;
            }
        }

        foreach ((string method, int expectedCount) in expectedCounts)
        {
            if (actualCounts.GetValueOrDefault(method) < expectedCount)
            {
                return false;
            }
        }

        return true;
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
