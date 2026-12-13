using System.Buffers.Binary;
using System.Globalization;
using Haukcode.PcapngUtils;

namespace QaaS.Common.Generators.FromDataSourcesGenerators.Utils;

internal static class PcapPacketParser
{
    public static IEnumerable<PcapPacket> Read(byte[] pcapBytes)
    {
        var captureMetadata = ReadClassicPcapMetadata(pcapBytes);
        using var stream = new MemoryStream(pcapBytes);
        using var reader = IReaderFactory.GetReader(stream);
        var sequenceIndex = 0;

        while (reader.MoreAvailable)
        {
            var packet = reader.ReadNextPacket();
            if (packet is null)
                yield break;

            var timestamp = DateTimeOffset.FromUnixTimeSeconds(packet.Seconds).UtcDateTime
                .AddTicks(packet.Microseconds * 10L);
            var metadata = sequenceIndex < captureMetadata.Count
                ? captureMetadata[sequenceIndex]
                : new CaptureMetadata(
                    packet.Data.Length,
                    packet.Data.Length,
                    null,
                    new Dictionary<string, string> { ["format"] = "pcapng" });
            yield return new PcapPacket(
                packet.Data.ToArray(),
                timestamp,
                metadata.CapturedLength,
                metadata.OriginalLength,
                metadata.LinkType,
                metadata.ProtocolMetadata);
            sequenceIndex++;
        }
    }

    private static IReadOnlyList<CaptureMetadata> ReadClassicPcapMetadata(byte[] pcapBytes)
    {
        if (pcapBytes.Length < 4)
            return [];

        var magic = BinaryPrimitives.ReadUInt32LittleEndian(pcapBytes);
        var littleEndian = magic is 0xa1b2c3d4 or 0xa1b23c4d;
        var bigEndian = magic is 0xd4c3b2a1 or 0x4d3cb2a1;
        if (!littleEndian && !bigEndian)
            return [];

        if (pcapBytes.Length < 24)
            throw new InvalidDataException("The pcap global header is truncated.");

        var linkTypeValue = ReadUInt32(pcapBytes, 20, littleEndian);
        var linkType = linkTypeValue switch
        {
            1 => "Ethernet",
            101 => "Raw IPv4",
            113 => "Linux cooked capture",
            _ => linkTypeValue.ToString(CultureInfo.InvariantCulture)
        };
        var format = magic is 0xa1b23c4d or 0x4d3cb2a1 ? "pcap-nanosecond" : "pcap";
        var protocolMetadata = new Dictionary<string, string>
        {
            ["format"] = format,
            ["link_type_code"] = linkTypeValue.ToString(CultureInfo.InvariantCulture)
        };
        var metadata = new List<CaptureMetadata>();
        var offset = 24;
        while (offset < pcapBytes.Length)
        {
            if (pcapBytes.Length - offset < 16)
                throw new InvalidDataException("The pcap packet header is truncated.");

            var capturedLength = ReadUInt32(pcapBytes, offset + 8, littleEndian);
            var originalLength = ReadUInt32(pcapBytes, offset + 12, littleEndian);
            if (capturedLength > int.MaxValue || originalLength > int.MaxValue)
                throw new InvalidDataException("The pcap packet length exceeds the supported size.");

            offset += 16;
            if (capturedLength > pcapBytes.Length - offset)
                throw new InvalidDataException("The pcap packet body is truncated.");

            metadata.Add(new CaptureMetadata(
                (int)capturedLength,
                (int)originalLength,
                linkType,
                new Dictionary<string, string>(protocolMetadata)));
            offset += (int)capturedLength;
        }

        return metadata;
    }

    private static uint ReadUInt32(byte[] bytes, int offset, bool littleEndian) =>
        littleEndian
            ? BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(offset, sizeof(uint)))
            : BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(offset, sizeof(uint)));

    private sealed record CaptureMetadata(
        int CapturedLength,
        int OriginalLength,
        string? LinkType,
        IDictionary<string, string> ProtocolMetadata);

    internal sealed record PcapPacket(
        byte[] Data,
        DateTime TimestampUtc,
        int CapturedLength,
        int OriginalLength,
        string? LinkType,
        IDictionary<string, string> ProtocolMetadata);
}
