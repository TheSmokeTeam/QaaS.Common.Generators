using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using QaaS.Common.Generators.FromDataSourcesGenerators;

namespace QaaS.Common.Generators.ConfigurationObjects.FromDataSourcesConfigurations;

/// <summary>
/// Configuration for <see cref="FromPcap"/>.
/// </summary>
/// <qaas-docs group="Existing data sources" subgroup="Pcap files" />
[Display(Name = nameof(FromPcap))]
[Description("Expands binary PCAP or PCAPNG source items into one raw frame per item in file order")]
public record FromPcapConfiguration : BaseFromDataSourcesConfiguration, IValidatableObject
{
    /// <summary>Skips larger frames, measured in captured bytes.</summary>
    [Range(0, int.MaxValue), Description("Maximum packet size in bytes. Larger packets are skipped. 0 or null means no limit.")]
    public int? MaxPacketSize { get; init; }

    /// <summary>Skips smaller frames, measured in captured bytes.</summary>
    [Range(0, int.MaxValue), Description("Minimum packet size in bytes. Smaller packets are skipped. 0 or null means no limit.")]
    public int? MinPacketSize { get; init; }

    /// <summary>Number of initial packets to skip across all source files.</summary>
    [Range(0, int.MaxValue), Description("Number of initial packets to skip across all source files. 0 or null means no skip.")]
    public int? Skip { get; init; }

    /// <summary>Checks the inclusive frame size range.</summary>
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (MaxPacketSize is > 0 && MinPacketSize > MaxPacketSize)
            yield return new ValidationResult("MinPacketSize cannot exceed MaxPacketSize.",
                [nameof(MinPacketSize), nameof(MaxPacketSize)]);
    }
}
