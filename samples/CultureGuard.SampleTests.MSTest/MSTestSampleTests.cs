using System.Globalization;
using Microsoft.VisualStudio.TestTools.UnitTesting;

[assembly: DoNotParallelize]

namespace CultureGuard.SampleTests.MSTest;

[TestClass]
public sealed class MSTestSampleTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task CultureProof_Applies_Current_UI_And_DefaultThread_Cultures()
    {
        CultureInfo current = CultureInfo.CurrentCulture;
        CultureInfo currentUi = CultureInfo.CurrentUICulture;
        CultureInfo? defaultCurrent = CultureInfo.DefaultThreadCurrentCulture;
        CultureInfo? defaultUi = CultureInfo.DefaultThreadCurrentUICulture;

        (string workerCurrent, string workerUi) = await Task.Run(() =>
            (CultureInfo.CurrentCulture.Name, CultureInfo.CurrentUICulture.Name));

        TestContext.WriteLine($"CurrentCulture={current.Name}");
        TestContext.WriteLine($"CurrentUICulture={currentUi.Name}");
        TestContext.WriteLine($"DefaultThreadCurrentCulture={defaultCurrent?.Name ?? "<null>"}");
        TestContext.WriteLine($"DefaultThreadCurrentUICulture={defaultUi?.Name ?? "<null>"}");
        TestContext.WriteLine($"WorkerCurrentCulture={workerCurrent}");
        TestContext.WriteLine($"WorkerCurrentUICulture={workerUi}");

        Assert.IsFalse(string.IsNullOrWhiteSpace(current.Name));
        Assert.IsTrue(string.Equals(current.Name, currentUi.Name, StringComparison.OrdinalIgnoreCase));
        Assert.IsNotNull(defaultCurrent);
        Assert.IsNotNull(defaultUi);
        Assert.IsTrue(string.Equals(current.Name, defaultCurrent!.Name, StringComparison.OrdinalIgnoreCase));
        Assert.IsTrue(string.Equals(current.Name, defaultUi!.Name, StringComparison.OrdinalIgnoreCase));
        Assert.IsTrue(string.Equals(current.Name, workerCurrent, StringComparison.OrdinalIgnoreCase));
        Assert.IsTrue(string.Equals(current.Name, workerUi, StringComparison.OrdinalIgnoreCase));

        switch (current.Name)
        {
            case "en-US":
                Assert.AreEqual("FILE", "file".ToUpper());
                Assert.AreEqual("12.50", 12.5m.ToString("0.00"));
                break;
            case "tr-TR":
                Assert.AreEqual("F\u0130LE", "file".ToUpper());
                Assert.AreEqual("12,50", 12.5m.ToString("0.00"));
                break;
            case "de-DE":
                Assert.AreEqual("FILE", "file".ToUpper());
                Assert.AreEqual("12,50", 12.5m.ToString("0.00"));
                break;
            case "th-TH":
                Assert.AreEqual("2559", new DateTime(2016, 1, 1).ToString("yyyy"));
                break;
            case "ar-SA":
                Assert.AreEqual("FILE", "file".ToUpper());
                break;
        }
    }

    [TestMethod]
    public void ToUpper_File_Expects_FILE_FailsInTurkish()
    {
        string actual = "file".ToUpper();
        Assert.AreEqual("FILE", actual);
    }

    [TestMethod]
    public void ToUpperInvariant_File_Expects_FILE_PassesEverywhere()
    {
        string actual = "file".ToUpperInvariant();
        Assert.AreEqual("FILE", actual);
    }

    [TestMethod]
    public void Decimal_ToString_ExpectsDotSeparator_FailsInCommaCultures()
    {
        string formatted = 12.5m.ToString("0.00");
        Assert.AreEqual("12.50", formatted);
    }

    [TestMethod]
    [DataRow("3.14", 3.14)]
    [DataRow("10.5", 10.5)]
    public void Decimal_Parse_WithoutCulture_FailsInCommaCultures(string input, double expected)
    {
        decimal parsed = decimal.Parse(input);
        Assert.AreEqual((decimal)expected, parsed);
    }

    [TestMethod]
    [DataRow("0.01")]
    [DataRow("0,01")]
    public void Quoted_String_Inputs_Stay_Distinct(string input)
    {
        Assert.IsFalse(string.IsNullOrWhiteSpace(input));
    }

    [TestMethod]
    public void AlwaysFailing_Control()
    {
        string actual = "always-different-value";
        Assert.AreEqual("expected-value", actual);
    }

    [TestMethod]
    [Ignore("Kasıtlı atlanan kontrol testi")]
    public void Skipped_Control()
    {
        Assert.Fail("This test should be skipped.");
    }
}
