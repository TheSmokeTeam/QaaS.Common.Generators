using System.ComponentModel;
using System.Reflection;
using Microsoft.Extensions.Configuration;
using System.Collections.Immutable;
using NUnit.Framework;
using QaaS.Common.Generators.ConfigurationObjects.FromDataSourcesConfigurations;
using QaaS.Common.Generators.FromDataSourcesGenerators;
using QaaS.Common.Generators.Tests.ConfigurationObjects;
using QaaS.Framework.SDK.DataSourceObjects;
using QaaS.Framework.SDK.Session.DataObjects;
using SessionData = QaaS.Framework.SDK.Session.SessionDataObjects.SessionData;

namespace QaaS.Common.Generators.Tests.FromDataSourcesGeneratorsTests;

[TestFixture]
public class FromPcapTests
{
    [TestCase(nameof(FromPcapConfiguration.MinPacketSize))]
    [TestCase(nameof(FromPcapConfiguration.MaxPacketSize))]
    [TestCase(nameof(FromPcapConfiguration.Skip))]
    public void PacketFilters_DescribeTheirDefaults(string name)
    {
        var property = typeof(FromPcapConfiguration).GetProperty(name)!;
        var declared = property.GetCustomAttribute<DefaultValueAttribute>();
        Assert.That(declared, Is.Not.Null);
        Assert.That(declared!.Value, Is.EqualTo(property.GetValue(new FromPcapConfiguration())));
    }

