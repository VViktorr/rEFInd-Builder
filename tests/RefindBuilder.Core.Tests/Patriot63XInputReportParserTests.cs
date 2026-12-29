using RefindBuilder.Core.Services;
using Xunit;

namespace RefindBuilder.Core.Tests;

public sealed class Patriot63XInputReportParserTests
{
    [Fact]
    public void ParsesButtonsTriggersAndSignedAxesFromTwentyBytePacket()
    {
        var packet = CreatePacket();
        packet[2] = 0x09;
        packet[3] = 0x10;
        packet[4] = 0x7f;
        packet[5] = 0xff;
        WriteInt16(packet, 6, -1234);
        WriteInt16(packet, 8, 2345);
        WriteInt16(packet, 10, short.MinValue);
        WriteInt16(packet, 12, short.MaxValue);

        var parsed = Patriot63XInputReportParser.TryParse(packet, 32, out var report);

        Assert.True(parsed);
        Assert.Equal(0x1009, report.Buttons);
        Assert.Equal(0x7f, report.LeftTrigger);
        Assert.Equal(0xff, report.RightTrigger);
        Assert.Equal(-1234, report.LeftX);
        Assert.Equal(2345, report.LeftY);
        Assert.Equal(short.MinValue, report.RightX);
        Assert.Equal(short.MaxValue, report.RightY);
    }

    [Theory]
    [InlineData(19, 32)]
    [InlineData(21, 20)]
    [InlineData(20, 19)]
    [InlineData(20, 65)]
    public void RejectsPacketOutsideEndpointBounds(int packetLength, int endpointCapacity)
    {
        var packet = new byte[packetLength];
        if (packet.Length >= 2)
        {
            packet[0] = 0;
            packet[1] = 20;
        }

        Assert.False(Patriot63XInputReportParser.TryParse(packet, endpointCapacity, out var report));
        Assert.Equal(default, report);
    }

    [Theory]
    [InlineData(0x01, 20)]
    [InlineData(0x00, 19)]
    public void RejectsUnexpectedPacketHeader(byte firstByte, byte declaredLength)
    {
        var packet = CreatePacket();
        packet[0] = firstByte;
        packet[1] = declaredLength;

        Assert.False(Patriot63XInputReportParser.TryParse(packet, 20, out _));
    }

    private static byte[] CreatePacket()
    {
        var packet = new byte[20];
        packet[0] = 0;
        packet[1] = 20;
        return packet;
    }

    private static void WriteInt16(byte[] packet, int offset, short value)
    {
        packet[offset] = (byte)value;
        packet[offset + 1] = (byte)(value >> 8);
    }
}
