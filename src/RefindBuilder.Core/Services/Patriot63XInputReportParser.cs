using System.Buffers.Binary;

namespace RefindBuilder.Core.Services;

/// <summary>
/// Decoded fields from the 20-byte XInput packet used by the pinned Patriot 6.3 reference.
/// This parser validates packet framing only; it does not establish UEFI device compatibility.
/// </summary>
public readonly record struct Patriot63XInputReport(
    ushort Buttons,
    byte LeftTrigger,
    byte RightTrigger,
    short LeftX,
    short LeftY,
    short RightX,
    short RightY);

public static class Patriot63XInputReportParser
{
    public const int MinimumPacketLength = 20;
    public const int MaximumEndpointCapacity = 64;

    /// <summary>
    /// Parses a Patriot 6.3 XInput interrupt-IN packet.
    /// The report header is 00 14 and the endpoint must be able to carry the received packet.
    /// </summary>
    public static bool TryParse(
        ReadOnlySpan<byte> packet,
        int endpointCapacity,
        out Patriot63XInputReport report)
    {
        report = default;

        if (endpointCapacity is < MinimumPacketLength or > MaximumEndpointCapacity ||
            packet.Length < MinimumPacketLength ||
            packet.Length > endpointCapacity ||
            packet[0] != 0x00 ||
            packet[1] != MinimumPacketLength)
        {
            return false;
        }

        report = new Patriot63XInputReport(
            Buttons: BinaryPrimitives.ReadUInt16LittleEndian(packet.Slice(2, 2)),
            LeftTrigger: packet[4],
            RightTrigger: packet[5],
            LeftX: BinaryPrimitives.ReadInt16LittleEndian(packet.Slice(6, 2)),
            LeftY: BinaryPrimitives.ReadInt16LittleEndian(packet.Slice(8, 2)),
            RightX: BinaryPrimitives.ReadInt16LittleEndian(packet.Slice(10, 2)),
            RightY: BinaryPrimitives.ReadInt16LittleEndian(packet.Slice(12, 2)));

        return true;
    }
}
