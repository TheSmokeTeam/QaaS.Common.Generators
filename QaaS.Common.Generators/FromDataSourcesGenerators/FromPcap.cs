using System.Collections.Immutable;
using System.ComponentModel.DataAnnotations;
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
        Validator.ValidateObject(Configuration, new ValidationContext(Configuration), validateAllProperties: true);
        if (Configuration.Count == 0) yield break;
        var skip = Configuration.Skip ?? 0;
        long index = 0;
        foreach (var source in dataSourceList)
            foreach (var file in source.Retrieve(sessionDataList))
            {
                if (file.Body is not byte[] bytes)
                    throw new InvalidDataException($"Data source '{source.Name}' must supply binary capture files.");
                using var stream = new MemoryStream(bytes, writable: false);
                foreach (var frame in PacketPcapCodec.Read(stream))
                {
                    var packet = frame.MetaData!.Packet!;
                    if (packet.CapturedLength < Configuration.MinPacketSize ||
                        (Configuration.MaxPacketSize > 0 && packet.CapturedLength > Configuration.MaxPacketSize))
                        continue;
                    if (skip > 0)
                    {
                        skip--;
                        continue;
                    }

                    var metadata = file.MetaData ?? new MetaData();
                    yield return new Data<object>
                    {
                        Body = frame.Body,
                        MetaData = metadata with
                        {
                            Packet = packet with { SequenceIndex = index },
                            Storage = metadata.Storage?.Key is { } key
                                ? metadata.Storage with { Key = $"{key}#packet={index}" }
                                : metadata.Storage
                        }
                    };
                    if (++index == Configuration.Count) yield break;
                }
            }
        if (Configuration.Count is { } requested && index < requested)
            throw new ArgumentException($"Requested {requested} frames, but only {index} matched across all capture files.",
                nameof(Configuration.Count));
    }
}
