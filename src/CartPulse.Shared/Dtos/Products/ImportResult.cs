namespace CartPulse.Shared.Dtos.Products;

public class ImportError
{
    public int Row { get; set; }
    public string Field { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
}

public class ImportResult
{
    public int Inserted { get; set; }
    public int Updated { get; set; }
    public int Skipped { get; set; }
    public int TotalRows { get; set; }
    public List<ImportError> Errors { get; set; } = new();
}
