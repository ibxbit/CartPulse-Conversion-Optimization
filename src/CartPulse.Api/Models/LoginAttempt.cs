namespace CartPulse.Api.Models;

public class LoginAttempt
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid? UserId { get; set; }
    public User? User { get; set; }
    public string AttemptedUsername { get; set; } = string.Empty;
    public bool Success { get; set; }
    public DateTime AttemptedAtUtc { get; set; } = DateTime.UtcNow;
    public string? IpAddress { get; set; }
    public string? FailureReason { get; set; }
}
