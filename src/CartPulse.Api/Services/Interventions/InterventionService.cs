using System.Text.Json;
using CartPulse.Api.Data;
using CartPulse.Api.Models;
using CartPulse.Api.Services.Canary;
using CartPulse.Api.Services.Versioning;
using CartPulse.Shared.Dtos.Interventions;
using CartPulse.Shared.Enums;
using Microsoft.EntityFrameworkCore;

namespace CartPulse.Api.Services.Interventions;

public enum InterventionStatus
{
    Success = 0,
    NotFound = 1,
    Validation = 2,
    Conflict = 3
}

public sealed record InterventionResult(
    InterventionStatus Status,
    string? ErrorCode = null,
    string? Message = null,
    InterventionResponse? Payload = null);

public interface IInterventionService
{
    public const int CountdownDurationMinutes = 15;

    Task<List<InterventionResponse>> ListAsync(InterventionType? type, bool? activeOnly, CancellationToken ct);
    Task<InterventionResponse?> GetAsync(Guid id, CancellationToken ct);
    Task<InterventionResult> CreateAsync(CreateInterventionRequest request, Guid? actorId, CancellationToken ct);
    Task<InterventionResult> UpdateAsync(Guid id, UpdateInterventionRequest request, Guid? actorId, CancellationToken ct);
    Task<InterventionResult> DeleteAsync(Guid id, Guid? actorId, CancellationToken ct);
    Task<InterventionPreviewResponse> PreviewAsync(Guid id, InterventionPreviewRequest request, CancellationToken ct);
}

public sealed class InterventionService : IInterventionService
{
    public const string EntityType = "Intervention";

    private readonly AppDbContext _db;
    private readonly IConfigVersionService _versions;
    private readonly IVariantSelector _selector;
    private readonly ICooldownTracker _cooldown;
    private readonly ICanaryAssignmentService _canary;

    public InterventionService(
        AppDbContext db,
        IConfigVersionService versions,
        IVariantSelector selector,
        ICooldownTracker cooldown,
        ICanaryAssignmentService canary)
    {
        _db = db;
        _versions = versions;
        _selector = selector;
        _cooldown = cooldown;
        _canary = canary;
    }

    public async Task<List<InterventionResponse>> ListAsync(InterventionType? type, bool? activeOnly, CancellationToken ct)
    {
        var q = _db.Interventions.Include(i => i.Variants).AsNoTracking().AsQueryable();
        if (type.HasValue) q = q.Where(i => i.Type == type.Value);
        if (activeOnly == true) q = q.Where(i => i.Active);

        var rows = await q.OrderByDescending(i => i.Priority).ThenBy(i => i.Name).ToListAsync(ct);
        return rows.Select(Map).ToList();
    }

    public async Task<InterventionResponse?> GetAsync(Guid id, CancellationToken ct)
    {
        var intervention = await _db.Interventions
            .AsNoTracking()
            .Include(i => i.Variants)
            .FirstOrDefaultAsync(i => i.Id == id, ct);
        return intervention is null ? null : Map(intervention);
    }

    public async Task<InterventionResult> CreateAsync(CreateInterventionRequest request, Guid? actorId, CancellationToken ct)
    {
        var validation = ValidateTypeFields(request.Type,
            request.DiscountPercent, request.FreeShippingThresholdUsd,
            request.CountdownMinutes, request.MessageTemplate);
        if (validation is not null) return validation;

        var variantValidation = ValidateVariants(request.Variants);
        if (variantValidation is not null) return variantValidation;

        var nowUtc = DateTime.UtcNow;
        var intervention = new Intervention
        {
            Name = request.Name.Trim(),
            Type = request.Type,
            Priority = request.Priority,
            CooldownHours = request.CooldownHours,
            DiscountPercent = request.DiscountPercent,
            FreeShippingThresholdUsd = request.FreeShippingThresholdUsd,
            CountdownMinutes = NormalizeCountdown(request.Type, request.CountdownMinutes),
            MessageTemplate = request.MessageTemplate,
            Active = request.Active,
            CreatedAtUtc = nowUtc,
            UpdatedAtUtc = nowUtc
        };

        foreach (var v in request.Variants)
        {
            intervention.Variants.Add(new InterventionVariant
            {
                VariantTag = v.VariantTag.Trim(),
                WeightPercent = v.WeightPercent,
                Payload = v.Payload,
                CreatedAtUtc = nowUtc
            });
        }

        _db.Interventions.Add(intervention);
        await _db.SaveChangesAsync(ct);

        await _versions.SnapshotAsync(EntityType, intervention.Id.ToString(),
            Serialize(intervention), actorId, "create", ct);

        return new InterventionResult(InterventionStatus.Success, Payload: Map(intervention));
    }

