using System.Collections.Immutable;
using System.ComponentModel.DataAnnotations;
using QaaS.Common.Generators.ConfigurationObjects.FromDataSourcesConfigurations;
using QaaS.Framework.Protocols.Utils.PacketUtils;
using QaaS.Framework.SDK.DataSourceObjects;
using QaaS.Framework.SDK.Hooks.Generator;
using QaaS.Framework.SDK.Session.DataObjects;
using QaaS.Framework.SDK.Session.MetaDataObjects;
using QaaS.Framework.SDK.Session.SessionDataObjects;

namespace QaaS.Common.Generators.FromDataSourcesGenerators;

/// <summary>Expands classic PCAP files into one raw frame per item, in source order.</summary>
/// <remarks>
/// Select binary sources with DataSourceNames. Set DataArrangeOrder on each file source for
/// repeatable ordering. The output index spans files and starts at zero after size filtering and Skip.
/// </remarks>
/// <qaas-docs group="Existing data sources" subgroup="Pcap files" />
public class FromPcap : BaseGenerator<FromPcapConfiguration>
{
    /// <summary>Reads matching frames without loading subsequent files once Count is satisfied.</summary>
    /// <param name="sessionDataList">Previous sessions passed to each upstream source.</param>
    /// <param name="dataSourceList">Sources supplying one byte array per classic PCAP file.</param>
    /// <returns>Frame bytes in Body and capture information in MetaData.Packet.</returns>
    /// <exception cref="ValidationException">A selector is negative or the size bounds conflict.</exception>
    /// <exception cref="InvalidDataException">A source item is not a valid classic PCAP file.</exception>
    /// <exception cref="ArgumentException">The input ended before the requested Count was reached.</exception>
    /// <qaas-docs group="Existing data sources" subgroup="Pcap files" />
    public override IEnumerable<Data<object>> Generate(
        IImmutableList<SessionData> sessionDataList,
        IImmutableList<DataSource> dataSourceList
    )
    {
        // A negative Count must never turn a bounded replay into a full capture replay.
        Validator.ValidateObject(Configuration, new(Configuration), validateAllProperties: true);
        if (Configuration.Count == 0)
            yield break;

        var selected = dataSourceList
            .SelectMany(source => ReadFrames(source, sessionDataList))
            .Skip(Configuration.Skip ?? 0);

        long index = 0;
        foreach (var (frame, source) in selected)
        {
            yield return new Data<object>
            {
                Body = frame.Body,
                MetaData = source with
                {
                    Packet = frame.MetaData!.Packet! with { SequenceIndex = index },
                    Storage = FrameStorage(source.Storage, index),
                },
            };
            if (++index == Configuration.Count)
                yield break;
        }

        if (Configuration.Count is { } requested && index < requested)
            throw new ArgumentException(
                $"Requested {requested} frames, but only {index} matched across all capture files.",
                nameof(Configuration.Count)
            );
    }

    // Storage keys identify selected outputs. Two input paths can have the same ItemName.
    private static Storage? FrameStorage(Storage? source, long index)
    {
        if (source == null)
            return null;
        var headers = source.Headers;
        return source with
        {
            Key = source.Key is { } key ? $"{key}#packet={index}" : null,
            Headers =
                headers == null
                    ? null
                    : new Dictionary<string, string>(
                        headers,
                        (headers as Dictionary<string, string>)?.Comparer
                    ),
        };
    }

    /// <summary>Applies inclusive size bounds while the upstream enumerator and current file are open.</summary>
    private IEnumerable<(Data<object> Frame, MetaData Source)> ReadFrames(
        DataSource source,
        IImmutableList<SessionData> sessions
    )
    {
        foreach (var file in source.Retrieve(sessions))
        {
            if (file.Body is not byte[] bytes)
                throw new InvalidDataException(
                    $"Data source '{source.Name}' must supply binary capture files."
                );

            using var stream = new MemoryStream(bytes, writable: false);
            var metadata = file.MetaData ?? new MetaData();
            foreach (var frame in PacketPcapCodec.Read(stream))
            {
                var length = frame.MetaData!.Packet!.CapturedLength;
                if (length < Configuration.MinPacketSize || length > Configuration.MaxPacketSize)
                    continue;
                yield return (frame, metadata);
            }
        }
    }
}
