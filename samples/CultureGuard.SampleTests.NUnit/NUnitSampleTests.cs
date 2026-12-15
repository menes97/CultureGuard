using System.Globalization;
using NUnit.Framework;

namespace CultureGuard.SampleTests.NUnit;

[TestFixture]
public sealed class NUnitSampleTests
{
    [Test]
    public async Task CultureProof_Applies_Current_UI_And_DefaultThread_Cultures()
    {
        CultureInfo current = CultureInfo.CurrentCulture;
        CultureInfo currentUi = CultureInfo.CurrentUICulture;
        CultureInfo? defaultCurrent = CultureInfo.DefaultThreadCurrentCulture;
        CultureInfo? defaultUi = CultureInfo.DefaultThreadCurrentUICulture;

        (string workerCurrent, string workerUi) = await Task.Run(() =>
            (CultureInfo.CurrentCulture.Name, CultureInfo.CurrentUICulture.Name));

        TestContext.Out.WriteLine($"CurrentCulture={current.Name}");
        TestContext.Out.WriteLine($"CurrentUICulture={currentUi.Name}");
        TestContext.Out.WriteLine($"DefaultThreadCurrentCulture={defaultCurrent?.Name ?? "<null>"}");
        TestContext.Out.WriteLine($"DefaultThreadCurrentUICulture={defaultUi?.Name ?? "<null>"}");
        TestContext.Out.WriteLine($"WorkerCurrentCulture={workerCurrent}");
        TestContext.Out.WriteLine($"WorkerCurrentUICulture={workerUi}");

        Assert.That(current.Name, Is.Not.Empty);
        Assert.That(currentUi.Name, Is.EqualTo(current.Name).IgnoreCase);
        Assert.That(defaultCurrent, Is.Not.Null);
        Assert.That(defaultUi, Is.Not.Null);
        Assert.That(defaultCurrent!.Name, Is.EqualTo(current.Name).IgnoreCase);
        Assert.That(defaultUi!.Name, Is.EqualTo(current.Name).IgnoreCase);
        Assert.That(workerCurrent, Is.EqualTo(current.Name).IgnoreCase);
        Assert.That(workerUi, Is.EqualTo(current.Name).IgnoreCase);

        switch (current.Name)
        {
            case "en-US":
                Assert.That("file".ToUpper(), Is.EqualTo("FILE"));
                Assert.That(12.5m.ToString("0.00"), Is.EqualTo("12.50"));
                break;
            case "tr-TR":
                Assert.That("file".ToUpper(), Is.EqualTo("F\u0130LE"));
                Assert.That(12.5m.ToString("0.00"), Is.EqualTo("12,50"));
                break;
            case "de-DE":
                Assert.That("file".ToUpper(), Is.EqualTo("FILE"));
                Assert.That(12.5m.ToString("0.00"), Is.EqualTo("12,50"));
                break;
            case "th-TH":
                Assert.That(new DateTime(2016, 1, 1).ToString("yyyy"), Is.EqualTo("2559"));
                break;
            case "ar-SA":
                Assert.That("file".ToUpper(), Is.EqualTo("FILE"));
                break;
        }
    }

    [Test]
    public void ToUpper_File_Expects_FILE_FailsInTurkish()
    {
        string actual = "file".ToUpper();
        Assert.That(actual, Is.EqualTo("FILE"));
    }

    [Test]
    public void ToUpperInvariant_File_Expects_FILE_PassesEverywhere()
    {
        string actual = "file".ToUpperInvariant();
        Assert.That(actual, Is.EqualTo("FILE"));
    }

    [Test]
    public void Decimal_ToString_ExpectsDotSeparator_FailsInCommaCultures()
    {
        string formatted = 12.5m.ToString("0.00");
        Assert.That(formatted, Is.EqualTo("12.50"));
    }

    [TestCase("3.14", 3.14)]
    [TestCase("10.5", 10.5)]
    public void Decimal_Parse_WithoutCulture_FailsInCommaCultures(string input, double expected)
    {
        decimal parsed = decimal.Parse(input);
        Assert.That(parsed, Is.EqualTo((decimal)expected));
    }

    [TestCase("0.01")]
    [TestCase("0,01")]
    public void Quoted_String_Inputs_Stay_Distinct(string input)
    {
        Assert.That(input, Is.Not.Empty);
    }

    [Test]
    public void AlwaysFailing_Control()
    {
        string actual = "always-different-value";
        Assert.That(actual, Is.EqualTo("expected-value"));
    }

    [Test]
    [Ignore("Kasıtlı atlanan kontrol testi")]
    public void Skipped_Control()
    {
        Assert.Pass();
    }
}