    public async Task<InterventionResult> UpdateAsync(Guid id, UpdateInterventionRequest request, Guid? actorId, CancellationToken ct)
    {
        var validation = ValidateTypeFields(request.Type,
            request.DiscountPercent, request.FreeShippingThresholdUsd,
            request.CountdownMinutes, request.MessageTemplate);
        if (validation is not null) return validation;

        var variantValidation = ValidateVariants(request.Variants);
        if (variantValidation is not null) return variantValidation;

        var intervention = await _db.Interventions
            .Include(i => i.Variants)
            .FirstOrDefaultAsync(i => i.Id == id, ct);
        if (intervention is null)
        {
            return new InterventionResult(InterventionStatus.NotFound, "intervention_not_found");
        }

        intervention.Name = request.Name.Trim();
        intervention.Type = request.Type;
        intervention.Priority = request.Priority;
        intervention.CooldownHours = request.CooldownHours;
        intervention.DiscountPercent = request.DiscountPercent;
        intervention.FreeShippingThresholdUsd = request.FreeShippingThresholdUsd;
        intervention.CountdownMinutes = NormalizeCountdown(request.Type, request.CountdownMinutes);
        intervention.MessageTemplate = request.MessageTemplate;
        intervention.Active = request.Active;
        intervention.UpdatedAtUtc = DateTime.UtcNow;

        _db.InterventionVariants.RemoveRange(intervention.Variants);
        intervention.Variants.Clear();
        foreach (var v in request.Variants)
        {
            intervention.Variants.Add(new InterventionVariant
            {
                VariantTag = v.VariantTag.Trim(),
                WeightPercent = v.WeightPercent,
                Payload = v.Payload,
                CreatedAtUtc = DateTime.UtcNow
            });
        }

        await _db.SaveChangesAsync(ct);
        await _versions.SnapshotAsync(EntityType, intervention.Id.ToString(),
            Serialize(intervention), actorId, "update", ct);
        return new InterventionResult(InterventionStatus.Success, Payload: Map(intervention));
    }

    public async Task<InterventionResult> DeleteAsync(Guid id, Guid? actorId, CancellationToken ct)
    {
        var intervention = await _db.Interventions
            .Include(i => i.Variants)
            .FirstOrDefaultAsync(i => i.Id == id, ct);
        if (intervention is null)
        {
            return new InterventionResult(InterventionStatus.NotFound, "intervention_not_found");
        }
        var snapshot = Serialize(intervention);
        _db.Interventions.Remove(intervention);
        await _db.SaveChangesAsync(ct);
        await _versions.SnapshotAsync(EntityType, id.ToString(), snapshot, actorId, "delete", ct);
        return new InterventionResult(InterventionStatus.Success);
    }

    public async Task<InterventionPreviewResponse> PreviewAsync(Guid id, InterventionPreviewRequest request, CancellationToken ct)
    {
        var response = new InterventionPreviewResponse { InterventionId = id };

        var intervention = await _db.Interventions
            .Include(i => i.Variants)
            .FirstOrDefaultAsync(i => i.Id == id, ct);
        if (intervention is null)
        {
            response.Status = "not_found";
            return response;
        }
        if (!intervention.Active)
        {
            response.Status = "inactive";
            return response;
        }

        var visitorId = request.VisitorId?.Trim() ?? string.Empty;
        if (string.IsNullOrEmpty(visitorId))
        {
            response.Status = "no_visitor";
            return response;
        }

        var cooldown = await _cooldown.CheckAsync(intervention.Id, intervention.CooldownHours, visitorId, ct);
        if (cooldown.InCooldown)
        {
            response.Status = "in_cooldown";
            response.CooldownUntilUtc = cooldown.CooldownUntilUtc;
            return response;
        }

        // Canary gating: when an active canary covers this intervention, only the canary
        // cohort sees the intervention. Control-cohort visitors short-circuit to "control".
        var canary = await _canary.ResolveAsync(EntityType, intervention.Id.ToString(), visitorId, ct);
        if (canary.HasActiveCanary && !canary.InCanary)
        {
            response.Status = "control";
            return response;
        }

        var variant = _selector.Select(intervention, visitorId);

        if (intervention.Variants.Count > 0 && variant is null)
        {
            response.Status = "no_variants";
            return response;
        }

        response.Status = "rendered";
        response.VariantId = variant?.Id;
        response.VariantTag = variant?.VariantTag;
        response.Payload = variant?.Payload;

        if (request.RecordTrigger)
        {
            var trigger = await _cooldown.RecordTriggerAsync(intervention.Id, variant?.Id, visitorId, ct);
            response.TriggerId = trigger.Id;
        }

        return response;
    }

