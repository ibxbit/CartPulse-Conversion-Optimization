namespace CartPulse.Api.Models;

public class SessionPageView
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid SessionId { get; set; }
    public Session Session { get; set; } = null!;
    public string PageUrl { get; set; } = string.Empty;
    public int SequenceNumber { get; set; }
    public int DwellSeconds { get; set; }
    public DateTime EnteredAtUtc { get; set; }
}
