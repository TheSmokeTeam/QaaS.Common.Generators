using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Diagnostics.CodeAnalysis;
using QaaS.Common.Generators.FromDataSourcesGenerators;
using QaaS.Framework.Configurations.CustomValidationAttributes;

namespace QaaS.Common.Generators.ConfigurationObjects.FromDataSourcesConfigurations;

/// <summary>
/// Configuration for <see cref="FromPcapDataSources"/>.
/// </summary>
/// <qaas-docs group="Existing data sources" subgroup="Pcap files" />
[ExcludeFromCodeCoverage]
[PropertyComparison(nameof(MinPacketSize), nameof(MaxPacketSize), PropertyComparisonOperator.LessThanOrEqual)]
[Description("Generates one raw packet data item per frame in pcap or pcapng data source files")]
public record FromPcapDataSourcesConfiguration : BaseFromDataSourcesConfiguration
{
    /// <summary>Maximum packet size in bytes; larger packets are skipped.</summary>
    [Range(0, int.MaxValue), Description("Maximum packet size in bytes. Larger packets are skipped. 0 or null means no limit.")]
    public int? MaxPacketSize { get; init; }

    /// <summary>Minimum packet size in bytes; smaller packets are skipped.</summary>
    [Range(0, int.MaxValue), Description("Minimum packet size in bytes. Smaller packets are skipped. 0 or null means no limit.")]
    public int? MinPacketSize { get; init; }

    /// <summary>Number of initial packets to skip across all source files.</summary>
    [Range(0, int.MaxValue), Description("Number of initial packets to skip across all source files. 0 or null means no skip.")]
    public int? Skip { get; init; }
}
