using System.Security.Cryptography;
using System.Text;
using CartPulse.Api.Models;

namespace CartPulse.Api.Services.Interventions;

public interface IVariantSelector
{
    InterventionVariant? Select(Intervention intervention, string visitorId);
}

public sealed class VariantSelector : IVariantSelector
{
    public InterventionVariant? Select(Intervention intervention, string visitorId)
    {
        if (intervention.Variants is null || intervention.Variants.Count == 0)
        {
            return null;
        }

        // Sticky-per-visitor: deterministic 0..99 bucket from (interventionId, visitorId).
        var bucket = (int)(StableHash($"{intervention.Id:N}|{visitorId}") % 100u);

        // Order is stable on tag so the same buckets always map to the same variant.
        var ordered = intervention.Variants
            .OrderBy(v => v.VariantTag, StringComparer.Ordinal)
            .ToList();

        var cumulative = 0;
        foreach (var variant in ordered)
        {
            cumulative += variant.WeightPercent;
            if (bucket < cumulative)
            {
                return variant;
            }
        }

        // Weights summed to less than 100: bucket fell in the no-show remainder.
        return null;
    }

    internal static uint StableHash(string input)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(input));
        return BitConverter.ToUInt32(bytes, 0);
    }
}
