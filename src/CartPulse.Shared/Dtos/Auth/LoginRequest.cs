using System.ComponentModel.DataAnnotations;

namespace CartPulse.Shared.Dtos.Auth;

public class LoginRequest
{
    [Required, MaxLength(64)]
    public string Username { get; set; } = string.Empty;

    [Required, MaxLength(256)]
    public string Password { get; set; } = string.Empty;
}