    private InterventionResult? ValidateTypeFields(
        InterventionType type,
        decimal? discount,
        decimal? freeShippingThreshold,
        int? countdownMinutes,
        string? messageTemplate)
    {
        switch (type)
        {
            case InterventionType.PercentageDiscount:
                if (!discount.HasValue || discount < 5m || discount > 25m)
                {
                    return new InterventionResult(InterventionStatus.Validation, "invalid_discount",
                        "PercentageDiscount requires DiscountPercent in [5, 25].");
                }
                break;
            case InterventionType.FreeShippingThreshold:
                if (!freeShippingThreshold.HasValue || freeShippingThreshold < 0)
                {
                    return new InterventionResult(InterventionStatus.Validation, "invalid_threshold",
                        "FreeShippingThreshold requires a non-negative FreeShippingThresholdUsd.");
                }
                break;
            case InterventionType.CountdownOffer:
                if (countdownMinutes.HasValue && countdownMinutes.Value != IInterventionService.CountdownDurationMinutes)
                {
                    return new InterventionResult(InterventionStatus.Validation, "invalid_countdown",
                        $"CountdownOffer duration is fixed at {IInterventionService.CountdownDurationMinutes} minutes.");
                }
                break;
            case InterventionType.UrgencyMessage:
                if (string.IsNullOrWhiteSpace(messageTemplate))
                {
                    return new InterventionResult(InterventionStatus.Validation, "missing_message",
                        "UrgencyMessage requires a non-empty MessageTemplate.");
                }
                break;
            case InterventionType.BundleSuggestion:
                break;
        }
        return null;
    }

    private static InterventionResult? ValidateVariants(List<InterventionVariantInput> variants)
    {
        if (variants is null || variants.Count == 0) return null;

        var seenTags = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var totalWeight = 0;
        foreach (var v in variants)
        {
            if (string.IsNullOrWhiteSpace(v.VariantTag))
            {
                return new InterventionResult(InterventionStatus.Validation, "invalid_variant_tag",
                    "Each variant must have a non-empty VariantTag.");
            }
            if (!seenTags.Add(v.VariantTag.Trim()))
            {
                return new InterventionResult(InterventionStatus.Validation, "duplicate_variant_tag",
                    $"Variant tag '{v.VariantTag}' is duplicated.");
            }
            if (v.WeightPercent < 0 || v.WeightPercent > 100)
            {
                return new InterventionResult(InterventionStatus.Validation, "invalid_variant_weight",
                    "Each variant WeightPercent must be in [0, 100].");
            }
            totalWeight += v.WeightPercent;
        }
        if (totalWeight > 100)
        {
            return new InterventionResult(InterventionStatus.Validation, "weights_exceed_100",
                $"Sum of variant weights is {totalWeight}; must not exceed 100.");
        }
        return null;
    }

    private static int? NormalizeCountdown(InterventionType type, int? countdownMinutes)
    {
        return type == InterventionType.CountdownOffer
            ? IInterventionService.CountdownDurationMinutes
            : countdownMinutes;
    }

    internal static InterventionResponse Map(Intervention i) => new()
    {
        Id = i.Id,
        Name = i.Name,
        Type = i.Type,
        Priority = i.Priority,
        CooldownHours = i.CooldownHours,
        DiscountPercent = i.DiscountPercent,
        FreeShippingThresholdUsd = i.FreeShippingThresholdUsd,
        CountdownMinutes = i.CountdownMinutes,
        MessageTemplate = i.MessageTemplate,
        Active = i.Active,
        CreatedAtUtc = i.CreatedAtUtc,
        UpdatedAtUtc = i.UpdatedAtUtc,
        Variants = i.Variants
            .OrderBy(v => v.VariantTag, StringComparer.Ordinal)
            .Select(v => new InterventionVariantResponse
            {
                Id = v.Id,
                VariantTag = v.VariantTag,
                WeightPercent = v.WeightPercent,
                Payload = v.Payload,
                CreatedAtUtc = v.CreatedAtUtc
            }).ToList()
    };

    internal static string Serialize(Intervention i) => JsonSerializer.Serialize(new
    {
        i.Id,
        i.Name,
        Type = i.Type.ToString(),
        i.Priority,
        i.CooldownHours,
        i.DiscountPercent,
        i.FreeShippingThresholdUsd,
        i.CountdownMinutes,
        i.MessageTemplate,
        i.Active,
        Variants = i.Variants.Select(v => new
        {
            v.Id, v.VariantTag, v.WeightPercent, v.Payload
        })
    });
}
