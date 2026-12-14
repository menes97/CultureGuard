using Xunit;

namespace CultureGuard.SampleTests;

public sealed class StringCasingTests
{
    [Fact]
    public void ToUpper_File_Expects_FILE_FailsInTurkish()
    {
        // Classic Turkish-I bug: "file".ToUpper() returns "FİLE" under tr-TR.
        string actual = "file".ToUpper();
        Assert.Equal("FILE", actual);
    }

    [Fact]
    public void ToUpperInvariant_File_Expects_FILE_PassesEverywhere()
    {
        // Safe invariant control: passes under en-US, tr-TR, de-DE, and ar-SA.
        string actual = "file".ToUpperInvariant();
        Assert.Equal("FILE", actual);
    }
}
