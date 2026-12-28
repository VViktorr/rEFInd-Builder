using RefindBuilder.Core.Models;
using RefindBuilder.Core.Services;
using Xunit;

namespace RefindBuilder.Core.Tests;

public sealed class BootProfileValidatorTests
{
    private readonly BootProfileValidator _validator = new();

    [Fact]
    public void DefaultProfile_IsValid()
    {
        var result = _validator.Validate(BootProfile.CreateDefault());

        Assert.True(result.IsValid);
        Assert.Empty(result.Issues);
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
        Assert.Contains(result.Issues, issue => issue.Code == "PROFILE_THEME_REQUIRED");
    }
}
