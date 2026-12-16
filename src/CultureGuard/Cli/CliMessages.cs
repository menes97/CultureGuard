using System.Globalization;

namespace CultureGuard.Cli;

internal static class CliMessages
{
    public static bool IsTurkish(CliLanguage language) => language == CliLanguage.Tr;

    // Program
    public static string JsonReportWritten(CliLanguage lang, string fullPath) => IsTurkish(lang)
        ? $"JSON raporu yazıldı: {fullPath}"
        : $"JSON report written: {fullPath}";

    public static string UnexpectedError(CliLanguage lang, string message) => IsTurkish(lang)
        ? $"Beklenmeyen hata: {message}"
        : $"Unexpected error: {message}";

    // CliParser
    public static string CulturesCannotContainEmptyItem(CliLanguage lang, string raw) => IsTurkish(lang)
        ? $"--cultures boş kültür öğesi içeremez: '{raw}'."
        : $"--cultures cannot contain an empty culture item: '{raw}'.";

    public static string TimeoutMustBePositiveInteger(CliLanguage lang, string rawTimeout) => IsTurkish(lang)
        ? $"--timeout pozitif tam sayı (saniye) olmalıdır: '{rawTimeout}'."
        : $"--timeout must be a positive integer (seconds): '{rawTimeout}'.";

    public static string InvalidLanguageValue(CliLanguage lang, string rawLang) => IsTurkish(lang)
        ? $"--lang için geçersiz değer: '{rawLang}'. Desteklenen değerler: en, tr."
        : $"Invalid value for --lang: '{rawLang}'. Supported values: en, tr.";

    public static string UnknownOption(CliLanguage lang, string arg) => IsTurkish(lang)
        ? $"Bilinmeyen seçenek: '{arg}'. Kullanım için --help çalıştırın."
        : $"Unknown option: '{arg}'. Run with --help for usage.";

    public static string MultipleProjectPaths(CliLanguage lang, string first, string second) => IsTurkish(lang)
        ? $"Birden fazla proje yolu verildi ('{first}' ve '{second}'). CultureGuard tek seferde bir test projesi destekler."
        : $"Multiple project paths were specified ('{first}' and '{second}'). CultureGuard runs one test project at a time.";

    public static string ProjectPathRequired(CliLanguage lang) => IsTurkish(lang)
        ? "Test projesi yolu (.csproj) belirtilmedi. Kullanım: cultureguard <proje.csproj> [seçenekler]"
        : "Test project path (.csproj) was not specified. Usage: cultureguard <project.csproj> [options]";

    public static string OptionRequiresValue(CliLanguage lang, string optionName) => IsTurkish(lang)
        ? $"'{optionName}' seçeneği bir değer gerektirir."
        : $"Option '{optionName}' requires a value.";

    public static string OptionCannotBeEmpty(CliLanguage lang, string optionName) => IsTurkish(lang)
        ? $"'{optionName}' seçeneği için boş değer verilemez."
        : $"Option '{optionName}' cannot be empty.";

