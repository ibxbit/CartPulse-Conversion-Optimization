using CartPulse.Shared.Enums;

namespace CartPulse.Api.Models;

public class Role
{
    public int Id { get; set; }
    public UserRole Code { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
}
