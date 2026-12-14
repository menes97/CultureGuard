using System.Globalization;
using Xunit;

namespace CultureGuard.SampleTests;

public sealed class CalendarAndControlTests(ITestOutputHelper output)
{
    [Fact]
    public void Date_ToString_ExpectsGregorianYear_FailsInArabicSaudi()
    {
        // On Windows ICU, ar-SA defaults to UmAlQuraCalendar (Hijri year 1448 instead of 2026).
        DateTime date = new(2026, 12, 15);
        string formatted = date.ToString("yyyy-MM-dd");
        Assert.Equal("2026-12-15", formatted);
    }

    [Fact]
    public void CurrentCulture_And_CurrentUICulture_AreConsistent()
    {
        CultureInfo current = CultureInfo.CurrentCulture;
        CultureInfo currentUi = CultureInfo.CurrentUICulture;

        output.WriteLine($"CurrentCulture={current.Name}; CurrentUICulture={currentUi.Name}");
        Assert.False(string.IsNullOrWhiteSpace(current.Name));
        Assert.Equal(current.Name, currentUi.Name, StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public void AlwaysFailing_Control()
    {
        // Control test that fails in every culture (must be classified as AlwaysFailing, not CultureDependent).
        Assert.Equal(42, 41);
    }

    [Fact(Skip = "Kontrol amaçlı atlanan test — raporlama doğrulaması")]
    public void Skipped_Control()
    {
        Assert.True(false);
    }

    [Fact]
    public void OptIn_Flaky_Control()
    {
        // Deterministic pass by default. Only simulates pass-1 vs pass-2 inconsistency when explicitly requested via env var.
        string? markerPath = Environment.GetEnvironmentVariable("CULTUREGUARD_SIMULATE_FLAKY_FILE");
        if (string.IsNullOrWhiteSpace(markerPath))
        {
            Assert.True(true);
            return;
        }

        if (string.Equals(CultureInfo.CurrentCulture.Name, "tr-TR", StringComparison.OrdinalIgnoreCase))
        {
            if (!File.Exists(markerPath))
            {
                File.WriteAllText(markerPath, "failed-once");
                Assert.Fail("Simulated flaky failure on first tr-TR pass.");
            }
        }

        Assert.True(true);
    }
}
