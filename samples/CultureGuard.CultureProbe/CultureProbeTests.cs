using System.Globalization;
using Xunit;

namespace CultureGuard.CultureProbe;

public sealed class CultureProbeTests(ITestOutputHelper output)
{
    [Fact]
    public void Active_CurrentCulture_And_CurrentUICulture_Are_Applied_By_Xunit()
    {
        CultureInfo current = CultureInfo.CurrentCulture;
        CultureInfo currentUi = CultureInfo.CurrentUICulture;

        output.WriteLine($"CurrentCulture={current.Name}");
        output.WriteLine($"CurrentUICulture={currentUi.Name}");
        output.WriteLine($"DecimalSeparator={current.NumberFormat.NumberDecimalSeparator}");
        output.WriteLine($"UpperFile={"file".ToUpper()}");
        output.WriteLine($"Calendar={current.Calendar.GetType().Name}");

        Assert.False(string.IsNullOrWhiteSpace(current.Name));
        Assert.Equal(current.Name, currentUi.Name, StringComparer.OrdinalIgnoreCase);

        // Optional assertion target used during direct CLI verification (NEVER used to set culture).
        string? expected = Environment.GetEnvironmentVariable("CULTUREGUARD_EXPECT_CULTURE");
        if (!string.IsNullOrWhiteSpace(expected))
        {
            Assert.Equal(expected, current.Name, StringComparer.OrdinalIgnoreCase);
            Assert.Equal(expected, currentUi.Name, StringComparer.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void Runtime_Behavior_Matches_Active_Culture()
    {
        string cultureName = CultureInfo.CurrentCulture.Name;

        switch (cultureName)
        {
            case "en-US":
                Assert.Equal("FILE", "file".ToUpper());
                Assert.Equal("12.50", 12.5m.ToString("0.00"));
                break;

            case "tr-TR":
                Assert.Equal("F\u0130LE", "file".ToUpper());
                Assert.Equal("12,50", 12.5m.ToString("0.00"));
                break;

            case "de-DE":
                Assert.Equal("FILE", "file".ToUpper());
                Assert.Equal("12,50", 12.5m.ToString("0.00"));
                break;

            case "th-TH":
                Assert.Equal("2559", new DateTime(2016, 1, 1).ToString("yyyy"));
                break;
            case "ar-SA":
                Assert.Equal("ar-SA", CultureInfo.CurrentCulture.Name);
                Assert.Equal("ar-SA", CultureInfo.CurrentUICulture.Name);
                Assert.Equal("FILE", "file".ToUpper());
                break;
        }
    }
}
