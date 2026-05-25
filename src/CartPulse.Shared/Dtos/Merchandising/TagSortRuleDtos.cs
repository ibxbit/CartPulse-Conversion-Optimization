using System.ComponentModel.DataAnnotations;

namespace CartPulse.Shared.Dtos.Merchandising;

public class TagSortRuleResponse
{
    public Guid Id { get; set; }
    public string Channel { get; set; } = string.Empty;
    public string Tag { get; set; } = string.Empty;
    public int SortPriority { get; set; }
    public string SortDirection { get; set; } = "Asc";
    public bool Active { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
}

public class CreateTagSortRuleRequest
{
    [Required, MaxLength(64)] public string Channel { get; set; } = string.Empty;
    [Required, MaxLength(64)] public string Tag { get; set; } = string.Empty;
    [Range(0, int.MaxValue)] public int SortPriority { get; set; }
    [Required, RegularExpression("Asc|Desc", ErrorMessage = "SortDirection must be Asc or Desc.")]
    public string SortDirection { get; set; } = "Asc";
    public bool Active { get; set; } = true;
}

public class UpdateTagSortRuleRequest
{
    [Range(0, int.MaxValue)] public int SortPriority { get; set; }
    [Required, RegularExpression("Asc|Desc", ErrorMessage = "SortDirection must be Asc or Desc.")]
    public string SortDirection { get; set; } = "Asc";
    public bool Active { get; set; } = true;
}