    public static string HelpText(CliLanguage lang) => IsTurkish(lang)
        ? """
        CultureGuard — xUnit v3 CLI, klasik VSTest (xUnit v2, NUnit, MSTest; net8.0+) ve TUnit (Microsoft.Testing.Platform; net8.0+) testlerini çoklu kültürde ayrı süreçlerde doğrulama aracı (.NET 10)

        Kullanım:
          cultureguard <TestProject.csproj> [seçenekler]
          dotnet run --project CultureGuard/src/CultureGuard -- <TestProject.csproj> [seçenekler]

        Desteklenen test projeleri:
          - xUnit v3 yerel CLI çalıştırıcısı (<OutputType>Exe</OutputType>)
          - SDK tabanlı net8.0+ Microsoft.NET.Test.Sdk kullanan klasik VSTest projeleri (xUnit v2, NUnit, MSTest; TRX + DOTNET_STARTUP_HOOKS)
          - SDK tabanlı net8.0+ TUnit Microsoft.Testing.Platform projeleri (<OutputType>Exe</OutputType>; TRX + hedef sürece kapsamlı DOTNET_STARTUP_HOOKS)

        Seçenekler:
          -p, --project <yol>          Test projesi (.csproj)
          --cultures <liste>           Virgülle ayrılmış kültür listesi (varsayılan: en-US,tr-TR,de-DE,ar-SA,th-TH)
          -c, --configuration <ad>     Derleme yapılandırması (varsayılan: Debug)
          -f, --framework <tfm>        Hedef framework (tek hedef framework kapsamı)
          --json <yol|->               JSON raporu dosyaya (veya '-' ile stdout'a) yaz
          --lang <en|tr>               CLI çıktı dili (varsayılan: en)
          --no-build                   Çalıştırmadan önce 'dotnet build' adımını atla
          --no-rerun                   Kültüre bağlı adaylar için 2. tutarlılık çalıştırmasını kapat
          --timeout <saniye>           Her kültür süreci için zaman aşımı (varsayılan: 120)
          -v, --verbose                Her yerde geçen testleri ve komut ayrıntılarını da göster
          --version                    Sürümü yazdır
          -h, --help                   Bu yardımı göster

        Çıkış kodları:
          0  Tüm testler geçti (veya yalnızca hata içermeyen eşleşme belirsizliği var)
          1  Test bulgusu var (kültüre bağlı kırılma, her yerde kırılma veya tutarsız test)
          2  Yapılandırma/çalıştırıcı hatası (geçersiz kültür, boş test kümesi, derleme/rapor/testhost kancası hatası)
        """
        : """
        CultureGuard — Run xUnit v3 CLI, classic VSTest (xUnit v2, NUnit, MSTest; net8.0+), and TUnit (Microsoft.Testing.Platform; net8.0+) tests across multiple cultures in isolated processes (.NET 10)

        Usage:
          cultureguard <TestProject.csproj> [options]
          dotnet run --project CultureGuard/src/CultureGuard -- <TestProject.csproj> [options]

        Supported test projects:
          - Native xUnit v3 CLI runner (<OutputType>Exe</OutputType>)
          - SDK-style net8.0+ classic VSTest projects using Microsoft.NET.Test.Sdk (xUnit v2, NUnit, MSTest; TRX + DOTNET_STARTUP_HOOKS)
          - SDK-style net8.0+ TUnit Microsoft.Testing.Platform projects (<OutputType>Exe</OutputType>; TRX + scoped target-process DOTNET_STARTUP_HOOKS)

        Options:
          -p, --project <path>         Test project (.csproj) or directory
          --cultures <list>            Comma-separated list of cultures (default: en-US,tr-TR,de-DE,ar-SA,th-TH)
          -c, --configuration <name>   Build configuration (default: Debug)
          -f, --framework <tfm>        Target framework (single target framework scope)
          --json <path|->              Write JSON report to a file (or '-' for stdout)
          --lang <en|tr>               CLI output language (default: en)
          --no-build                   Skip 'dotnet build' before running tests
          --no-rerun                   Disable Pass 2 confirmation rerun for culture-dependent candidates
          --timeout <seconds>          Timeout per test process in seconds (default: 120)
          -v, --verbose                Show tests that passed everywhere and command details
          --version                    Print tool version
          -h, --help                   Show this help message

        Exit codes:
          0  All tests passed (or only non-failing ambiguous matches)
          1  Test findings detected (culture-dependent failure, always-failing, or inconsistent on rerun)
          2  Configuration or runner error (invalid culture, empty test suite, build/report/testhost hook error)
        """;

    // CultureValidator
    public static string AtLeastOneCultureRequired(CliLanguage lang) => IsTurkish(lang)
        ? "En az bir geçerli kültür belirtilmelidir."
        : "At least one valid culture must be specified.";

    public static string EmptyCultureName(CliLanguage lang) => IsTurkish(lang)
        ? "Boş kültür adı uygulanamaz."
        : "An empty culture name cannot be applied.";

    public static string InvariantGlobalizationEnabled(CliLanguage lang, string trimmed) => IsTurkish(lang)
        ? $"Kültür '{trimmed}' uygulanamıyor: DOTNET_SYSTEM_GLOBALIZATION_INVARIANT etkin."
        : $"Culture '{trimmed}' cannot be applied: DOTNET_SYSTEM_GLOBALIZATION_INVARIANT is enabled.";

    public static string InvariantGlobalizationDetails(CliLanguage lang) => IsTurkish(lang)
        ? "Invariant globalization modunda yalnızca 'invariant' kültürü desteklenir."
        : "Only the 'invariant' culture is supported in invariant globalization mode.";

    public static string InvalidCultureFormat(CliLanguage lang, string trimmed) => IsTurkish(lang)
        ? $"Geçersiz kültür biçimi: '{trimmed}'."
        : $"Invalid culture format: '{trimmed}'.";

    public static string InvalidCultureFormatDetails(CliLanguage lang) => IsTurkish(lang)
        ? "Geçerli BCP 47 kültür adı kullanın (ör. en-US, tr-TR, de-DE, ar-SA, th-TH) veya 'invariant'."
        : "Use a valid BCP 47 culture name (e.g., en-US, tr-TR, de-DE, ar-SA, th-TH) or 'invariant'.";

