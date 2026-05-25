namespace CartPulse.Shared.Dtos.Dashboard;

public class HeatmapBucket
{
    public int Hour { get; set; }
    public int SessionCount { get; set; }
}

public class HeatmapResponse
{
    public string Date { get; set; } = string.Empty;
    public string Timezone { get; set; } = string.Empty;
    public int TotalSessions { get; set; }
    public List<HeatmapBucket> Buckets { get; set; } = new();
}
