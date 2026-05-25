using System.ComponentModel.DataAnnotations;

namespace CartPulse.Shared.Dtos.Users;

public class ResetPasswordRequest
{
    [Required, MinLength(8), MaxLength(256)]
    public string NewPassword { get; set; } = string.Empty;
}
