using System.ComponentModel.DataAnnotations;

namespace CartPulse.Shared.Dtos.Merchandising;

public class CampaignResponse
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public DateTime StartUtc { get; set; }
    public DateTime EndUtc { get; set; }
    public bool Active { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
}

public class CreateCampaignRequest
{
    [Required, MaxLength(128)]
    public string Name { get; set; } = string.Empty;

    [MaxLength(1024)]
    public string? Description { get; set; }

    [Required] public DateTime StartUtc { get; set; }
    [Required] public DateTime EndUtc { get; set; }

    public bool Active { get; set; } = true;
}

public class UpdateCampaignRequest
{
    [Required, MaxLength(128)]
    public string Name { get; set; } = string.Empty;

    [MaxLength(1024)]
    public string? Description { get; set; }

    [Required] public DateTime StartUtc { get; set; }
    [Required] public DateTime EndUtc { get; set; }

    public bool Active { get; set; } = true;
}
