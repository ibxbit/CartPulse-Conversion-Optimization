using System.ComponentModel.DataAnnotations;
using CartPulse.Shared.Enums;

namespace CartPulse.Shared.Dtos.Users;

public class CreateUserRequest
{
    [Required, MinLength(3), MaxLength(64)]
    public string Username { get; set; } = string.Empty;

    [Required, MinLength(8), MaxLength(256)]
    public string Password { get; set; } = string.Empty;

    [Required]
    public UserRole Role { get; set; } = UserRole.Analyst;
}
