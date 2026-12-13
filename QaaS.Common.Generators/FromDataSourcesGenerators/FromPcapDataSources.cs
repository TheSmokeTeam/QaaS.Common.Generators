using System.Collections.Immutable;
using Microsoft.Extensions.Logging;
using QaaS.Common.Generators.ConfigurationObjects.FromDataSourcesConfigurations;
using QaaS.Common.Generators.FromDataSourcesGenerators.Utils;
using QaaS.Framework.SDK.DataSourceObjects;
using QaaS.Framework.SDK.Session.DataObjects;
using QaaS.Framework.SDK.Session.MetaDataObjects;
using QaaS.Framework.SDK.Session.SessionDataObjects;
using PacketMetadata = QaaS.Framework.SDK.Session.MetaDataObjects.Packet;

namespace QaaS.Common.Generators.FromDataSourcesGenerators;

/// <summary>
/// Generates one raw packet data item per frame in pcap or pcapng data source files.
/// </summary>
/// <qaas-docs group="Existing data sources" subgroup="Pcap files" />
public class FromPcapDataSources : BaseFromDataSourcesGenerator<FromPcapDataSourcesConfiguration>
{
    /// <inheritdoc />
    public override IEnumerable<Data<object>> Generate(
        IImmutableList<SessionData> sessionDataList,
        IImmutableList<DataSource> dataSourceList)
    {
        if (Configuration.MinPacketSize is > 0 &&
            Configuration.MaxPacketSize is > 0 &&
            Configuration.MinPacketSize > Configuration.MaxPacketSize)
            throw new ArgumentException(
                $"MinPacketSize ({Configuration.MinPacketSize}) cannot be greater than MaxPacketSize ({Configuration.MaxPacketSize}).",
                nameof(Configuration.MinPacketSize));

        if (Configuration.Count is 0)
            yield break;

        var skip = Configuration.Skip ?? 0;
        var emitted = 0;
        foreach (var dataSource in dataSourceList)
        {
            foreach (var data in dataSource.Retrieve(sessionDataList))
            {
                if (data.Body is not byte[] pcapBytes)
                {
                    Context.Logger.LogError(
                        "Data source {DataSourceName} contains a non-binary item and cannot be parsed as pcap data.",
                        dataSource.Name);
                    continue;
                }

                foreach (var packet in ReadPackets(pcapBytes))
                {
                    if (packet.Data.Length < Configuration.MinPacketSize.GetValueOrDefault() ||
                        (Configuration.MaxPacketSize is > 0 && packet.Data.Length > Configuration.MaxPacketSize))
                        continue;

                    if (skip > 0)
                    {
                        skip--;
                        continue;
                    }

                    yield return new Data<object>
                    {
                        Body = packet.Data,
                        MetaData = CreateMetaData(data.MetaData, packet, emitted)
                    };
                    emitted++;

                    if (Configuration.Count is { } count && emitted >= count)
                        yield break;
                }
            }
        }
    }

    /// <inheritdoc />
    protected override Data<object> ConvertDataSourceDataToGenerateData(
        Data<object> data,
        string dataSourceName) =>
        throw new NotSupportedException("FromPcapDataSources overrides Generate because one source item yields many packets.");

    private static MetaData CreateMetaData(
        MetaData? sourceMetaData,
        PcapPacketParser.PcapPacket packet,
        int sequenceIndex)
    {
        var packetMetadata = new PacketMetadata
        {
            SequenceIndex = sequenceIndex,
            TimestampUtc = packet.TimestampUtc,
            CapturedLength = packet.CapturedLength,
            OriginalLength = packet.OriginalLength,
            LinkType = packet.LinkType,
            ProtocolMetadata = packet.ProtocolMetadata
        };
        var storage = sourceMetaData?.Storage?.Key is { } sourceKey
            ? new Storage { Key = $"{sourceKey}#packet={sequenceIndex}" }
            : sourceMetaData?.Storage;
        return sourceMetaData is null
            ? new MetaData { Packet = packetMetadata, Storage = storage }
            : sourceMetaData with { Packet = packetMetadata, Storage = storage };
    }

    private IEnumerable<PcapPacketParser.PcapPacket> ReadPackets(byte[] pcapBytes)
    {
        IEnumerator<PcapPacketParser.PcapPacket>? enumerator = null;
        try
        {
            enumerator = PcapPacketParser.Read(pcapBytes).GetEnumerator();
            while (true)
            {
                PcapPacketParser.PcapPacket packet;
                try
                {
                    if (!enumerator.MoveNext())
                        yield break;

                    packet = enumerator.Current;
                }
                catch (Exception ex)
                {
                    Context.Logger.LogError(ex, "Failed to parse pcap data.");
                    yield break;
                }

                yield return packet;
            }
        }
        finally
        {
            enumerator?.Dispose();
        }
    }
}