    public static string UnknownCulture(CliLanguage lang, string trimmed) => IsTurkish(lang)
        ? $"Uygulanamayan veya sistemde tanımlı olmayan kültür: '{trimmed}'."
        : $"Culture is not available or not recognized on this system: '{trimmed}'.";

    public static string UnknownCultureDetails(CliLanguage lang) => IsTurkish(lang)
        ? "Yalnızca işletim sisteminde / .NET ICU tablolarında tanımlı gerçek kültürler kabul edilir."
        : "Only real cultures defined in the operating system / .NET ICU tables are accepted.";

    public static string UnresolvedCultureName(CliLanguage lang, string trimmed) => IsTurkish(lang)
        ? $"Kültür '{trimmed}' beklenen ada çözümlenemedi."
        : $"Culture '{trimmed}' could not be resolved to an expected name.";

    public static string CultureNotFoundOnSystem(CliLanguage lang, string trimmed) => IsTurkish(lang)
        ? $"Kültür '{trimmed}' sistemde bulunamadı."
        : $"Culture '{trimmed}' was not found on this system.";

    // ProcessRunner
    public static string FailedToStartProcess(CliLanguage lang, string commandLine) => IsTurkish(lang)
        ? $"Süreç başlatılamadı: {commandLine}"
        : $"Failed to start process: {commandLine}";

    public static string ErrorStartingProcess(CliLanguage lang, string commandLine) => IsTurkish(lang)
        ? $"Süreç başlatılırken hata oluştu: {commandLine}"
        : $"Error starting process: {commandLine}";

    public static string ProcessTimedOut(CliLanguage lang, double totalSeconds, string commandLine)
    {
        string seconds = totalSeconds.ToString("0", CultureInfo.InvariantCulture);
        return IsTurkish(lang)
            ? $"Test süreci zaman aşımına uğradı ({seconds} sn): {commandLine}"
            : $"Test process timed out ({seconds}s): {commandLine}";
    }

    // ProjectInspector
    public static string NoCsprojInDirectory(CliLanguage lang, string fullPath) => IsTurkish(lang)
        ? $"Klasörde .csproj dosyası bulunamadı: '{fullPath}'."
        : $"No .csproj file found in directory: '{fullPath}'.";

    public static string MultipleCsprojInDirectory(CliLanguage lang, int count) => IsTurkish(lang)
        ? $"Klasörde birden fazla .csproj dosyası bulundu ({count}). Lütfen doğrudan .csproj yolunu verin."
        : $"Multiple .csproj files found in directory ({count}). Please specify the .csproj file path directly.";

    public static string ProjectFileNotFound(CliLanguage lang, string fullPath) => IsTurkish(lang)
        ? $"Proje dosyası bulunamadı: '{fullPath}'."
        : $"Project file not found: '{fullPath}'.";

    public static string OnlyCsprojSupported(CliLanguage lang, string fullPath) => IsTurkish(lang)
        ? $"Yalnızca .csproj dosyası desteklenir: '{fullPath}'."
        : $"Only .csproj files are supported: '{fullPath}'.";

    public static string MsBuildEvaluationFailed(CliLanguage lang, int exitCode, string projectPath) => IsTurkish(lang)
        ? $"MSBuild proje özellikleri okunamadı (çıkış kodu {exitCode}): '{projectPath}'."
        : $"Failed to read MSBuild project properties (exit code {exitCode}): '{projectPath}'.";

    public static string MultipleTargetFrameworks(CliLanguage lang, string targetFrameworks) => IsTurkish(lang)
        ? $"Proje birden fazla hedef framework içeriyor ({targetFrameworks}). Tek hedef framework seçmek için '--framework <tfm>' kullanın."
        : $"Project targets multiple frameworks ({targetFrameworks}). Use '--framework <tfm>' to select a single target framework.";

    public static string TargetFrameworkUnresolved(CliLanguage lang, string projectPath) => IsTurkish(lang)
        ? $"Projenin TargetFramework özelliği çözümlenemedi: '{projectPath}'."
        : $"Could not resolve TargetFramework for project: '{projectPath}'.";

    public static string TargetPathEmpty(CliLanguage lang, string projectPath) => IsTurkish(lang)
        ? $"Projenin TargetPath özelliği boş döndü: '{projectPath}'."
        : $"Project TargetPath property was empty: '{projectPath}'.";

