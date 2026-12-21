using System.Collections.Immutable;
using QaaS.Common.Generators.ConfigurationObjects.FromDataSourcesConfigurations;
using QaaS.Framework.Protocols.Protocols.Packet;
using QaaS.Framework.SDK.DataSourceObjects;
using QaaS.Framework.SDK.Hooks.Generator;
using QaaS.Framework.SDK.Session.DataObjects;
using QaaS.Framework.SDK.Session.MetaDataObjects;
using QaaS.Framework.SDK.Session.SessionDataObjects;

namespace QaaS.Common.Generators.FromDataSourcesGenerators;

/// <summary>
/// Yields one raw frame per packet in the order of the supplied PCAP or PCAPNG files.
/// Select binary sources through DataSourceNames and use DataArrangeOrder on the source to order files.
/// Frame size filters run before Skip and Count. Each item carries byte[] in Body and capture data in MetaData.Packet.
/// </summary>
/// <qaas-docs group="Existing data sources" subgroup="Pcap files" />
public class FromPcap : BaseGenerator<FromPcapConfiguration>
{
    /// <inheritdoc />
    public override IEnumerable<Data<object>> Generate(
        IImmutableList<SessionData> sessionDataList,
        IImmutableList<DataSource> dataSourceList)
    {
        if (Configuration.Count == 0) yield break;

        var frames = dataSourceList
            .SelectMany(source => ReadFrames(source, sessionDataList))
            .Skip(Configuration.Skip ?? 0);

        long index = 0;
        foreach (var (frame, source) in frames)
        {
            var packet = frame.MetaData!.Packet!;
            yield return new Data<object>
            {
                Body = frame.Body,
                MetaData = source with
                {
                    Packet = packet with { SequenceIndex = index },
                    Storage = source.Storage?.Key is { } key
                        ? source.Storage with { Key = $"{key}#packet={index}" }
                        : source.Storage
                }
            };
            if (++index == Configuration.Count) yield break;
        }

        if (Configuration.Count is { } requested && index < requested)
            throw new ArgumentException($"Requested {requested} frames, but only {index} matched across all capture files.",
                nameof(Configuration.Count));
    }

    private IEnumerable<(Data<object> Frame, MetaData Source)> ReadFrames(
        DataSource source, IImmutableList<SessionData> sessions)
    {
        foreach (var file in source.Retrieve(sessions))
        {
            if (file.Body is not byte[] bytes)
                throw new InvalidDataException($"Data source '{source.Name}' must supply binary capture files.");

            using var stream = new MemoryStream(bytes, writable: false);
            var metadata = file.MetaData ?? new MetaData();
            foreach (var frame in PacketPcapCodec.Read(stream))
            {
                var length = frame.MetaData!.Packet!.CapturedLength;
                if (length < Configuration.MinPacketSize || length > Configuration.MaxPacketSize) continue;
                yield return (frame, metadata);
            }
        }
    }
}
