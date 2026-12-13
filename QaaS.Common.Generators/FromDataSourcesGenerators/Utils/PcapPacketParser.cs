using System.Buffers.Binary;
using System.Globalization;
using Haukcode.PcapngUtils;

namespace QaaS.Common.Generators.FromDataSourcesGenerators.Utils;

/// <summary>
/// Reads raw packet bytes and capture metadata from classic pcap and pcapng payloads.
/// </summary>
internal static class PcapPacketParser
{
    private const uint LittleEndianMicrosecondMagic = 0xa1b2c3d4;
    private const uint BigEndianMicrosecondMagic = 0xd4c3b2a1;
    private const uint LittleEndianNanosecondMagic = 0xa1b23c4d;
    private const uint BigEndianNanosecondMagic = 0x4d3cb2a1;

    /// <summary>
    /// Reads packets lazily, preserving the metadata required by the packet publisher.
    /// </summary>
    public static IEnumerable<PcapPacket> Read(byte[] captureBytes)
    {
        ArgumentNullException.ThrowIfNull(captureBytes);

        return TryGetClassicPcapFormat(captureBytes, out var littleEndian, out var nanosecond)
            ? ReadClassicPcap(captureBytes, littleEndian, nanosecond)
            : ReadPcapng(captureBytes);
    }

    private static IEnumerable<PcapPacket> ReadClassicPcap(
        byte[] captureBytes,
        bool littleEndian,
        bool nanosecond)
    {
        using var stream = new MemoryStream(captureBytes, writable: false);
        using var reader = new BinaryReader(stream);

        ReadUInt32(reader, littleEndian); // magic number
        var majorVersion = ReadUInt16(reader, littleEndian);
        var minorVersion = ReadUInt16(reader, littleEndian);
        if (majorVersion != 2 || minorVersion != 4)
            throw new InvalidDataException($"Unsupported pcap version {majorVersion}.{minorVersion}.");

        ReadUInt32(reader, littleEndian); // timezone offset
        ReadUInt32(reader, littleEndian); // timestamp accuracy
        ReadUInt32(reader, littleEndian); // snapshot length
        var linkTypeCode = ReadUInt32(reader, littleEndian);
        var linkType = GetLinkType(linkTypeCode);
        var protocolMetadata = new Dictionary<string, string>
        {
            ["format"] = nanosecond ? "pcap-nanosecond" : "pcap",
            ["link_type_code"] = linkTypeCode.ToString(CultureInfo.InvariantCulture)
        };
        var maxFraction = nanosecond ? 1_000_000_000u : 1_000_000u;

        while (stream.Position < stream.Length)
        {
            if (stream.Length - stream.Position < 16)
                throw new InvalidDataException("The pcap packet header is truncated.");

            var seconds = ReadUInt32(reader, littleEndian);
            var fraction = ReadUInt32(reader, littleEndian);
            var capturedLength = ReadUInt32(reader, littleEndian);
            var originalLength = ReadUInt32(reader, littleEndian);
            if (fraction >= maxFraction)
                throw new InvalidDataException("The pcap packet timestamp is invalid.");

            var capturedLengthInt = GetLength(capturedLength);
            var originalLengthInt = GetLength(originalLength);
            if (capturedLengthInt > stream.Length - stream.Position)
                throw new InvalidDataException("The pcap packet body is truncated.");

            var body = ReadBytes(reader, capturedLengthInt);
            var timestamp = DateTimeOffset.FromUnixTimeSeconds(seconds).UtcDateTime.AddTicks(
                nanosecond ? fraction / 100 : fraction * 10L);

            yield return new PcapPacket(
                body,
                timestamp,
                capturedLengthInt,
                originalLengthInt,
                linkType,
                new Dictionary<string, string>(protocolMetadata));
        }
    }

    private static IEnumerable<PcapPacket> ReadPcapng(byte[] captureBytes)
    {
        using var stream = new MemoryStream(captureBytes, writable: false);
        using var reader = IReaderFactory.GetReader(stream);
        while (reader.MoreAvailable)
        {
            var packet = reader.ReadNextPacket();
            if (packet is null)
                yield break;

            var timestamp = DateTimeOffset.FromUnixTimeSeconds(packet.Seconds).UtcDateTime
                .AddTicks(packet.Microseconds * 10L);
            var data = packet.Data.ToArray();
            yield return new PcapPacket(
                data,
                timestamp,
                data.Length,
                data.Length,
                null,
                new Dictionary<string, string> { ["format"] = "pcapng" });
        }
    }

    private static bool TryGetClassicPcapFormat(
        byte[] captureBytes,
        out bool littleEndian,
        out bool nanosecond)
    {
        littleEndian = false;
        nanosecond = false;
        if (captureBytes.Length < sizeof(uint))
            return false;

        var magic = BinaryPrimitives.ReadUInt32LittleEndian(captureBytes);
        switch (magic)
        {
            case LittleEndianMicrosecondMagic:
                littleEndian = true;
                return true;
            case BigEndianMicrosecondMagic:
                return true;
            case LittleEndianNanosecondMagic:
                littleEndian = true;
                nanosecond = true;
                return true;
            case BigEndianNanosecondMagic:
                nanosecond = true;
                return true;
            default:
                return false;
        }
    }

    private static string GetLinkType(uint linkTypeCode) => linkTypeCode switch
    {
        1 => "Ethernet",
        101 => "Raw IPv4",
        113 => "Linux cooked capture",
        _ => linkTypeCode.ToString(CultureInfo.InvariantCulture)
    };

    private static int GetLength(uint length) => length <= int.MaxValue
        ? (int)length
        : throw new InvalidDataException("The pcap packet length exceeds the supported size.");

    private static byte[] ReadBytes(BinaryReader reader, int length)
    {
        var bytes = reader.ReadBytes(length);
        if (bytes.Length != length)
            throw new InvalidDataException("The pcap packet body is truncated.");

        return bytes;
    }

    private static ushort ReadUInt16(BinaryReader reader, bool littleEndian)
    {
        var bytes = ReadBytes(reader, sizeof(ushort));
        return littleEndian
            ? BinaryPrimitives.ReadUInt16LittleEndian(bytes)
            : BinaryPrimitives.ReadUInt16BigEndian(bytes);
    }

    private static uint ReadUInt32(BinaryReader reader, bool littleEndian)
    {
        var bytes = ReadBytes(reader, sizeof(uint));
        return littleEndian
            ? BinaryPrimitives.ReadUInt32LittleEndian(bytes)
            : BinaryPrimitives.ReadUInt32BigEndian(bytes);
    }

    /// <summary>Represents one packet and the metadata recorded by its capture source.</summary>
    internal sealed record PcapPacket(
        byte[] Data,
        DateTime TimestampUtc,
        int CapturedLength,
        int OriginalLength,
        string? LinkType,
        IDictionary<string, string> ProtocolMetadata);
}