    public static string OnlySdkProjectsSupported(CliLanguage lang, string projectPath) => IsTurkish(lang)
        ? $"Yalnız SDK tabanlı .NET projeleri desteklenir: '{projectPath}'."
        : $"Only SDK-style .NET projects are supported: '{projectPath}'.";

    public static string MissingPinnedSdkMessage(
        CliLanguage lang,
        string projectPath,
        string? requestedSdkVersion,
        string? globalJsonPath)
    {
        bool hasVersion = !string.IsNullOrWhiteSpace(requestedSdkVersion);
        bool hasGlobalJson = !string.IsNullOrWhiteSpace(globalJsonPath);

        if (IsTurkish(lang))
        {
            if (hasVersion && hasGlobalJson)
            {
                return $"'{projectPath}' projesi için '{globalJsonPath}' dosyasında sabitlenen .NET SDK {requestedSdkVersion} kurulu değil.";
            }

            if (hasVersion)
            {
                return $"'{projectPath}' projesi için gereken sabitlenmiş .NET SDK {requestedSdkVersion} kurulu değil.";
            }

            if (hasGlobalJson)
            {
                return $"'{projectPath}' projesi için '{globalJsonPath}' dosyasıyla uyumlu bir .NET SDK kurulu değil.";
            }

            return $"'{projectPath}' projesi değerlendirilirken uyumlu bir .NET SDK bulunamadı.";
        }

        if (hasVersion && hasGlobalJson)
        {
            return $"Missing pinned .NET SDK {requestedSdkVersion} required by '{globalJsonPath}' for project '{projectPath}'.";
        }

        if (hasVersion)
        {
            return $"Missing pinned .NET SDK {requestedSdkVersion} required for project '{projectPath}'.";
        }

        if (hasGlobalJson)
        {
            return $"A compatible .NET SDK required by '{globalJsonPath}' is not installed for project '{projectPath}'.";
        }

        return $"A compatible .NET SDK was not found while evaluating '{projectPath}'.";
    }

    public static string MtpRunnerUnsupported(CliLanguage lang) => IsTurkish(lang)
        ? "Hedef projede desteklenmeyen bir Microsoft.Testing.Platform çalıştırıcısı etkin. CultureGuard yalnızca xUnit v3 yerel CLI, Microsoft.NET.Test.Sdk tabanlı klasik VSTest ve TUnit (Microsoft.Testing.Platform) projelerini destekler."
        : "An unsupported Microsoft.Testing.Platform runner is enabled in the target project. CultureGuard supports the native xUnit v3 CLI runner, classic VSTest projects using Microsoft.NET.Test.Sdk, and TUnit on Microsoft.Testing.Platform.";

    public static string TUnitNotExecutable(CliLanguage lang, string outputType) => IsTurkish(lang)
        ? $"TUnit Microsoft.Testing.Platform test projesi çalıştırılabilir değil (OutputType='{outputType}', beklenen='Exe')."
        : $"TUnit Microsoft.Testing.Platform test project is not executable (OutputType='{outputType}', expected='Exe').";

    public static string TUnitNotExecutableDetails(CliLanguage lang) => IsTurkish(lang)
        ? "TUnit Microsoft.Testing.Platform çalıştırıcısı '<OutputType>Exe</OutputType>' gerektirir."
        : "The TUnit Microsoft.Testing.Platform runner requires '<OutputType>Exe</OutputType>'.";

    public static string TUnitUnsupportedTargetFramework(CliLanguage lang, string targetFramework) => IsTurkish(lang)
        ? $"TUnit Microsoft.Testing.Platform desteği yalnızca SDK tabanlı net8.0 ve üstü hedefler için desteklenir (mevcut hedef: '{targetFramework}')."
        : $"TUnit Microsoft.Testing.Platform support requires SDK-style net8.0 or later targets (current target: '{targetFramework}').";

    public static string TUnitUnsupportedTargetFrameworkDetails(CliLanguage lang) => IsTurkish(lang)
        ? "net48 / netstandard / net6.0 / net7.0 hedefleri bu çalıştırıcıda desteklenmez."
        : "net48 / netstandard / net6.0 / net7.0 targets are not supported by this runner.";

    public static string XunitV3NotExecutable(CliLanguage lang, string outputType) => IsTurkish(lang)
        ? $"xUnit v3 test projesi çalıştırılabilir değil (OutputType='{outputType}', beklenen='Exe')."
        : $"xUnit v3 test project is not executable (OutputType='{outputType}', expected='Exe').";

