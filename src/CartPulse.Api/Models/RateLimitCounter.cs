namespace CartPulse.Api.Models;

public class RateLimitCounter
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string SessionKey { get; set; } = string.Empty;
    public DateTime WindowStartUtc { get; set; }
    public int RequestCount { get; set; }
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
}
