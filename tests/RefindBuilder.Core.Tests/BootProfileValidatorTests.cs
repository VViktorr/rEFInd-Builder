using RefindBuilder.Core.Models;
using RefindBuilder.Core.Services;
using Xunit;

namespace RefindBuilder.Core.Tests;

public sealed class BootProfileValidatorTests
{
    private readonly BootProfileValidator _validator = new();

    [Fact]
    public void DefaultProfile_IsValidAndDoesNotAutoBoot()
    {
        var profile = BootProfile.CreateDefault();

        var result = _validator.Validate(profile);

        Assert.True(result.IsValid);
        Assert.Empty(result.Issues);
        Assert.Equal(0, profile.TimeoutSeconds);
    }

    [Fact]
    public void TimeoutAboveMaximum_IsRejected()
    {
        var profile = BootProfile.CreateDefault() with { TimeoutSeconds = 61 };

        var result = _validator.Validate(profile);

        Assert.False(result.IsValid);
        Assert.Contains(result.Issues, issue => issue.Code == "PROFILE_TIMEOUT_OUT_OF_RANGE");
    }

    [Fact]
    public void EmptyNameAndTheme_AreRejected()
    {
        var profile = BootProfile.CreateDefault() with { Name = " ", ThemeId = "" };

        var result = _validator.Validate(profile);

        Assert.Contains(result.Issues, issue => issue.Code == "PROFILE_NAME_REQUIRED");
        Assert.Contains(result.Issues, issue => issue.Code == "PROFILE_THEME_INVALID");
    }

    [Fact]
    public void DefaultSelectionCannotInjectAdditionalConfigurationLines()
    {
        var profile = BootProfile.CreateDefault() with
        {
            DefaultSelection = "Windows\nuse_nvram true"
        };

        var result = _validator.Validate(profile);

        Assert.Contains(result.Issues, issue => issue.Code == "PROFILE_DEFAULT_SELECTION_INVALID");
    }

    [Theory]
    [InlineData(121)]
    [InlineData(200)]
    public void SelectedControllerNameCannotExceedMaximumLength(int length)
    {
        var profile = BootProfile.CreateDefault() with { SelectedControllerName = new string('x', length) };

        var result = _validator.Validate(profile);

        Assert.Contains(result.Issues, issue => issue.Code == "PROFILE_CONTROLLER_NAME_INVALID");
    }

    [Fact]
    public void SelectedControllerNameCannotContainControlCharacters()
    {
        var profile = BootProfile.CreateDefault() with { SelectedControllerName = "Xbox\nController" };

        var result = _validator.Validate(profile);

        Assert.Contains(result.Issues, issue => issue.Code == "PROFILE_CONTROLLER_NAME_INVALID");
    }

    [Fact]
    public void AtLeastOneScanLocationIsRequired()
    {
        var profile = BootProfile.CreateDefault() with
        {
            ScanInternal = false,
            ScanExternal = false,
            ScanOptical = false
        };

        var result = _validator.Validate(profile);

        Assert.Contains(result.Issues, issue => issue.Code == "PROFILE_SCAN_MODE_EMPTY");
    }

    [Theory]
    [InlineData("../outside")]
    [InlineData("..\\outside")]
    [InlineData("theme/name")]
    [InlineData("theme\\name")]
    [InlineData("theme name")]
    public void ThemeIdCannotEscapeThemeDirectory(string themeId)
    {
        var profile = BootProfile.CreateDefault() with { ThemeId = themeId };

        var result = _validator.Validate(profile);

        Assert.Contains(result.Issues, issue => issue.Code == "PROFILE_THEME_INVALID");
    }

    [Fact]
    public void ThemeIdAcceptsSafeAsciiIdentifiers()
    {
        var profile = BootProfile.CreateDefault() with { ThemeId = "theme_2026-01" };

        var result = _validator.Validate(profile);

        Assert.DoesNotContain(result.Issues, issue => issue.Code == "PROFILE_THEME_INVALID");
    }
}
