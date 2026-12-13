using System.Collections.Immutable;
using Microsoft.Extensions.Logging;
using QaaS.Common.Generators.ConfigurationObjects.FromDataSourcesConfigurations;
using QaaS.Common.Generators.FromDataSourcesGenerators.Utils;
using QaaS.Framework.SDK.DataSourceObjects;
using QaaS.Framework.SDK.Hooks.Generator;
using QaaS.Framework.SDK.Session.DataObjects;
using QaaS.Framework.SDK.Session.MetaDataObjects;
using QaaS.Framework.SDK.Session.SessionDataObjects;
using PacketMetadata = QaaS.Framework.SDK.Session.MetaDataObjects.Packet;

namespace QaaS.Common.Generators.FromDataSourcesGenerators;

/// <summary>
/// Generates one raw packet data item per frame in pcap or pcapng data source files.
/// </summary>
/// <qaas-docs group="Existing data sources" subgroup="Pcap files" />
public sealed class FromPcapDataSources : BaseGenerator<FromPcapDataSourcesConfiguration>
{
    /// <inheritdoc />
    public override IEnumerable<Data<object>> Generate(
        IImmutableList<SessionData> sessionDataList,
        IImmutableList<DataSource> dataSourceList)
    {
        if (Configuration.Count is 0)
            yield break;

        var remainingSkip = Configuration.Skip.GetValueOrDefault();
        var generated = 0;

        foreach (var dataSource in dataSourceList)
        {
            foreach (var data in dataSource.Retrieve(sessionDataList))
            {
                if (data.Body is not byte[] captureBytes)
                {
                    Context.Logger.LogError(
                        "Data source {DataSourceName} contains a non-binary item and cannot be parsed as pcap data.",
                        dataSource.Name);
                    continue;
                }

                foreach (var packet in ReadPackets(captureBytes, dataSource.Name))
                {
                    if (!MatchesPacketSize(packet.Data.Length))
                        continue;

                    if (remainingSkip > 0)
                    {
                        remainingSkip--;
                        continue;
                    }

                    yield return new Data<object>
                    {
                        Body = packet.Data,
                        MetaData = CreateMetaData(data.MetaData, packet, generated)
                    };

                    generated++;
                    if (Configuration.Count is { } count && generated >= count)
                        yield break;
                }
            }
        }

        if (Configuration.Count is { } requestedCount && generated < requestedCount)
            throw new ArgumentException(
                $"Count given to generator {GetType()} exceeds the number of packets available in the data sources. " +
                $"Available packets count is {generated} and provided count is {requestedCount}. " +
                $"Provided data sources: {string.Join(", ", dataSourceList.Select(source => source.Name))}",
                nameof(BaseFromDataSourcesConfiguration.Count));
    }

    private bool MatchesPacketSize(int packetSize) =>
        packetSize >= Configuration.MinPacketSize.GetValueOrDefault() &&
        (Configuration.MaxPacketSize is not > 0 || packetSize <= Configuration.MaxPacketSize);

    private IEnumerable<PcapPacketParser.PcapPacket> ReadPackets(byte[] captureBytes, string dataSourceName)
    {
        using var enumerator = PcapPacketParser.Read(captureBytes).GetEnumerator();
        while (true)
        {
            bool hasPacket;
            try
            {
                hasPacket = enumerator.MoveNext();
            }
            catch (Exception exception)
            {
                Context.Logger.LogError(
                    exception,
                    "Failed to parse pcap data from data source {DataSourceName}.",
                    dataSourceName);
                yield break;
            }

            if (!hasPacket)
                yield break;

            yield return enumerator.Current;
        }
    }

    private static MetaData CreateMetaData(
        MetaData? sourceMetaData,
        PcapPacketParser.PcapPacket packet,
        int sequenceIndex)
    {
        var storage = sourceMetaData?.Storage?.Key is { } sourceKey
            ? new Storage { Key = $"{sourceKey}#packet={sequenceIndex}" }
            : sourceMetaData?.Storage ?? new Storage { Key = Guid.NewGuid().ToString() };

        return (sourceMetaData ?? new MetaData()) with
        {
            Storage = storage,
            Packet = new PacketMetadata
            {
                SequenceIndex = sequenceIndex,
                TimestampUtc = packet.TimestampUtc,
                CapturedLength = packet.CapturedLength,
                OriginalLength = packet.OriginalLength,
                LinkType = packet.LinkType,
                ProtocolMetadata = packet.ProtocolMetadata
            }
        };
    }
}
