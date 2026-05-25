using System.ComponentModel.DataAnnotations;
using CartPulse.Shared.Enums;

namespace CartPulse.Shared.Dtos.Users;

public class UpdateRoleRequest
{
    [Required]
    public UserRole Role { get; set; }
}
