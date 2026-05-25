using System.ComponentModel.DataAnnotations;

namespace CartPulse.Shared.Dtos.Versions;

public class RevertRequest
{
    [MaxLength(512)]
    public string? Note { get; set; }
}
