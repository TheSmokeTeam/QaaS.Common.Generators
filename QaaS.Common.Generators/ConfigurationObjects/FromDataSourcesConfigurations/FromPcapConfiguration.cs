using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using QaaS.Framework.Configurations.CustomValidationAttributes;
using QaaS.Common.Generators.FromDataSourcesGenerators;

namespace QaaS.Common.Generators.ConfigurationObjects.FromDataSourcesConfigurations;

/// <summary>
/// Configuration for <see cref="FromPcap"/>.
/// </summary>
/// <qaas-docs group="Existing data sources" subgroup="Pcap files" />
[PropertyComparison(nameof(MinPacketSize), nameof(MaxPacketSize), PropertyComparisonOperator.LessThanOrEqual)]
[Display(Name = nameof(FromPcap))]
[Description("Expands binary PCAP or PCAPNG source items into one raw frame per item in file order")]
public record FromPcapConfiguration : BaseFromDataSourcesConfiguration
{
    [Range(0, int.MaxValue), Description("Maximum captured frame size in bytes. Zero means no limit"), DefaultValue(null)]
    public int? MaxPacketSize { get; set => field = value == 0 ? null : value; }

    [Range(0, int.MaxValue), Description("Minimum captured frame size in bytes"), DefaultValue(null)]
    public int? MinPacketSize { get; set; }

    [Range(0, int.MaxValue), Description("Number of matching frames to skip across all files"), DefaultValue(null)]
    public int? Skip { get; set; }
}