    public static string XunitV3NotExecutableDetails(CliLanguage lang) => IsTurkish(lang)
        ? "xUnit v3 yerel CLI çalıştırıcısı '<OutputType>Exe</OutputType>' gerektirir."
        : "The native xUnit v3 CLI runner requires '<OutputType>Exe</OutputType>'.";

    public static string VsTestMissingTestSdk(CliLanguage lang, string projectPath) => IsTurkish(lang)
        ? $"Klasik VSTest çalıştırıcısı için Microsoft.NET.Test.Sdk paketi gereklidir: '{projectPath}'."
        : $"Microsoft.NET.Test.Sdk is required for classic VSTest execution: '{projectPath}'.";

    public static string VsTestMissingTestSdkDetails(CliLanguage lang) => IsTurkish(lang)
        ? "xUnit v2, NUnit ve MSTest projelerinin Microsoft.NET.Test.Sdk kullanarak SDK tabanlı net8.0+ VSTest hedeflemesi gerekir."
        : "xUnit v2, NUnit, and MSTest projects must be SDK-style net8.0+ VSTest projects referencing Microsoft.NET.Test.Sdk.";

    public static string VsTestUnsupportedTargetFramework(CliLanguage lang, string targetFramework) => IsTurkish(lang)
        ? $"Klasik VSTest desteği yalnızca SDK tabanlı net8.0 ve üstü hedefler için desteklenir (mevcut hedef: '{targetFramework}')."
        : $"Classic VSTest support requires SDK-style net8.0 or later targets (current target: '{targetFramework}').";

    public static string VsTestUnsupportedTargetFrameworkDetails(CliLanguage lang) => IsTurkish(lang)
        ? "net48 / netstandard / net6.0 / net7.0 hedefleri bu çalıştırıcıda desteklenmez."
        : "net48 / netstandard / net6.0 / net7.0 targets are not supported by this runner.";

    public static string UnsupportedTestProject(CliLanguage lang, string outputType, string targetFramework) => IsTurkish(lang)
        ? $"Hedef proje desteklenen bir test projesi değil (OutputType='{outputType}', TargetFramework='{targetFramework}')."
        : $"Target project is not a supported test project (OutputType='{outputType}', TargetFramework='{targetFramework}').";

    public static string UnsupportedTestProjectDetails(CliLanguage lang) => IsTurkish(lang)
        ? "CultureGuard, xUnit v3 yerel CLI (<OutputType>Exe</OutputType>), SDK tabanlı net8.0+ Microsoft.NET.Test.Sdk kullanan klasik VSTest (xUnit v2, NUnit, MSTest) ve SDK tabanlı net8.0+ TUnit Microsoft.Testing.Platform projelerini destekler."
        : "CultureGuard supports native xUnit v3 CLI (<OutputType>Exe</OutputType>), SDK-style net8.0+ classic VSTest (xUnit v2, NUnit, MSTest) projects using Microsoft.NET.Test.Sdk, and SDK-style net8.0+ TUnit Microsoft.Testing.Platform projects.";

    public static string NoBuildMissingTargetAssembly(CliLanguage lang, string targetPath) => IsTurkish(lang)
        ? $"--no-build verildi ancak derlenmiş test derlemesi bulunamadı: '{targetPath}'."
        : $"--no-build was specified, but the built test assembly was not found: '{targetPath}'.";

    public static string BuildFailed(CliLanguage lang, int exitCode, string projectPath) => IsTurkish(lang)
        ? $"Test projesi derlenemedi (çıkış kodu {exitCode}): '{projectPath}'."
        : $"Failed to build test project (exit code {exitCode}): '{projectPath}'.";

    public static string BuildMissingTargetPath(CliLanguage lang, string targetPath) => IsTurkish(lang)
        ? $"Derleme tamamlandı ancak TargetPath bulunamadı: '{targetPath}'."
        : $"Build completed, but TargetPath was not found: '{targetPath}'.";

    public static string MsBuildJsonParseFailed(CliLanguage lang) => IsTurkish(lang)
        ? "MSBuild özellik çıktısı JSON biçiminde ayrıştırılamadı."
        : "Could not parse MSBuild property output as JSON.";

    public static string MsBuildJsonMissingProperties(CliLanguage lang) => IsTurkish(lang)
        ? "MSBuild JSON çıktısında 'Properties' nesnesi bulunamadı."
        : "MSBuild JSON output did not contain a 'Properties' object.";

    public static string MsBuildJsonInvalid(CliLanguage lang) => IsTurkish(lang)
        ? "MSBuild JSON çıktısı geçersiz."
        : "Invalid MSBuild JSON output.";

