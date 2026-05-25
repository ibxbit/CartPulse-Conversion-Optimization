namespace CartPulse.Api.Models;

public class AdPlacement
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CampaignId { get; set; }
    public Campaign Campaign { get; set; } = null!;
    public string Channel { get; set; } = string.Empty;
    public string PlacementKey { get; set; } = string.Empty;
    public string? Creative { get; set; }
    public string? TargetUrl { get; set; }
    public bool Active { get; set; } = true;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
}
