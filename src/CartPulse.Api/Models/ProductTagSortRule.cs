namespace CartPulse.Api.Models;

public class ProductTagSortRule
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Channel { get; set; } = string.Empty;
    public string Tag { get; set; } = string.Empty;
    public int SortPriority { get; set; }
    public string SortDirection { get; set; } = "Asc";
    public bool Active { get; set; } = true;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
}
