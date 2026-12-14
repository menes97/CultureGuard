using System.Globalization;
using Xunit;

namespace CultureGuard.SampleTests;

public sealed class DecimalFormattingTests
{
    [Fact]
    public void Decimal_ToString_ExpectsDotSeparator_FailsInCommaCultures()
    {
        // Passes under en-US (and dot-decimal cultures); fails under tr-TR and de-DE ("12,50").
        string formatted = 12.5m.ToString("0.00");
        Assert.Equal("12.50", formatted);
    }

    [Fact]
    public void Decimal_ToString_InvariantCulture_PassesEverywhere()
    {
        string formatted = 12.5m.ToString("0.00", CultureInfo.InvariantCulture);
        Assert.Equal("12.50", formatted);
    }

    [Theory]
    [InlineData("3.14", 3.14)]
    [InlineData("10.5", 10.5)]
    public void Decimal_Parse_WithoutCulture_FailsInCommaCultures(string input, double expected)
    {
        // Under tr-TR and de-DE, '.' is treated as thousands separator -> parses as 314 / 105.
        decimal parsed = decimal.Parse(input);
        Assert.Equal((decimal)expected, parsed);
    }

    [Theory]
    [InlineData("3.14", 3.14)]
    [InlineData("10.5", 10.5)]
    public void Decimal_Parse_InvariantCulture_PassesEverywhere(string input, double expected)
    {
        decimal parsed = decimal.Parse(input, CultureInfo.InvariantCulture);
        Assert.Equal((decimal)expected, parsed);
    }
}
