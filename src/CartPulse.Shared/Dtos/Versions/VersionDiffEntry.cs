using System.Text.Json.Nodes;

namespace CartPulse.Shared.Dtos.Versions;

public class VersionDiffEntry
{
    public string Path { get; set; } = string.Empty;
    public string Op { get; set; } = string.Empty;
    public JsonNode? Before { get; set; }
    public JsonNode? After { get; set; }
}
