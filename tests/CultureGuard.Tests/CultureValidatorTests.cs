using CultureGuard.Cli;
using CultureGuard.Core;
using CultureGuard.Models;
using Xunit;

namespace CultureGuard.Tests;

public sealed class CultureValidatorTests
{
    [Fact]
    public void ValidateAndNormalize_DefaultCultures_SucceedsAndNormalizesCasing()
    {
        IReadOnlyList<string> result = CultureValidator.ValidateAndNormalize(
            ["en-us", "TR-TR", "de-DE", "ar-sa", "TH-th", "en-US"],
            _ => null);

        Assert.Equal<string>(["en-US", "tr-TR", "de-DE", "ar-SA", "th-TH"], result);
    }

    [Fact]
    public void ValidateAndNormalize_InvariantCulture_AllowedEvenInInvariantMode()
    {
        IReadOnlyList<string> result = CultureValidator.ValidateAndNormalize(
            ["invariant"],
            key => key == "DOTNET_SYSTEM_GLOBALIZATION_INVARIANT" ? "1" : null);

        Assert.Equal("invariant", Assert.Single(result));
    }

    [Fact]
    public void ValidateAndNormalize_NonInvariantInInvariantMode_ThrowsUnapplicableCulture()
    {
        CultureGuardException ex = Assert.Throws<CultureGuardException>(() =>
            CultureValidator.ValidateAndNormalize(
                ["tr-TR"],
                key => key == "DOTNET_SYSTEM_GLOBALIZATION_INVARIANT" ? "true" : null));

        Assert.Equal(CultureGuardErrorCode.UnapplicableCulture, ex.Code);
    }

    [Theory]
    [InlineData("xx-INVALID")]
    [InlineData("not a culture")]
    [InlineData("tr_TR")]
    [InlineData("zz-ZZ")]
    [InlineData("")]
    public void ValidateAndNormalize_InvalidOrUnknownCulture_ThrowsUnapplicableCulture(string invalidCulture)
    {
        CultureGuardException ex = Assert.Throws<CultureGuardException>(() =>
            CultureValidator.ValidateAndNormalize([invalidCulture], _ => null));

        Assert.Equal(CultureGuardErrorCode.UnapplicableCulture, ex.Code);
    }

    [Fact]
    public void ValidateAndNormalize_EmptyList_ThrowsUnapplicableCulture()
    {
        CultureGuardException ex = Assert.Throws<CultureGuardException>(() =>
            CultureValidator.ValidateAndNormalize([], _ => null));

        Assert.Equal(CultureGuardErrorCode.UnapplicableCulture, ex.Code);
        Assert.Contains("At least one valid culture", ex.Message);

        CultureGuardException trEx = Assert.Throws<CultureGuardException>(() =>
            CultureValidator.ValidateAndNormalize([], _ => null, CliLanguage.Tr));

        Assert.Equal(CultureGuardErrorCode.UnapplicableCulture, trEx.Code);
        Assert.Contains("En az bir geçerli kültür", trEx.Message);
    }
}
