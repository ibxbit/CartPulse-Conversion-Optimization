using CartPulse.Api.Models;
using CartPulse.Api.Security;
using Microsoft.EntityFrameworkCore;

namespace CartPulse.Api.Data;

public class AppDbContext : DbContext
{
    private readonly IFieldEncryptor? _encryptor;

    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
    {
    }

    public AppDbContext(DbContextOptions<AppDbContext> options, IFieldEncryptor encryptor) : base(options)
    {
        _encryptor = encryptor;
    }

    public DbSet<User> Users => Set<User>();
    public DbSet<Role> Roles => Set<Role>();
    public DbSet<LoginAttempt> LoginAttempts => Set<LoginAttempt>();
    public DbSet<Session> Sessions => Set<Session>();
    public DbSet<SessionPageView> SessionPageViews => Set<SessionPageView>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<AbandonmentRule> AbandonmentRules => Set<AbandonmentRule>();
    public DbSet<Intervention> Interventions => Set<Intervention>();
    public DbSet<InterventionVariant> InterventionVariants => Set<InterventionVariant>();
    public DbSet<InterventionTrigger> InterventionTriggers => Set<InterventionTrigger>();
    public DbSet<Coupon> Coupons => Set<Coupon>();
    public DbSet<CouponRedemption> CouponRedemptions => Set<CouponRedemption>();
    public DbSet<Campaign> Campaigns => Set<Campaign>();
    public DbSet<MerchandisingSlot> MerchandisingSlots => Set<MerchandisingSlot>();
    public DbSet<AdPlacement> AdPlacements => Set<AdPlacement>();
    public DbSet<FlashSale> FlashSales => Set<FlashSale>();
    public DbSet<ProductTagSortRule> ProductTagSortRules => Set<ProductTagSortRule>();
    public DbSet<ConfigVersion> ConfigVersions => Set<ConfigVersion>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<NotificationRead> NotificationReads => Set<NotificationRead>();
    public DbSet<CanaryAssignment> CanaryAssignments => Set<CanaryAssignment>();
    public DbSet<CanaryConfig> CanaryConfigs => Set<CanaryConfig>();
    public DbSet<RateLimitCounter> RateLimitCounters => Set<RateLimitCounter>();
    public DbSet<SessionAbandonmentTag> SessionAbandonmentTags => Set<SessionAbandonmentTag>();
    public DbSet<ReportExport> ReportExports => Set<ReportExport>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        base.OnModelCreating(b);

        var encryptedConverter = _encryptor is null
            ? null
            : new EncryptedStringConverter(_encryptor);

