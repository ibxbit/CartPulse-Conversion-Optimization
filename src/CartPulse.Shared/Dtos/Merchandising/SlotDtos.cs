using System.ComponentModel.DataAnnotations;

namespace CartPulse.Shared.Dtos.Merchandising;

public class SlotResponse
{
    public Guid Id { get; set; }
    public Guid CampaignId { get; set; }
    public string Channel { get; set; } = string.Empty;
    public string SlotKey { get; set; } = string.Empty;
    public Guid? ProductId { get; set; }
    public string? ProductSku { get; set; }
    public int Position { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
}

public class CreateSlotRequest
{
    [Required] public Guid CampaignId { get; set; }
    [Required, MaxLength(64)] public string Channel { get; set; } = string.Empty;
    [Required, MaxLength(64)] public string SlotKey { get; set; } = string.Empty;
    public Guid? ProductId { get; set; }
    [Range(0, int.MaxValue)] public int Position { get; set; }
}

public class UpdateSlotRequest
{
    public Guid? ProductId { get; set; }
    [Range(0, int.MaxValue)] public int Position { get; set; }
}