    [TestCase(20, 0, true)]
    [TestCase(20, null, true)]
    [TestCase(20, 20, true)]
    [TestCase(20, 19, false)]
    [TestCase(0, -1, false)]
    public void PacketSizeBounds_UseConfigurationAttributes(int min, int? max, bool valid)
    {
        var settings = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["MinPacketSize"] = min.ToString(),
                ["MaxPacketSize"] = max?.ToString()
            }).Build();
        var generator = new FromPcap { Context = Globals.Context };

        var errors = generator.LoadAndValidateConfiguration(settings);

        Assert.That(errors, valid ? Is.Empty : Is.Not.Empty);
    }

    [Test]
    public void Generate_PreservesFrameOrderBytesAndMetadata()
    {
        var first = new byte[] { 1, 2, 3 };
        var second = new byte[] { 4, 5, 6, 7 };
        var source = new DataSource { Name = "capture" };
        source.SetGeneratedData([
            new Data<object> { Body = CreatePcap(first, second) }
        ]);

        var generator = new FromPcap
        {
            Context = Globals.Context,
            Configuration = new FromPcapConfiguration()
        };

        var result = generator.Generate(
            ImmutableList<SessionData>.Empty,
            ImmutableList.Create(source)).ToList();

        Assert.That(result, Has.Count.EqualTo(2));
        Assert.That(result.Select(item => (byte[])item.Body!), Is.EqualTo(new[] { first, second }));
        Assert.That(result[0].MetaData?.Packet?.SequenceIndex, Is.EqualTo(0));
        Assert.That(result[1].MetaData?.Packet?.SequenceIndex, Is.EqualTo(1));
        Assert.That(result[0].MetaData?.Packet?.CapturedLength, Is.EqualTo(first.Length));
        Assert.That(result[0].MetaData?.Packet?.OriginalLength, Is.EqualTo(first.Length + 2));
        Assert.That(result[1].MetaData?.Packet?.LinkType, Is.EqualTo("Ethernet"));
        Assert.That(result[1].MetaData?.Packet?.ProtocolMetadata?["format"], Is.EqualTo("pcap"));
    }

    [Test]
    public void Generate_OnePublicHookNamedFromPcap()
    {
        var names = typeof(FromPcap).Assembly.GetExportedTypes()
            .Where(type => typeof(QaaS.Framework.SDK.Hooks.Generator.IGenerator).IsAssignableFrom(type)
                           && type.Name.StartsWith("FromPcap", StringComparison.Ordinal))
            .Select(type => type.Name);
        Assert.That(names, Is.EqualTo(new[] { "FromPcap" }));
    }

    [Test]
    public void Generate_SelectionSpansFilesAndStopsBeforeInvalidInput()
    {
        var files = new DataSource { Name = "captures" };
        files.SetGeneratedData([
            new Data<object> { Body = CreatePcap([0], [1, 1], [2, 2]) },
            new Data<object> { Body = CreatePcap([3, 3], [4, 4, 4]) },
            new Data<object> { Body = new byte[] { 1 } }
        ]);
        var generator = new FromPcap
        {
            Context = Globals.Context,
            Configuration = new FromPcapConfiguration { MinPacketSize = 2, MaxPacketSize = 2, Skip = 1, Count = 2 }
        };
        var frames = generator.Generate(ImmutableList<SessionData>.Empty, ImmutableList.Create(files)).ToArray();
        Assert.That(frames.Select(item => ((byte[])item.Body!)[0]), Is.EqualTo(new[] { 2, 3 }));
        Assert.That(frames.Select(item => item.MetaData?.Packet?.SequenceIndex), Is.EqualTo(new long[] { 0, 1 }));
    }

    [Test]
    public void Generate_BadFileFailsAtEnumerationInsteadOfSilentlyDroppingFrames()
    {
        var files = new DataSource { Name = "broken" };
        files.SetGeneratedData([new Data<object> { Body = CreatePcap([1]) }, new Data<object> { Body = new byte[] { 0 } }]);
        var generator = new FromPcap
        {
            Context = Globals.Context,
            Configuration = new FromPcapConfiguration()
        };
        using var frames = generator.Generate(ImmutableList<SessionData>.Empty, ImmutableList.Create(files)).GetEnumerator();
        Assert.That(frames.MoveNext(), Is.True);
        Assert.Throws<InvalidDataException>(() => frames.MoveNext());
    }

    [Test]
    public void Generate_CountExceedsCombinedSourcesReportsMissingFrames()
    {
        var files = new DataSource { Name = "short" };
        files.SetGeneratedData([new Data<object> { Body = CreatePcap([1]) }]);
        var generator = new FromPcap
        {
            Context = Globals.Context,
            Configuration = new FromPcapConfiguration { Count = 2 }
        };
        Assert.Throws<ArgumentException>(() =>
            generator.Generate(ImmutableList<SessionData>.Empty, ImmutableList.Create(files)).ToArray());
    }

    [Test]
    public void Generate_PreservesStorageHeadersAndPacketSourceKey()
    {
        var files = new DataSource { Name = "captures" };
        var metadata = new QaaS.Framework.SDK.Session.MetaDataObjects.MetaData
        {
            Storage = new QaaS.Framework.SDK.Session.MetaDataObjects.Storage
            {
                Key = "capture.pcap",
                Headers = new Dictionary<string, string> { ["source"] = "fixture" }
            }
        };
        files.SetGeneratedData([new Data<object> { Body = CreatePcap([1]), MetaData = metadata }]);
        var generator = new FromPcap { Context = Globals.Context, Configuration = new FromPcapConfiguration() };
        var frame = generator.Generate(ImmutableList<SessionData>.Empty, ImmutableList.Create(files)).Single();
        Assert.That(frame.MetaData!.Storage!.Key, Is.EqualTo("capture.pcap#packet=0"));
        Assert.That(frame.MetaData.Storage.Headers!["source"], Is.EqualTo("fixture"));
        Assert.That(metadata.Storage.Key, Is.EqualTo("capture.pcap"));
    }

    private static byte[] CreatePcap(params byte[][] packets)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write(0xa1b2c3d4u);
        writer.Write((ushort)2);
        writer.Write((ushort)4);
        writer.Write(0);
        writer.Write(0u);
        writer.Write(65535u);
        writer.Write(1u);

        foreach (var packet in packets)
        {
            writer.Write(1000);
            writer.Write(500);
            writer.Write((uint)packet.Length);
            writer.Write((uint)(packet.Length + 2));
            writer.Write(packet);
        }

        return stream.ToArray();
    }
}
