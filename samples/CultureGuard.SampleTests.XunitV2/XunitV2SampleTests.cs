using System.Globalization;
using Xunit;
using Xunit.Abstractions;

namespace CultureGuard.SampleTests.XunitV2;

public sealed class XunitV2SampleTests(ITestOutputHelper output)
{
    [Fact]
    public async Task CultureProof_Applies_Current_UI_And_DefaultThread_Cultures()
    {
        CultureInfo current = CultureInfo.CurrentCulture;
        CultureInfo currentUi = CultureInfo.CurrentUICulture;
        CultureInfo? defaultCurrent = CultureInfo.DefaultThreadCurrentCulture;
        CultureInfo? defaultUi = CultureInfo.DefaultThreadCurrentUICulture;

        (string workerCurrent, string workerUi) = await Task.Run(() =>
            (CultureInfo.CurrentCulture.Name, CultureInfo.CurrentUICulture.Name));

        output.WriteLine($"CurrentCulture={current.Name}");
        output.WriteLine($"CurrentUICulture={currentUi.Name}");
        output.WriteLine($"DefaultThreadCurrentCulture={defaultCurrent?.Name ?? "<null>"}");
        output.WriteLine($"DefaultThreadCurrentUICulture={defaultUi?.Name ?? "<null>"}");
        output.WriteLine($"WorkerCurrentCulture={workerCurrent}");
        output.WriteLine($"WorkerCurrentUICulture={workerUi}");

        Assert.False(string.IsNullOrWhiteSpace(current.Name));
        Assert.Equal(current.Name, currentUi.Name, StringComparer.OrdinalIgnoreCase);
        Assert.NotNull(defaultCurrent);
        Assert.NotNull(defaultUi);
        Assert.Equal(current.Name, defaultCurrent!.Name, StringComparer.OrdinalIgnoreCase);
        Assert.Equal(current.Name, defaultUi!.Name, StringComparer.OrdinalIgnoreCase);
        Assert.Equal(current.Name, workerCurrent, StringComparer.OrdinalIgnoreCase);
        Assert.Equal(current.Name, workerUi, StringComparer.OrdinalIgnoreCase);

        switch (current.Name)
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
                Assert.Equal("FILE", "file".ToUpper());
                break;
        }
    }

    [Fact]
    public void ToUpper_File_Expects_FILE_FailsInTurkish()
    {
        string actual = "file".ToUpper();
        Assert.Equal("FILE", actual);
    }

    [Fact]
    public void ToUpperInvariant_File_Expects_FILE_PassesEverywhere()
    {
        string actual = "file".ToUpperInvariant();
        Assert.Equal("FILE", actual);
    }

    [Fact]
    public void Decimal_ToString_ExpectsDotSeparator_FailsInCommaCultures()
    {
        string formatted = 12.5m.ToString("0.00");
        Assert.Equal("12.50", formatted);
    }

    [Theory]
    [InlineData("3.14", 3.14)]
    [InlineData("10.5", 10.5)]
    public void Decimal_Parse_WithoutCulture_FailsInCommaCultures(string input, double expected)
    {
        decimal parsed = decimal.Parse(input);
        Assert.Equal((decimal)expected, parsed);
    }

    [Theory]
    [InlineData("0.01")]
    [InlineData("0,01")]
    public void Quoted_String_Inputs_Stay_Distinct(string input)
    {
        Assert.False(string.IsNullOrWhiteSpace(input));
    }

    [Fact]
    public void AlwaysFailing_Control()
    {
        string actual = "always-different-value";
        Assert.Equal("expected-value", actual);
    }

    [Fact(Skip = "Kasıtlı atlanan kontrol testi")]
    public void Skipped_Control()
    {
        Assert.True(true);
    }
}
