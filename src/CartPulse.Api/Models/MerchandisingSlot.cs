namespace CartPulse.Api.Models;

public class MerchandisingSlot
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CampaignId { get; set; }
    public Campaign Campaign { get; set; } = null!;
    public string Channel { get; set; } = string.Empty;
    public string SlotKey { get; set; } = string.Empty;
    public Guid? ProductId { get; set; }
    public int Position { get; set; }
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
}