    // StartupHookSupport
    public static string StartupHookNotFound(CliLanguage lang, string hookFileName) => IsTurkish(lang)
        ? $"VSTest kültür başlangıç kancası ({hookFileName}) bulunamadı."
        : $"VSTest culture startup hook ({hookFileName}) was not found.";

    public static string StartupHookSearchedPaths(CliLanguage lang, IEnumerable<string> candidates) => IsTurkish(lang)
        ? $"Aranan yollar:{Environment.NewLine}{string.Join(Environment.NewLine, candidates)}"
        : $"Searched paths:{Environment.NewLine}{string.Join(Environment.NewLine, candidates)}";

    public static string StartupHookMarkerMissing(CliLanguage lang, string expectedCulture) => IsTurkish(lang)
        ? $"'{expectedCulture}' kültürü için DOTNET_STARTUP_HOOKS gerçek testhost sürecinde çalıştığını kanıtlayamadı (testhost marker dosyası oluşmadı)."
        : $"DOTNET_STARTUP_HOOKS did not confirm execution inside a real testhost process for culture '{expectedCulture}' (testhost marker file was not created).";

    public static string StartupHookMarkerReadError(CliLanguage lang, string expectedCulture, string markerFilePath) => IsTurkish(lang)
        ? $"'{expectedCulture}' kültürü için testhost marker dosyası okunamadı: '{markerFilePath}'."
        : $"Could not read testhost marker file for culture '{expectedCulture}': '{markerFilePath}'.";

    public static string StartupHookReportedError(CliLanguage lang, string expectedCulture, string? error) => IsTurkish(lang)
        ? $"testhost başlangıç kancası '{expectedCulture}' kültürünü uygularken hata bildirdi: {error ?? "bilinmeyen hata"}"
        : $"testhost startup hook reported an error while applying culture '{expectedCulture}': {error ?? "unknown error"}";

    public static string StartupHookNonTestHost(CliLanguage lang, string host, string entryAssembly) => IsTurkish(lang)
        ? $"Başlangıç kancası işaretçisi gerçek bir testhost sürecine ait değil (host='{host}', entry='{entryAssembly}')."
        : $"Startup hook marker does not belong to a real testhost process (host='{host}', entry='{entryAssembly}').";

    public static string StartupHookTargetProcessMarkerMissing(CliLanguage lang, string expectedCulture, string targetAssemblyName) => IsTurkish(lang)
        ? $"'{expectedCulture}' kültürü için DOTNET_STARTUP_HOOKS hedef test sürecinde ('{targetAssemblyName}') çalıştığını kanıtlayamadı (kanca işaret dosyası oluşmadı)."
        : $"DOTNET_STARTUP_HOOKS did not confirm execution inside the target test process ('{targetAssemblyName}') for culture '{expectedCulture}' (startup hook marker file was not created).";

    public static string StartupHookWrongTargetProcess(
        CliLanguage lang,
        string expectedTargetPath,
        string actualEntryAssembly,
        string actualEntryAssemblyPath) => IsTurkish(lang)
        ? $"Başlangıç kancası işaretçisi beklenen hedef test sürecine ait değil (beklenen='{expectedTargetPath}', gerçekleşen entry='{actualEntryAssembly}', yol='{actualEntryAssemblyPath}')."
        : $"Startup hook marker does not match the expected target test process (expected='{expectedTargetPath}', actual entry='{actualEntryAssembly}', path='{actualEntryAssemblyPath}').";

    public static string StartupHookTargetProcessReportedError(CliLanguage lang, string expectedCulture, string targetAssemblyName, string? error) => IsTurkish(lang)
        ? $"Hedef test süreci ('{targetAssemblyName}') başlangıç kancası '{expectedCulture}' kültürünü uygularken hata bildirdi: {error ?? "bilinmeyen hata"}"
        : $"Target test process ('{targetAssemblyName}') startup hook reported an error while applying culture '{expectedCulture}': {error ?? "unknown error"}";

    public static string StartupHookTargetProcessCultureMismatch(
        CliLanguage lang,
        string expectedCulture,
        string targetAssemblyName,
        string expectedName,
        string currentCulture,
        string currentUiCulture,
        string defaultCulture,
        string defaultUiCulture) => IsTurkish(lang)
        ? $"Hedef test süreci ('{targetAssemblyName}') içinde beklenen '{expectedCulture}' kültürü doğrulanamadı: Beklenen='{expectedName}', CurrentCulture='{currentCulture}', CurrentUICulture='{currentUiCulture}', DefaultThreadCurrentCulture='{defaultCulture}', DefaultThreadCurrentUICulture='{defaultUiCulture}'."
        : $"Could not verify expected culture '{expectedCulture}' inside target test process ('{targetAssemblyName}'): Expected='{expectedName}', CurrentCulture='{currentCulture}', CurrentUICulture='{currentUiCulture}', DefaultThreadCurrentCulture='{defaultCulture}', DefaultThreadCurrentUICulture='{defaultUiCulture}'.";

