using CartPulse.Shared.Enums;

namespace CartPulse.Shared.Dtos.Sessions;

public class SessionPageViewResponse
{
    public string PageUrl { get; set; } = string.Empty;
    public int SequenceNumber { get; set; }
    public int DwellSeconds { get; set; }
    public DateTime EnteredAtUtc { get; set; }
}

public class SessionResponse
{
    public Guid Id { get; set; }
    public string VisitorId { get; set; } = string.Empty;
    public DateTime TimestampUtc { get; set; }
    public int CartAdditions { get; set; }
    public int CartRemovals { get; set; }
    public decimal CartValueUsd { get; set; }
    public int TotalDwellSeconds { get; set; }
    public string ExitPage { get; set; } = string.Empty;
    public FunnelStage DeepestStageReached { get; set; }
    public string? BehavioralFingerprint { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public List<SessionPageViewResponse> PageViews { get; set; } = new();
}
