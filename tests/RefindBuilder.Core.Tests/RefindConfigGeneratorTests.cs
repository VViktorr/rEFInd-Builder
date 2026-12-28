using RefindBuilder.Core.Models;
using RefindBuilder.Core.Services;
using Xunit;

namespace RefindBuilder.Core.Tests;

public sealed class RefindConfigGeneratorTests
{
    private readonly BootProfileValidator _validator = new();
    private readonly RefindConfigGenerator _generator;

    public RefindConfigGeneratorTests()
    {
        _generator = new RefindConfigGenerator(_validator);
    }

    [Fact]
    public void DefaultProfile_GeneratesSafeWaitForUserConfiguration()
    {
        var config = _generator.Generate(BootProfile.CreateDefault());

        Assert.Contains("timeout 0", config);
        Assert.Contains("use_nvram false", config);
        Assert.Contains("scanfor internal,external,optical,manual", config);
        Assert.Contains("showtools about,reboot", config);
        Assert.DoesNotContain("default_selection", config);
    }

    [Fact]
    public void DisabledTools_GeneratesEmptyShowToolsDirective()
    {
        var profile = BootProfile.CreateDefault() with { ShowToolsMenu = false };

        var config = _generator.Generate(profile);

        Assert.Contains("showtools\n", config);
        Assert.DoesNotContain("showtools about", config);
    }

    [Fact]
    public void ScanOptions_OnlyContainSelectedDiskLocations_AndKeepManualEntries()
    {
        var profile = BootProfile.CreateDefault() with
        {
            ScanInternal = true,
            ScanExternal = false,
            ScanOptical = true
        };

        var config = _generator.Generate(profile);

        Assert.Contains("scanfor internal,optical,manual", config);
        Assert.DoesNotContain("scanfor internal,external,optical", config);
    }

    [Fact]
    public void OptionalDefaultSelection_IsQuoted()
    {
        var profile = BootProfile.CreateDefault() with { DefaultSelection = "Windows Boot Manager" };

        var config = _generator.Generate(profile);

        Assert.Contains("default_selection \"Windows Boot Manager\"", config);
    }

    [Fact]
    public void SnowyTheme_UsesUpstreamIncludeFile()
    {
        var profile = BootProfile.CreateDefault() with { ThemeId = "snowy" };

        var config = _generator.Generate(profile);

        Assert.Contains("include refind-snowy.conf", config);
    }

    [Fact]
    public void ProfileNameControlCharacters_AreRemovedFromGeneratedComment()
    {
        var profile = BootProfile.CreateDefault("Gaming\\r\\nuse_nvram true");

        var config = _generator.Generate(profile);

        Assert.Contains("# Profile: Gaminguse_nvram true", config);
        Assert.DoesNotContain("# Profile: Gaming\\r", config);
        Assert.DoesNotContain("\\nuse_nvram true", config);
    }

    [Fact]
    public void InvalidProfile_IsRejectedBeforeGeneration()
    {
        var profile = BootProfile.CreateDefault() with { DefaultSelection = "Windows\nuse_nvram true" };

        Assert.Throws<InvalidOperationException>(() => _generator.Generate(profile));
    }
}
