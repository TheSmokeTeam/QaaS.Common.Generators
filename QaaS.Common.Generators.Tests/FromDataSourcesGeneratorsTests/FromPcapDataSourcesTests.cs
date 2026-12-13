using System.Collections.Immutable;
using System.ComponentModel.DataAnnotations;
using NUnit.Framework;
using QaaS.Common.Generators.ConfigurationObjects.FromDataSourcesConfigurations;
using QaaS.Common.Generators.FromDataSourcesGenerators;
using QaaS.Common.Generators.Tests.ConfigurationObjects;
using QaaS.Framework.SDK.DataSourceObjects;
using QaaS.Framework.SDK.Session.DataObjects;
using SessionData = QaaS.Framework.SDK.Session.SessionDataObjects.SessionData;

namespace QaaS.Common.Generators.Tests.FromDataSourcesGeneratorsTests;

[TestFixture]
public class FromPcapDataSourcesTests
{
    [Test]
    public void Generate_PreservesFrameOrderBytesAndMetadata()
    {
        var first = new byte[] { 1, 2, 3 };
        var second = new byte[] { 4, 5, 6, 7 };
        var source = new DataSource { Name = "capture" };
        source.SetGeneratedData([
            new Data<object> { Body = CreatePcap(first, second) }
        ]);

        var generator = new FromPcapDataSources
        {
            Context = Globals.Context,
            Configuration = new FromPcapDataSourcesConfiguration()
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
    public void Generate_AppliesFiltersSkipAndCountAcrossSources()
    {
        var first = new DataSource { Name = "first" };
        first.SetGeneratedData([
            new Data<object> { Body = CreatePcap([1], [2, 3]) }
        ]);
        var second = new DataSource { Name = "second" };
        second.SetGeneratedData([
            new Data<object> { Body = CreatePcap([4, 5, 6]) }
        ]);

        var generator = new FromPcapDataSources
        {
            Context = Globals.Context,
            Configuration = new FromPcapDataSourcesConfiguration
            {
                MinPacketSize = 2,
                Skip = 1,
                Count = 1
            }
        };

        var result = generator.Generate(
            ImmutableList<SessionData>.Empty,
            ImmutableList.Create(first, second)).ToList();

        Assert.That(result, Has.Count.EqualTo(1));
        Assert.That((byte[])result[0].Body!, Is.EqualTo(new byte[] { 4, 5, 6 }));
    }

    [Test]
    public void Configuration_RejectsMinimumPacketSizeAboveMaximum()
    {
        var configuration = new FromPcapDataSourcesConfiguration
        {
            MinPacketSize = 10,
            MaxPacketSize = 5
        };
        var results = new List<ValidationResult>();

        var isValid = Validator.TryValidateObject(
            configuration,
            new ValidationContext(configuration),
            results,
            validateAllProperties: true);

        Assert.That(isValid, Is.False);
        Assert.That(results.Single().ErrorMessage, Does.Contain("less than or equal to"));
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
