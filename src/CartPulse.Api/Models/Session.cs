using CartPulse.Shared.Enums;

namespace CartPulse.Api.Models;

public class Session
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string VisitorId { get; set; } = string.Empty;
    public DateTime TimestampUtc { get; set; }
    public int CartAdditions { get; set; }
    public int CartRemovals { get; set; }
    public decimal CartValueUsd { get; set; }
    public int TotalDwellSeconds { get; set; }
    public string ExitPage { get; set; } = string.Empty;
    public FunnelStage DeepestStageReached { get; set; } = FunnelStage.Browse;
    public string? BehavioralFingerprint { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    public ICollection<SessionPageView> PageViews { get; set; } = new List<SessionPageView>();
}