        // ----- User -----
        b.Entity<User>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.Username).IsUnique();
            e.Property(x => x.Username).IsRequired().HasMaxLength(64);
            var pw = e.Property(x => x.PasswordHash).IsRequired().HasMaxLength(512);
            if (encryptedConverter is not null) pw.HasConversion(encryptedConverter);
            e.Property(x => x.Role).HasConversion<int>();
        });

        // ----- Role -----
        b.Entity<Role>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.Code).IsUnique();
            e.Property(x => x.Code).HasConversion<int>();
            e.Property(x => x.Name).IsRequired().HasMaxLength(64);
            e.Property(x => x.Description).HasMaxLength(256);
        });

        // ----- LoginAttempt -----
        b.Entity<LoginAttempt>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.AttemptedAtUtc);
            e.HasIndex(x => x.AttemptedUsername);
            e.Property(x => x.AttemptedUsername).IsRequired().HasMaxLength(64);
            e.Property(x => x.IpAddress).HasMaxLength(64);
            e.Property(x => x.FailureReason).HasMaxLength(256);
            e.HasOne(x => x.User)
             .WithMany(u => u.LoginAttempts)
             .HasForeignKey(x => x.UserId)
             .OnDelete(DeleteBehavior.SetNull);
        });

        // ----- Session -----
        b.Entity<Session>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.VisitorId, x.TimestampUtc }).IsUnique();
            e.HasIndex(x => x.TimestampUtc);
            e.Property(x => x.VisitorId).IsRequired().HasMaxLength(128);
            e.Property(x => x.ExitPage).HasMaxLength(512);
            var fp = e.Property(x => x.BehavioralFingerprint).HasMaxLength(2048);
            if (encryptedConverter is not null) fp.HasConversion(encryptedConverter);
            e.Property(x => x.CartValueUsd).HasColumnType("decimal(18,2)");
            e.Property(x => x.DeepestStageReached).HasConversion<int>();
        });

        // ----- SessionPageView -----
        b.Entity<SessionPageView>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.SessionId);
            e.Property(x => x.PageUrl).IsRequired().HasMaxLength(512);
            e.HasOne(x => x.Session)
             .WithMany(s => s.PageViews)
             .HasForeignKey(x => x.SessionId)
             .OnDelete(DeleteBehavior.Cascade);
        });

        // ----- Product -----
        b.Entity<Product>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.Sku).IsUnique();
            e.HasIndex(x => x.Category);
            e.Property(x => x.Sku).IsRequired().HasMaxLength(64);
            e.Property(x => x.Name).IsRequired().HasMaxLength(256);
            e.Property(x => x.Category).IsRequired().HasMaxLength(128);
            e.Property(x => x.PriceUsd).HasColumnType("decimal(18,2)");
            e.Property(x => x.MarginPercent).HasColumnType("decimal(5,2)");
            e.Property(x => x.AbandonmentRate).HasColumnType("decimal(5,4)");
        });

        // ----- AbandonmentRule -----
        b.Entity<AbandonmentRule>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.Category);
            e.Property(x => x.Name).IsRequired().HasMaxLength(128);
            e.Property(x => x.Category).HasConversion<int>();
            e.Property(x => x.CartValueThreshold).HasColumnType("decimal(18,2)");
            e.Property(x => x.PageScope).HasMaxLength(256);
            e.Property(x => x.Operator).HasMaxLength(8);
        });

        // ----- Intervention -----
        b.Entity<Intervention>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Name).IsRequired().HasMaxLength(128);
            e.Property(x => x.Type).HasConversion<int>();
            e.Property(x => x.DiscountPercent).HasColumnType("decimal(5,2)");
            e.Property(x => x.FreeShippingThresholdUsd).HasColumnType("decimal(18,2)");
            e.Property(x => x.MessageTemplate).HasMaxLength(2048);
            e.ToTable(t =>
            {
                t.HasCheckConstraint("CK_Intervention_Priority", "[Priority] BETWEEN 1 AND 10");
                t.HasCheckConstraint("CK_Intervention_Cooldown", "[CooldownHours] BETWEEN 1 AND 24");
                t.HasCheckConstraint(
                    "CK_Intervention_DiscountRange",
                    "[DiscountPercent] IS NULL OR ([DiscountPercent] >= 5 AND [DiscountPercent] <= 25)");
            });
        });

        // ----- InterventionVariant -----
        b.Entity<InterventionVariant>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.InterventionId, x.VariantTag }).IsUnique();
            e.Property(x => x.VariantTag).IsRequired().HasMaxLength(8);
            e.Property(x => x.Payload).HasMaxLength(2048);
            e.HasOne(x => x.Intervention)
             .WithMany(i => i.Variants)
             .HasForeignKey(x => x.InterventionId)
             .OnDelete(DeleteBehavior.Cascade);
            e.ToTable(t =>
            {
                t.HasCheckConstraint("CK_InterventionVariant_Weight",
                    "[WeightPercent] BETWEEN 0 AND 100");
            });
        });

        // ----- InterventionTrigger -----
        b.Entity<InterventionTrigger>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.InterventionId);
            e.HasIndex(x => x.TriggeredAtUtc);
            e.HasIndex(x => x.VisitorId);
            e.Property(x => x.VisitorId).IsRequired().HasMaxLength(128);
            e.HasOne(x => x.Intervention)
             .WithMany(i => i.Triggers)
             .HasForeignKey(x => x.InterventionId)
             .OnDelete(DeleteBehavior.Cascade);
        });

        // ----- Coupon -----
        b.Entity<Coupon>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.Code).IsUnique();
            e.Property(x => x.Code).IsRequired().HasMaxLength(64);
            e.Property(x => x.Type).HasConversion<int>();
            e.Property(x => x.Amount).HasColumnType("decimal(18,2)");
            // No explicit column type — EF picks nvarchar(max) on SQL Server / TEXT on SQLite.
            e.HasOne(x => x.Campaign)
             .WithMany(c => c.Coupons)
             .HasForeignKey(x => x.CampaignId)
             .OnDelete(DeleteBehavior.Restrict);
            e.ToTable(t =>
            {
                t.HasCheckConstraint("CK_Coupon_PurchaseLimit",
                    "[PerVisitorPurchaseLimit] >= 0");
            });
        });

        // ----- CouponRedemption -----
        b.Entity<CouponRedemption>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.CouponId, x.VisitorId });
            e.HasIndex(x => new { x.CampaignId, x.VisitorId });
            e.Property(x => x.VisitorId).IsRequired().HasMaxLength(128);
            e.Property(x => x.AmountAppliedUsd).HasColumnType("decimal(18,2)");
            e.HasOne(x => x.Coupon)
             .WithMany(c => c.Redemptions)
             .HasForeignKey(x => x.CouponId)
             .OnDelete(DeleteBehavior.Cascade);
        });

        // ----- Campaign -----
        b.Entity<Campaign>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.Name).IsUnique();
            e.Property(x => x.Name).IsRequired().HasMaxLength(128);
            e.Property(x => x.Description).HasMaxLength(1024);
        });

        // ----- MerchandisingSlot -----
        b.Entity<MerchandisingSlot>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.CampaignId, x.Channel, x.SlotKey }).IsUnique();
            e.Property(x => x.Channel).IsRequired().HasMaxLength(64);
            e.Property(x => x.SlotKey).IsRequired().HasMaxLength(64);
            e.HasOne(x => x.Campaign)
             .WithMany(c => c.Slots)
             .HasForeignKey(x => x.CampaignId)
             .OnDelete(DeleteBehavior.Cascade);
        });

        // ----- AdPlacement -----
        b.Entity<AdPlacement>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.CampaignId, x.Channel, x.PlacementKey }).IsUnique();
            e.Property(x => x.Channel).IsRequired().HasMaxLength(64);
            e.Property(x => x.PlacementKey).IsRequired().HasMaxLength(64);
            e.Property(x => x.Creative).HasMaxLength(2048);
            e.Property(x => x.TargetUrl).HasMaxLength(512);
            e.HasOne(x => x.Campaign)
             .WithMany(c => c.AdPlacements)
             .HasForeignKey(x => x.CampaignId)
             .OnDelete(DeleteBehavior.Cascade);
        });

        // ----- FlashSale -----
        b.Entity<FlashSale>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.CampaignId, x.ProductId }).IsUnique();
            e.Property(x => x.SalePriceUsd).HasColumnType("decimal(18,2)");
            e.HasOne(x => x.Campaign)
             .WithMany(c => c.FlashSales)
             .HasForeignKey(x => x.CampaignId)
             .OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Product)
             .WithMany()
             .HasForeignKey(x => x.ProductId)
             .OnDelete(DeleteBehavior.Restrict);
            e.ToTable(t =>
            {
                t.HasCheckConstraint("CK_FlashSale_ReservedStock",
                    "[ReservedStockQuantity] >= 0");
            });
        });

        // ----- ProductTagSortRule -----
        b.Entity<ProductTagSortRule>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.Channel, x.Tag }).IsUnique();
            e.Property(x => x.Channel).IsRequired().HasMaxLength(64);
            e.Property(x => x.Tag).IsRequired().HasMaxLength(64);
            e.Property(x => x.SortDirection).IsRequired().HasMaxLength(8);
        });

        // ----- ConfigVersion -----
        b.Entity<ConfigVersion>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.EntityType, x.EntityId, x.ChangedAtUtc });
            e.Property(x => x.EntityType).IsRequired().HasMaxLength(64);
            e.Property(x => x.EntityId).IsRequired().HasMaxLength(64);
            e.Property(x => x.PayloadJson).IsRequired();
            e.Property(x => x.Note).HasMaxLength(512);
        });

        // ----- AuditLog -----
        b.Entity<AuditLog>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.AtUtc);
            e.HasIndex(x => x.ActorUserId);
            e.HasIndex(x => x.ResourceType);
            e.Property(x => x.ActorUsername).HasMaxLength(64);
            e.Property(x => x.Action).IsRequired().HasMaxLength(128);
            e.Property(x => x.ResourceType).IsRequired().HasMaxLength(64);
            e.Property(x => x.ResourceId).HasMaxLength(64);
            e.Property(x => x.Outcome).HasConversion<int>();
            // Details has no length cap; EF picks nvarchar(max) on SQL Server / TEXT on SQLite.
        });

        // ----- Notification -----
        b.Entity<Notification>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.CreatedAtUtc);
            e.HasIndex(x => x.Read);
            e.HasIndex(x => x.TargetUserId);
            e.Property(x => x.Title).IsRequired().HasMaxLength(256);
            e.Property(x => x.Body).IsRequired().HasMaxLength(2048);
            e.Property(x => x.Severity).HasConversion<int>();
            e.Property(x => x.Category).HasMaxLength(64);
        });

        // ----- NotificationRead (per-user read receipts for broadcasts) -----
        b.Entity<NotificationRead>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.NotificationId, x.UserId }).IsUnique();
            e.HasIndex(x => x.UserId);
            e.HasOne(x => x.Notification)
             .WithMany()
             .HasForeignKey(x => x.NotificationId)
             .OnDelete(DeleteBehavior.Cascade);
        });

        // ----- ReportExport (ownership metadata for object-level authorization) -----
        b.Entity<ReportExport>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.OwnerUserId);
            e.HasIndex(x => x.GeneratedAtUtc);
            e.Property(x => x.OwnerUsername).HasMaxLength(64).IsRequired();
            e.Property(x => x.FileName).HasMaxLength(256).IsRequired();
            e.Property(x => x.FilePath).HasMaxLength(1024).IsRequired();
        });

        // ----- CanaryConfig -----
        b.Entity<CanaryConfig>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.EntityType, x.EntityId }).IsUnique();
            e.Property(x => x.EntityType).IsRequired().HasMaxLength(64);
            e.Property(x => x.EntityId).IsRequired().HasMaxLength(64);
            e.Property(x => x.SuccessThreshold).HasColumnType("decimal(5,4)");
            e.ToTable(t =>
            {
                t.HasCheckConstraint("CK_CanaryConfig_Percentage",
                    "[Percentage] BETWEEN 0 AND 100");
            });
        });

        // ----- CanaryAssignment -----
        b.Entity<CanaryAssignment>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.CanaryConfigId, x.VisitorId }).IsUnique();
            e.Property(x => x.VisitorId).IsRequired().HasMaxLength(128);
            e.Property(x => x.VariantTag).HasMaxLength(8);
            e.HasOne(x => x.CanaryConfig)
             .WithMany(c => c.Assignments)
             .HasForeignKey(x => x.CanaryConfigId)
             .OnDelete(DeleteBehavior.Cascade);
        });

        // ----- RateLimitCounter -----
        b.Entity<RateLimitCounter>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.SessionKey, x.WindowStartUtc }).IsUnique();
            e.Property(x => x.SessionKey).IsRequired().HasMaxLength(128);
        });

        // ----- SessionAbandonmentTag -----
        b.Entity<SessionAbandonmentTag>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.SessionId, x.RuleId }).IsUnique();
            e.HasIndex(x => x.RuleId);
            e.HasIndex(x => x.Category);
            e.Property(x => x.Category).HasConversion<int>();
            e.HasOne(x => x.Session)
             .WithMany()
             .HasForeignKey(x => x.SessionId)
             .OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Rule)
             .WithMany()
             .HasForeignKey(x => x.RuleId)
             .OnDelete(DeleteBehavior.Cascade);
        });
    }
}
