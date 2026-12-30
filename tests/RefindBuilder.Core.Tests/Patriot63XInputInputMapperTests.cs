using RefindBuilder.Core.Services;
using Xunit;

namespace RefindBuilder.Core.Tests;

public sealed class Patriot63XInputInputMapperTests
{
    [Theory]
    [InlineData(0x0001, Patriot63MenuInput.Up)]
    [InlineData(0x0002, Patriot63MenuInput.Down)]
    [InlineData(0x0004, Patriot63MenuInput.Left)]
    [InlineData(0x0008, Patriot63MenuInput.Right)]
    [InlineData(0x1000, Patriot63MenuInput.Enter)]
    [InlineData(0x2000, Patriot63MenuInput.Escape)]
    [InlineData(0x4000, Patriot63MenuInput.DisplayToggle)]
    [InlineData(0x8000, Patriot63MenuInput.Escape)]
    public void MapsPatriotButtonPressesToMenuActions(ushort buttons, Patriot63MenuInput expected)
    {
        var mapper = new Patriot63XInputInputMapper();

        Assert.Equal(expected, mapper.Map(Report(buttons: buttons)));
    }

    [Fact]
    public void EmitsOneActionPerButtonPressUntilReleased()
    {
        var mapper = new Patriot63XInputInputMapper();
        var pressed = Report(buttons: 0x1000);

        Assert.Equal(Patriot63MenuInput.Enter, mapper.Map(pressed));
        Assert.Null(mapper.Map(pressed));
        Assert.Null(mapper.Map(Report()));
        Assert.Equal(Patriot63MenuInput.Enter, mapper.Map(pressed));
    }

    [Fact]
    public void AppliesReferencePriorityWhenSeveralButtonsArePressedTogether()
    {
        var mapper = new Patriot63XInputInputMapper();

        Assert.Equal(
            Patriot63MenuInput.DisplayToggle,
            mapper.Map(Report(buttons: 0xF00F)));
    }

    [Theory]
    [InlineData(16_000, 0, Patriot63MenuInput.Right)]
    [InlineData(-16_000, 0, Patriot63MenuInput.Left)]
    [InlineData(0, 16_000, Patriot63MenuInput.Up)]
    [InlineData(0, -16_000, Patriot63MenuInput.Down)]
    public void MapsLeftStickAfterNeutralRearm(short x, short y, Patriot63MenuInput expected)
    {
        var mapper = new Patriot63XInputInputMapper();

        Assert.Null(mapper.Map(Report()));
        Assert.Equal(expected, mapper.Map(Report(leftX: x, leftY: y)));
    }

    [Fact]
    public void UsesInclusiveDeadZoneAndActivationThresholdBoundaries()
    {
        var mapper = new Patriot63XInputInputMapper();

        Assert.Null(mapper.Map(Report(leftX: 8_500)));
        Assert.Null(mapper.Map(Report(leftX: 15_499)));
        Assert.Equal(Patriot63MenuInput.Right, mapper.Map(Report(leftX: 15_500)));
    }

    [Fact]
    public void HandlesMinimumSignedAxisValueWithoutOverflow()
    {
        var mapper = new Patriot63XInputInputMapper();

        mapper.Map(Report());

        Assert.Equal(Patriot63MenuInput.Left, mapper.Map(Report(leftX: short.MinValue)));
    }

    [Fact]
    public void DoesNotEmitStickActionUntilItHasReturnedToNeutral()
    {
        var mapper = new Patriot63XInputInputMapper();

        Assert.Null(mapper.Map(Report(leftX: 20_000)));
        Assert.Null(mapper.Map(Report()));
        Assert.Equal(Patriot63MenuInput.Right, mapper.Map(Report(leftX: 20_000)));
    }

    [Fact]
    public void UsesHorizontalDirectionWhenStickAxesHaveEqualMagnitude()
    {
        var mapper = new Patriot63XInputInputMapper();

        mapper.Map(Report());
        Assert.Equal(
            Patriot63MenuInput.Right,
            mapper.Map(Report(leftX: 16_000, leftY: 16_000)));
    }

    [Fact]
    public void DpadInputDisarmsStickUntilTheStickReturnsToNeutral()
    {
        var mapper = new Patriot63XInputInputMapper();

        mapper.Map(Report());
        Assert.Equal(Patriot63MenuInput.Up, mapper.Map(Report(buttons: 0x0001)));
        Assert.Null(mapper.Map(Report(leftX: 20_000)));
        Assert.Null(mapper.Map(Report()));
        Assert.Equal(Patriot63MenuInput.Right, mapper.Map(Report(leftX: 20_000)));
    }

    [Fact]
    public void StickGestureIsNotRepeatedWhileHeldAndCanRepeatAfterNeutral()
    {
        var mapper = new Patriot63XInputInputMapper();

        mapper.Map(Report());
        Assert.Equal(Patriot63MenuInput.Right, mapper.Map(Report(leftX: 16_000)));
        Assert.Null(mapper.Map(Report(leftX: 20_000)));
        Assert.Null(mapper.Map(Report()));
        Assert.Equal(Patriot63MenuInput.Right, mapper.Map(Report(leftX: 16_000)));
    }

    [Fact]
    public void ResetClearsButtonEdgesAndRequiresStickNeutralRearm()
    {
        var mapper = new Patriot63XInputInputMapper();

        Assert.Null(mapper.Map(Report()));
        Assert.Equal(Patriot63MenuInput.Right, mapper.Map(Report(leftX: 16_000)));
        mapper.Reset();

        Assert.Equal(Patriot63MenuInput.Enter, mapper.Map(Report(buttons: 0x1000, leftX: 16_000)));
        Assert.Null(mapper.Map(Report(leftX: 16_000)));
        Assert.Null(mapper.Map(Report()));
        Assert.Equal(Patriot63MenuInput.Right, mapper.Map(Report(leftX: 16_000)));
    }

    private static Patriot63XInputReport Report(
        ushort buttons = 0,
        short leftX = 0,
        short leftY = 0) =>
        new(
            Buttons: buttons,
            LeftTrigger: 0,
            RightTrigger: 0,
            LeftX: leftX,
            LeftY: leftY,
            RightX: 0,
            RightY: 0);
}
