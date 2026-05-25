using System.Text.Json;
using System.Text.Json.Nodes;
using CartPulse.Shared.Dtos.Versions;

namespace CartPulse.Api.Services.Versioning;

public interface IJsonDiffer
{
    IReadOnlyList<VersionDiffEntry> Diff(string? beforeJson, string? afterJson);
}

public sealed class JsonDiffer : IJsonDiffer
{
    public const string OpAdded = "added";
    public const string OpRemoved = "removed";
    public const string OpChanged = "changed";

    public IReadOnlyList<VersionDiffEntry> Diff(string? beforeJson, string? afterJson)
    {
        var beforeNode = ParseSafe(beforeJson);
        var afterNode = ParseSafe(afterJson);

        var entries = new List<VersionDiffEntry>();
        Walk("$", beforeNode, afterNode, entries);
        return entries;
    }

    private static JsonNode? ParseSafe(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }
        try
        {
            return JsonNode.Parse(json);
        }
        catch (JsonException)
        {
            return JsonValue.Create(json);
        }
    }

    private static void Walk(string path, JsonNode? before, JsonNode? after, List<VersionDiffEntry> entries)
    {
        if (before is null && after is null)
        {
            return;
        }

        if (before is null)
        {
            entries.Add(new VersionDiffEntry
            {
                Path = path,
                Op = OpAdded,
                Before = null,
                After = Clone(after)
            });
            return;
        }

        if (after is null)
        {
            entries.Add(new VersionDiffEntry
            {
                Path = path,
                Op = OpRemoved,
                Before = Clone(before),
                After = null
            });
            return;
        }

        if (before is JsonObject beforeObj && after is JsonObject afterObj)
        {
            var keys = new HashSet<string>(StringComparer.Ordinal);
            foreach (var p in beforeObj) keys.Add(p.Key);
            foreach (var p in afterObj) keys.Add(p.Key);

            foreach (var key in keys.OrderBy(k => k, StringComparer.Ordinal))
            {
                beforeObj.TryGetPropertyValue(key, out var b);
                afterObj.TryGetPropertyValue(key, out var a);
                Walk($"{path}.{key}", b, a, entries);
            }
            return;
        }

        if (before is JsonArray beforeArr && after is JsonArray afterArr)
        {
            var max = Math.Max(beforeArr.Count, afterArr.Count);
            for (var i = 0; i < max; i++)
            {
                var b = i < beforeArr.Count ? beforeArr[i] : null;
                var a = i < afterArr.Count ? afterArr[i] : null;
                Walk($"{path}[{i}]", b, a, entries);
            }
            return;
        }

        if (!RawTextEquals(before, after))
        {
            entries.Add(new VersionDiffEntry
            {
                Path = path,
                Op = OpChanged,
                Before = Clone(before),
                After = Clone(after)
            });
        }
    }

    private static bool RawTextEquals(JsonNode a, JsonNode b)
    {
        return string.Equals(a.ToJsonString(), b.ToJsonString(), StringComparison.Ordinal);
    }

    private static JsonNode? Clone(JsonNode? node)
    {
        return node is null ? null : JsonNode.Parse(node.ToJsonString());
    }
}