    public static string StartupHookCultureMismatch(
        CliLanguage lang,
        string expectedCulture,
        string expectedName,
        string currentCulture,
        string currentUiCulture,
        string defaultCulture,
        string defaultUiCulture) => IsTurkish(lang)
        ? $"testhost içinde beklenen '{expectedCulture}' kültürü doğrulanamadı: Beklenen='{expectedName}', CurrentCulture='{currentCulture}', CurrentUICulture='{currentUiCulture}', DefaultThreadCurrentCulture='{defaultCulture}', DefaultThreadCurrentUICulture='{defaultUiCulture}'."
        : $"Could not verify expected culture '{expectedCulture}' inside testhost: Expected='{expectedName}', CurrentCulture='{currentCulture}', CurrentUICulture='{currentUiCulture}', DefaultThreadCurrentCulture='{defaultCulture}', DefaultThreadCurrentUICulture='{defaultUiCulture}'.";

    // XunitXmlParser & TrxParser
    public static string ReportFileNotCreated(CliLanguage lang, string reportKind, string culture, string path) => IsTurkish(lang)
        ? $"'{culture}' kültürü için {reportKind} raporu oluşturulmadı: '{path}'."
        : $"{reportKind} report was not created for culture '{culture}': '{path}'.";

    public static string ReportFileReadError(CliLanguage lang, string reportKind, string culture, string path) => IsTurkish(lang)
        ? $"'{culture}' kültürü için {reportKind} raporu okunamadı: '{path}'."
        : $"Could not read {reportKind} report for culture '{culture}': '{path}'.";

    public static string ReportFileEmpty(CliLanguage lang, string reportKind, string culture, string path) => IsTurkish(lang)
        ? $"'{culture}' kültürü için {reportKind} raporu boş: '{path}'."
        : $"{reportKind} report is empty for culture '{culture}': '{path}'.";

    public static string ReportInvalidXml(CliLanguage lang, string reportKind, string culture) => IsTurkish(lang)
        ? $"'{culture}' kültürü için {reportKind} raporu geçersiz XML içeriyor."
        : $"{reportKind} report contains invalid XML for culture '{culture}'.";

    public static string ReportMissingElement(CliLanguage lang, string reportKind, string culture, string elementName) => IsTurkish(lang)
        ? $"'{culture}' kültürü için {reportKind} raporunda <{elementName}> öğesi bulunamadı."
        : $"{reportKind} report for culture '{culture}' is missing the <{elementName}> element.";

    // CultureGuardOrchestrator
    public static string EmptyTestSuite(CliLanguage lang, string culture) => IsTurkish(lang)
        ? $"'{culture}' kültüründe çalıştırılan test sayısı 0 (boş test kümesi)."
        : $"Zero tests were executed for culture '{culture}' (empty test suite).";

    public static string CommandDetail(CliLanguage lang, string commandLine) => IsTurkish(lang)
        ? $"Komut: {commandLine}"
        : $"Command: {commandLine}";

    public static string ExitCodeDetail(CliLanguage lang, int exitCode) => IsTurkish(lang)
        ? $"Çıkış kodu: {exitCode}"
        : $"Exit code: {exitCode}";

    public static string VsTestCultureApplyFailed(CliLanguage lang, string culture, int exitCode) => IsTurkish(lang)
        ? $"VSTest çalıştırıcısı '{culture}' kültürünü uygulayamadı (çıkış kodu {exitCode})."
        : $"VSTest runner could not apply culture '{culture}' (exit code {exitCode}).";

    public static string VsTestTrxMissing(CliLanguage lang, string culture, int passNumber, string resultsDir) => IsTurkish(lang)
        ? $"'{culture}' (tur {passNumber}) için TRX raporu oluşmadı: '{resultsDir}'."
        : $"TRX report was not created for culture '{culture}' (pass {passNumber}): '{resultsDir}'.";

    public static string VsTestRunnerError(CliLanguage lang, string culture, int passNumber) => IsTurkish(lang)
        ? $"'{culture}' (tur {passNumber}) sırasında VSTest çalıştırıcı hatası oluştu."
        : $"VSTest runner error occurred for culture '{culture}' (pass {passNumber}).";

