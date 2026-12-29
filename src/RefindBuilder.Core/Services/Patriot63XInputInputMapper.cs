namespace RefindBuilder.Core.Services;

/// <summary>
/// Menu actions produced from the Patriot 6.3 XInput report.
/// These are logical actions; the UEFI runtime still needs a separate integration.
/// </summary>
public enum Patriot63MenuInput
{
    Up,
    Down,
    Left,
    Right,
    Enter,
    Escape,
    DisplayToggle
}

/// <summary>
/// Stateful translation of Patriot 6.3 XInput button and left-stick input.
/// The edge-trigger and stick re-arm rules mirror the pinned reference code.
/// This class is host-testable logic, not a UEFI USB driver.
/// </summary>
public sealed class Patriot63XInputInputMapper
{
    private const ushort DpadMask = 0x000F;
    private const ushort UpMask = 0x0001;
    private const ushort DownMask = 0x0002;
    private const ushort LeftMask = 0x0004;
    private const ushort RightMask = 0x0008;
    private const ushort AMask = 0x1000;
    private const ushort BMask = 0x2000;
    private const ushort XMask = 0x4000;
    private const ushort YMask = 0x8000;

    private const int StickDeadZone = 8_500;
    private const int StickActivationThreshold = 15_500;

    private ushort _lastHeldButtons;
    private bool _leftStickArmed;
    private ushort _latchedLeftStickButtons;

    /// <summary>
    /// Converts the newly pressed state in one report to one menu action.
    /// A held button emits only once until it is released and pressed again.
    /// </summary>
    public Patriot63MenuInput? Map(Patriot63XInputReport report)
    {
        var stickButtons = GetLeftStickButtons(report.LeftX, report.LeftY, report.Buttons);
        var heldButtons = (ushort)(report.Buttons | stickButtons);
        var pressedButtons = (ushort)(heldButtons & ~_lastHeldButtons);
        _lastHeldButtons = heldButtons;

        if ((pressedButtons & XMask) != 0)
        {
            return Patriot63MenuInput.DisplayToggle;
        }

        if ((pressedButtons & YMask) != 0)
        {
            return Patriot63MenuInput.Escape;
        }

        if ((pressedButtons & UpMask) != 0)
        {
            return Patriot63MenuInput.Up;
        }

        if ((pressedButtons & DownMask) != 0)
        {
            return Patriot63MenuInput.Down;
        }

        if ((pressedButtons & LeftMask) != 0)
        {
            return Patriot63MenuInput.Left;
        }

        if ((pressedButtons & RightMask) != 0)
        {
            return Patriot63MenuInput.Right;
        }

        if ((pressedButtons & AMask) != 0)
        {
            return Patriot63MenuInput.Enter;
        }

        if ((pressedButtons & BMask) != 0)
        {
            return Patriot63MenuInput.Escape;
        }

        return null;
    }

    /// <summary>
    /// Clears edge and stick state after disconnect, mode change or input reset.
    /// The left stick must return to the dead zone before it can emit another action.
    /// </summary>
    public void Reset()
    {
        _lastHeldButtons = 0;
        _leftStickArmed = false;
        _latchedLeftStickButtons = 0;
    }

    private ushort GetLeftStickButtons(short axisX, short axisY, ushort physicalButtons)
    {
        var x = Math.Abs((int)axisX);
        var y = Math.Abs((int)axisY);

        if ((physicalButtons & DpadMask) != 0)
        {
            _leftStickArmed = false;
            _latchedLeftStickButtons = 0;
            return 0;
        }

        if (x <= StickDeadZone && y <= StickDeadZone)
        {
            _leftStickArmed = true;
            _latchedLeftStickButtons = 0;
            return 0;
        }

        if (_leftStickArmed && (x >= StickActivationThreshold || y >= StickActivationThreshold))
        {
            _leftStickArmed = false;
            _latchedLeftStickButtons = x >= y
                ? axisX < 0 ? LeftMask : RightMask
                : axisY < 0 ? DownMask : UpMask;
        }

        return _latchedLeftStickButtons;
    }
}
