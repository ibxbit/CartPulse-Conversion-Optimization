using System.ComponentModel.DataAnnotations;

namespace CartPulse.Shared.Dtos.Merchandising;

public class AdPlacementResponse
{
    public Guid Id { get; set; }
    public Guid CampaignId { get; set; }
    public string Channel { get; set; } = string.Empty;
    public string PlacementKey { get; set; } = string.Empty;
    public string? Creative { get; set; }
    public string? TargetUrl { get; set; }
    public bool Active { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
}

public class CreateAdPlacementRequest
{
    [Required] public Guid CampaignId { get; set; }
    [Required, MaxLength(64)] public string Channel { get; set; } = string.Empty;
    [Required, MaxLength(64)] public string PlacementKey { get; set; } = string.Empty;
    [MaxLength(2048)] public string? Creative { get; set; }
    [MaxLength(512)] public string? TargetUrl { get; set; }
    public bool Active { get; set; } = true;
}

public class UpdateAdPlacementRequest
{
    [MaxLength(2048)] public string? Creative { get; set; }
    [MaxLength(512)] public string? TargetUrl { get; set; }
    public bool Active { get; set; } = true;
}
