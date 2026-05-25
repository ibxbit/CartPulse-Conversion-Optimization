using CartPulse.Shared.Enums;

namespace CartPulse.Shared.Dtos.Sessions;

public class SessionListItem
{
    public Guid Id { get; set; }
    public string VisitorId { get; set; } = string.Empty;
    public DateTime TimestampUtc { get; set; }
    public int CartAdditions { get; set; }
    public int CartRemovals { get; set; }
    public int TotalDwellSeconds { get; set; }
    public string ExitPage { get; set; } = string.Empty;
    public FunnelStage DeepestStageReached { get; set; }
}
