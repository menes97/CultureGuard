using CultureGuard.Models;

namespace CultureGuard.Cli;

public static class CliParser
{
    public const string ToolVersion = "0.2.0-preview.1";

    public static CliOptions Parse(string[] args)
    {
        if (args.Length == 0)
        {
            return new CliOptions(
                ProjectPath: string.Empty,
                Cultures: CliOptions.DefaultCultures,
                Configuration: "Debug",
                TargetFramework: null,
                JsonOutputPath: null,
                NoBuild: false,
                NoRerun: false,
                Verbose: false,
                TimeoutSeconds: 120,
                ShowHelp: true,
                ShowVersion: false);
        }

        string? projectPath = null;
        List<string>? cultures = null;
        string configuration = "Debug";
        string? targetFramework = null;
        string? jsonOutputPath = null;
        bool noBuild = false;
        bool noRerun = false;
        bool verbose = false;
        int timeoutSeconds = 120;
        bool showHelp = false;
        bool showVersion = false;

        for (int i = 0; i < args.Length; i++)
        {
            string arg = args[i];

            switch (arg)
            {
                case "-h":
                case "--help":
                case "-?":
                    showHelp = true;
                    break;

                case "--version":
                    showVersion = true;
                    break;

                case "-p":
                case "--project":
                    projectPath = ReadRequiredValue(args, ref i, arg);
                    break;

                case "--cultures":
                {
                    string raw = ReadRequiredValue(args, ref i, arg);
                    cultures ??= [];
                    foreach (string part in raw.Split(',', StringSplitOptions.TrimEntries))
                    {
                        if (string.IsNullOrWhiteSpace(part))
                        {
                            throw new CultureGuardException(
                                CultureGuardErrorCode.InvalidArguments,
                                $"--cultures boş kültür öğesi içeremez: '{raw}'.");
                        }

                        cultures.Add(part);
                    }
                    break;
                }

                case "-c":
                case "--configuration":
                    configuration = ReadRequiredValue(args, ref i, arg);
                    break;

                case "-f":
                case "--framework":
                    targetFramework = ReadRequiredValue(args, ref i, arg);
                    break;

                case "--json":
                    jsonOutputPath = ReadRequiredValue(args, ref i, arg);
                    break;

                case "--no-build":
                    noBuild = true;
                    break;

                case "--no-rerun":
                    noRerun = true;
                    break;

                case "-v":
                case "--verbose":
                    verbose = true;
                    break;

                case "--timeout":
                {
                    string rawTimeout = ReadRequiredValue(args, ref i, arg);
                    if (!int.TryParse(rawTimeout, out timeoutSeconds) || timeoutSeconds <= 0)
                    {
                        throw new CultureGuardException(
                            CultureGuardErrorCode.InvalidArguments,
                            $"--timeout pozitif tam sayı (saniye) olmalıdır: '{rawTimeout}'.");
                    }
                    break;
                }

                default:
                    if (arg.StartsWith('-'))
                    {
                        throw new CultureGuardException(
                            CultureGuardErrorCode.InvalidArguments,
                            $"Bilinmeyen seçenek: '{arg}'. Kullanım için --help çalıştırın.");
                    }

                    if (projectPath is not null)
                    {
                        throw new CultureGuardException(
                            CultureGuardErrorCode.InvalidArguments,
                            $"Birden fazla proje yolu verildi ('{projectPath}' ve '{arg}'). İlk sürüm tek proje destekler.");
                    }

                    projectPath = arg;
                    break;
            }
        }

        if (showHelp || showVersion)
        {
            return new CliOptions(
                ProjectPath: projectPath ?? string.Empty,
                Cultures: cultures ?? CliOptions.DefaultCultures,
                Configuration: configuration,
                TargetFramework: targetFramework,
                JsonOutputPath: jsonOutputPath,
                NoBuild: noBuild,
                NoRerun: noRerun,
                Verbose: verbose,
                TimeoutSeconds: timeoutSeconds,
                ShowHelp: showHelp,
                ShowVersion: showVersion);
        }

        if (string.IsNullOrWhiteSpace(projectPath))
        {
            throw new CultureGuardException(
                CultureGuardErrorCode.InvalidArguments,
                "Test projesi yolu (.csproj) belirtilmedi. Kullanım: cultureguard <proje.csproj> [seçenekler]");
        }

        IReadOnlyList<string> effectiveCultures = cultures is { Count: > 0 }
            ? cultures
            : CliOptions.DefaultCultures;

        return new CliOptions(
            ProjectPath: projectPath,
            Cultures: effectiveCultures,
            Configuration: configuration,
            TargetFramework: targetFramework,
            JsonOutputPath: jsonOutputPath,
            NoBuild: noBuild,
            NoRerun: noRerun,
            Verbose: verbose,
            TimeoutSeconds: timeoutSeconds,
            ShowHelp: false,
            ShowVersion: false);
    }

    private static string ReadRequiredValue(string[] args, ref int index, string optionName)
    {
        if (index + 1 >= args.Length)
        {
            throw new CultureGuardException(
                CultureGuardErrorCode.InvalidArguments,
                $"'{optionName}' seçeneği bir değer gerektirir.");
        }

        index++;
        string value = args[index];
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new CultureGuardException(
                CultureGuardErrorCode.InvalidArguments,
                $"'{optionName}' seçeneği için boş değer verilemez.");
        }

        return value;
    }

    public static string GetHelpText() =>
        """
        CultureGuard — xUnit v3 CLI ve klasik VSTest (xUnit v2, NUnit, MSTest; net8.0+) testlerini çoklu kültürde ayrı süreçlerde doğrulama aracı (.NET 10)

        Kullanım:
          cultureguard <TestProject.csproj> [seçenekler]
          dotnet run --project CultureGuard/src/CultureGuard -- <TestProject.csproj> [seçenekler]

        Desteklenen test projeleri:
          - xUnit v3 yerel CLI çalıştırıcısı (<OutputType>Exe</OutputType>)
          - SDK tabanlı net8.0+ Microsoft.NET.Test.Sdk kullanan klasik VSTest projeleri (xUnit v2, NUnit, MSTest; TRX + DOTNET_STARTUP_HOOKS)

        Seçenekler:
          -p, --project <yol>          Test projesi (.csproj)
          --cultures <liste>           Virgülle ayrılmış kültür listesi (varsayılan: en-US,tr-TR,de-DE,ar-SA)
          -c, --configuration <ad>     Derleme yapılandırması (varsayılan: Debug)
          -f, --framework <tfm>        Hedef framework (tek hedef framework kapsamı)
          --json <yol|->               JSON raporu dosyaya (veya '-' ile stdout'a) yaz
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
        """;
}
