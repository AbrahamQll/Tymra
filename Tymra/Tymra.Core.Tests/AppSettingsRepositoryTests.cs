using System;
using System.Globalization;
using Tymra.Core;
using Xunit;

namespace Tymra.Core.Tests;

public class AppSettingsRepositoryTests
{
    [Fact]
    public void StringAndIntSettings_RoundTripDefaultsAndUpsertsCorrectly()
    {
        using var db = TestDatabase.Create("settings");
        var repo = new AppSettingsRepository(db.DbPath);

        Assert.Equal("fallback", repo.GetSetting("MissingKey", "fallback"));
        Assert.Equal(42, repo.GetIntSetting("MissingInt", 42));

        repo.SetSetting("Theme", "Dark");
        Assert.Equal("Dark", repo.GetSetting("Theme"));

        repo.SetSetting("Theme", "Light");
        Assert.Equal("Light", repo.GetSetting("Theme"));

        repo.SetSetting("NullVal", null!);
        Assert.Equal("", repo.GetSetting("NullVal", "fallback"));

        repo.SetIntSetting("Gain", 125);
        Assert.Equal(125, repo.GetIntSetting("Gain"));

        // Non-numeric string returns defaultValue from GetIntSetting
        repo.SetSetting("NotAnInt", "abc");
        Assert.Equal(99, repo.GetIntSetting("NotAnInt", 99));
    }

    [Theory]
    [InlineData("sv-SE")]
    [InlineData("fi-FI")]
    public void IntSettings_NegativeValuesUnderUnicodeMinusCultures_RoundTripInvariantly(string cultureName)
    {
        using var db = TestDatabase.Create("settings_culture");
        var repo = new AppSettingsRepository(db.DbPath);

        var prevCulture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);

            repo.SetIntSetting("OffsetSeconds", -42);

            // Must be stored using ASCII '-' (not Unicode U+2212 '−') and parsed invariantly
            Assert.Equal("-42", repo.GetSetting("OffsetSeconds"));
            Assert.Equal(-42, repo.GetIntSetting("OffsetSeconds", defaultValue: 0));
        }
        finally
        {
            CultureInfo.CurrentCulture = prevCulture;
        }
    }

    [Fact]
    public void NullOrWhitespaceKey_ThrowsArgumentException()
    {
        using var db = TestDatabase.Create("settings_guards");
        var repo = new AppSettingsRepository(db.DbPath);

        Assert.ThrowsAny<ArgumentException>(() => repo.SetSetting(null!, "v"));
        Assert.ThrowsAny<ArgumentException>(() => repo.SetSetting("   ", "v"));
        Assert.ThrowsAny<ArgumentException>(() => repo.GetSetting(null!));
        Assert.ThrowsAny<ArgumentException>(() => repo.GetSetting(""));
        Assert.ThrowsAny<ArgumentException>(() => repo.SetIntSetting("  ", 1));
        Assert.ThrowsAny<ArgumentException>(() => repo.GetIntSetting(""));
    }
}

