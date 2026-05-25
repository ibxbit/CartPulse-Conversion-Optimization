using CartPulse.Shared.Enums;

namespace CartPulse.Shared.Dtos.Dashboard;

public class FunnelStageCount
{
    public FunnelStage Stage { get; set; }
    public string StageName { get; set; } = string.Empty;
    public int Count { get; set; }
}

public class FunnelResponse
{
    public DateTime? FromUtc { get; set; }
    public DateTime? ToUtc { get; set; }
    public int TotalSessions { get; set; }
    public List<FunnelStageCount> Stages { get; set; } = new();
}
