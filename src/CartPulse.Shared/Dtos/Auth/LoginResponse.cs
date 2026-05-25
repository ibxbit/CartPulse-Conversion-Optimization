using CartPulse.Shared.Enums;

namespace CartPulse.Shared.Dtos.Auth;

public class LoginResponse
{
    public string Token { get; set; } = string.Empty;
    public DateTime ExpiresUtc { get; set; }
    public Guid UserId { get; set; }
    public string Username { get; set; } = string.Empty;
    public UserRole Role { get; set; }
}
