using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using QaaS.Common.Generators.FromDataSourcesGenerators;
using QaaS.Framework.Configurations.CustomValidationAttributes;

namespace QaaS.Common.Generators.ConfigurationObjects.FromDataSourcesConfigurations;

/// <summary>Configures selection of frames from classic PCAP files by <see cref="FromPcap"/>.</summary>
/// <remarks>Selection uses captured lengths. Skip and Count apply across all supplied files.</remarks>
/// <qaas-docs group="Existing data sources" subgroup="Pcap files" />
[PropertyComparison(
    nameof(MinPacketSize),
    nameof(MaxPacketSize),
    PropertyComparisonOperator.LessThanOrEqual
)]
[Display(Name = nameof(FromPcap))]
[Description("Expands classic PCAP source items into one raw frame per item in file order")]
public record FromPcapConfiguration : BaseFromDataSourcesConfiguration
{
    /// <summary>Inclusive maximum captured length in bytes. Zero or omission removes the upper bound.</summary>
    [
        Range(0, int.MaxValue),
        Description("Maximum captured frame size in bytes. Zero means no limit"),
        DefaultValue(null)
    ]
    public int? MaxPacketSize
    {
        get;
        set => field = value == 0 ? null : value;
    }

    /// <summary>Inclusive minimum captured length in bytes. Omit to include frames of any size.</summary>
    [
        Range(0, int.MaxValue),
        Description("Minimum captured frame size in bytes"),
        DefaultValue(null)
    ]
    public int? MinPacketSize { get; set; }

    /// <summary>Number of size-matched frames to discard before applying Count.</summary>
    [
        Range(0, int.MaxValue),
        Description("Number of matching frames to skip across all files"),
        DefaultValue(null)
    ]
    public int? Skip { get; set; }
}