    public static string VsTestUnexpectedExitCode(CliLanguage lang, string culture, int passNumber, int exitCode) => IsTurkish(lang)
        ? $"'{culture}' (tur {passNumber}) VSTest çalıştırıcısı başarısız test olmadığı halde çıkış kodu {exitCode} döndürdü."
        : $"VSTest runner exited with code {exitCode} for culture '{culture}' (pass {passNumber}) despite having no failed tests.";

    public static string TUnitCultureApplyFailed(CliLanguage lang, string culture, int exitCode) => IsTurkish(lang)
        ? $"TUnit Microsoft.Testing.Platform çalıştırıcısı '{culture}' kültürünü uygulayamadı (çıkış kodu {exitCode})."
        : $"TUnit Microsoft.Testing.Platform runner could not apply culture '{culture}' (exit code {exitCode}).";

    public static string TUnitTrxMissing(CliLanguage lang, string culture, int passNumber, string resultsDir) => IsTurkish(lang)
        ? $"'{culture}' (tur {passNumber}) için TUnit TRX raporu oluşmadı: '{resultsDir}'."
        : $"TUnit TRX report was not created for culture '{culture}' (pass {passNumber}): '{resultsDir}'.";

    public static string TUnitRunnerError(CliLanguage lang, string culture, int passNumber) => IsTurkish(lang)
        ? $"'{culture}' (tur {passNumber}) sırasında TUnit Microsoft.Testing.Platform çalıştırıcı hatası oluştu."
        : $"TUnit Microsoft.Testing.Platform runner error occurred for culture '{culture}' (pass {passNumber}).";

    public static string TUnitRunnerErrorExitCode(CliLanguage lang, string culture, int passNumber, int exitCode) => IsTurkish(lang)
        ? $"'{culture}' (tur {passNumber}) sırasında TUnit Microsoft.Testing.Platform çalıştırıcısı hata kodu {exitCode} ile sonlandı."
        : $"TUnit Microsoft.Testing.Platform runner exited with error code {exitCode} for culture '{culture}' (pass {passNumber}).";

    public static string TUnitUnexpectedExitCode(CliLanguage lang, string culture, int passNumber, int exitCode) => IsTurkish(lang)
        ? $"'{culture}' (tur {passNumber}) TUnit çalıştırıcısı başarısız test olmadığı halde çıkış kodu {exitCode} döndürdü."
        : $"TUnit runner exited with code {exitCode} for culture '{culture}' (pass {passNumber}) despite having no failed tests.";

    public static string XunitCultureApplyFailed(CliLanguage lang, string culture, int exitCode) => IsTurkish(lang)
        ? $"xUnit v3 çalıştırıcısı '{culture}' kültürünü uygulayamadı (çıkış kodu {exitCode})."
        : $"xUnit v3 runner could not apply culture '{culture}' (exit code {exitCode}).";

    public static string XunitXmlMissingNonZeroExit(CliLanguage lang, string culture, int passNumber, int exitCode) => IsTurkish(lang)
        ? $"'{culture}' (tur {passNumber}) için test çalıştırıcısı çıkış kodu {exitCode} ile bitti ve XML raporu üretmedi."
        : $"Test runner exited with code {exitCode} for culture '{culture}' (pass {passNumber}) without producing an XML report.";

    public static string XunitXmlMissingZeroExit(CliLanguage lang, string culture, int passNumber, string xmlOutputPath) => IsTurkish(lang)
        ? $"'{culture}' (tur {passNumber}) çalıştırıldı ancak beklenen XML raporu oluşmadı: '{xmlOutputPath}'."
        : $"Test run completed for culture '{culture}' (pass {passNumber}), but the expected XML report was not created: '{xmlOutputPath}'.";

    public static string XunitRunnerError(CliLanguage lang, string culture, int passNumber) => IsTurkish(lang)
        ? $"'{culture}' (tur {passNumber}) sırasında xUnit çalıştırıcı/derleme hatası oluştu."
        : $"xUnit runner/assembly error occurred for culture '{culture}' (pass {passNumber}).";

    public static string XunitUnexpectedExitCode(CliLanguage lang, string culture, int passNumber, int exitCode) => IsTurkish(lang)
        ? $"'{culture}' (tur {passNumber}) çalıştırıcısı başarısız test olmadığı halde çıkış kodu {exitCode} döndürdü."
        : $"Test runner exited with code {exitCode} for culture '{culture}' (pass {passNumber}) despite having no failed tests.";
}
