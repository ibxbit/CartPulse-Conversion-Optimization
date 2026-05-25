namespace CartPulse.Shared.Dtos.Dashboard;

// Surface for the "recent abandonment rate" KPI on the dashboard. The
// numbers here are computed by the same service the alert scanner uses, so
// the dashboard cell and a "Cart abandonment spike: X%" notification always
// reflect the same rate (within the time elapsed between the two reads).
public sealed class RecentAbandonmentResponse
{
    public int WindowMinutes { get; init; }
    public int Samples { get; init; }
    public int Abandoned { get; init; }
    public int Completed { get; init; }
    // Fractional rate (0..1).
    public decimal Rate { get; init; }
    // Percentage rate (0..100, 1 dp), matching the alert title format
    // ("Cart abandonment spike: 80.0% in last hour").
    public decimal RatePercent { get; init; }
    public DateTime AsOfUtc { get; init; }
    // Threshold at which the alert scanner emits a notification, exposed so
    // the dashboard can visually mark whether the current rate is above it.
    public decimal AlertThresholdPercent { get; init; }
    public int AlertMinSamples { get; init; }
}
