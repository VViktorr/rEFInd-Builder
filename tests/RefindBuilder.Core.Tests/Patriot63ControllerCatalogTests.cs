using RefindBuilder.Core.Models;
using RefindBuilder.Core.Services;
using Xunit;

namespace RefindBuilder.Core.Tests;

public sealed class Patriot63ControllerCatalogTests
{
    [Theory]
    [InlineData("2DC8", "310B", "8BitDo Ultimate 2 receiver (XInput active)")]
    [InlineData("2DC8", "6013", "8BitDo Ultimate 2 receiver (idle/docked)")]
    public void Patriot63IdentitiesAreRecognizedWithoutClaimingUefiCompatibility(
        string vendorId, string productId, string expectedName)
    {
        var result = Patriot63ControllerCatalog.Create().Match(vendorId, productId);

        Assert.Equal(expectedName, result.CatalogName);
        Assert.Equal(ControllerEvidenceLevel.CommunityReport, result.Evidence);
        Assert.Equal(ControllerCompatibilityStatus.Unknown, result.Status);
        Assert.False(result.IsConfirmed);
        Assert.Contains("Patriot 6.3", result.Explanation);
        Assert.Contains(Patriot63ControllerCatalog.SourceUrl, result.Explanation);
    }

    [Fact]
    public void UnrelatedControllerIsNotMatchedToPatriot63()
    {
        var result = Patriot63ControllerCatalog.Create().Match("045E", "028E");

        Assert.Null(result.CatalogName);
        Assert.Equal(ControllerCompatibilityStatus.Unknown, result.Status);
    }
}
