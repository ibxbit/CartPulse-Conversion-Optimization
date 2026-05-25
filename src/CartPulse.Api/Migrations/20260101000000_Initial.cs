using System;
using CartPulse.Api.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CartPulse.Api.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20260101000000_Initial")]
public partial class Initial : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // ----- Roles -----
        migrationBuilder.CreateTable(
            name: "Roles",
            columns: table => new
            {
                Id = table.Column<int>(nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                Code = table.Column<int>(nullable: false),
                Name = table.Column<string>(maxLength: 64, nullable: false),
                Description = table.Column<string>(maxLength: 256, nullable: false)
            },
            constraints: table => table.PrimaryKey("PK_Roles", x => x.Id));
        migrationBuilder.CreateIndex("IX_Roles_Code", "Roles", "Code", unique: true);

        // ----- Users -----
        migrationBuilder.CreateTable(
            name: "Users",
            columns: table => new
            {
                Id = table.Column<Guid>(nullable: false),
                Username = table.Column<string>(maxLength: 64, nullable: false),
                PasswordHash = table.Column<string>(maxLength: 512, nullable: false),
                Role = table.Column<int>(nullable: false),
                IsActive = table.Column<bool>(nullable: false),
                FailedLoginCount = table.Column<int>(nullable: false),
                LockedUntilUtc = table.Column<DateTime>(nullable: true),
                LastLoginUtc = table.Column<DateTime>(nullable: true),
                CreatedAtUtc = table.Column<DateTime>(nullable: false),
                UpdatedAtUtc = table.Column<DateTime>(nullable: false)
            },
            constraints: table => table.PrimaryKey("PK_Users", x => x.Id));
        migrationBuilder.CreateIndex("IX_Users_Username", "Users", "Username", unique: true);

        // ----- LoginAttempts -----
        migrationBuilder.CreateTable(
            name: "LoginAttempts",
            columns: table => new
            {
                Id = table.Column<Guid>(nullable: false),
                UserId = table.Column<Guid>(nullable: true),
                AttemptedUsername = table.Column<string>(maxLength: 64, nullable: false),
                Success = table.Column<bool>(nullable: false),
                AttemptedAtUtc = table.Column<DateTime>(nullable: false),
                IpAddress = table.Column<string>(maxLength: 64, nullable: true),
                FailureReason = table.Column<string>(maxLength: 256, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_LoginAttempts", x => x.Id);
                table.ForeignKey("FK_LoginAttempts_Users_UserId",
                    x => x.UserId, "Users", "Id", onDelete: ReferentialAction.SetNull);
            });
        migrationBuilder.CreateIndex("IX_LoginAttempts_AttemptedAtUtc", "LoginAttempts", "AttemptedAtUtc");
        migrationBuilder.CreateIndex("IX_LoginAttempts_AttemptedUsername", "LoginAttempts", "AttemptedUsername");
        migrationBuilder.CreateIndex("IX_LoginAttempts_UserId", "LoginAttempts", "UserId");

        // ----- Sessions -----
        migrationBuilder.CreateTable(
            name: "Sessions",
            columns: table => new
            {
                Id = table.Column<Guid>(nullable: false),
                VisitorId = table.Column<string>(maxLength: 128, nullable: false),
                TimestampUtc = table.Column<DateTime>(nullable: false),
                CartAdditions = table.Column<int>(nullable: false),
                CartRemovals = table.Column<int>(nullable: false),
                CartValueUsd = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                TotalDwellSeconds = table.Column<int>(nullable: false),
                ExitPage = table.Column<string>(maxLength: 512, nullable: false),
                DeepestStageReached = table.Column<int>(nullable: false),
                BehavioralFingerprint = table.Column<string>(maxLength: 2048, nullable: true),
                CreatedAtUtc = table.Column<DateTime>(nullable: false)
            },
            constraints: table => table.PrimaryKey("PK_Sessions", x => x.Id));
        migrationBuilder.CreateIndex("IX_Sessions_VisitorId_TimestampUtc",
            "Sessions", new[] { "VisitorId", "TimestampUtc" }, unique: true);
        migrationBuilder.CreateIndex("IX_Sessions_TimestampUtc", "Sessions", "TimestampUtc");

        // ----- SessionPageViews -----
        migrationBuilder.CreateTable(
            name: "SessionPageViews",
            columns: table => new
            {
                Id = table.Column<Guid>(nullable: false),
                SessionId = table.Column<Guid>(nullable: false),
                PageUrl = table.Column<string>(maxLength: 512, nullable: false),
                SequenceNumber = table.Column<int>(nullable: false),
                DwellSeconds = table.Column<int>(nullable: false),
                EnteredAtUtc = table.Column<DateTime>(nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_SessionPageViews", x => x.Id);
                table.ForeignKey("FK_SessionPageViews_Sessions_SessionId",
                    x => x.SessionId, "Sessions", "Id", onDelete: ReferentialAction.Cascade);
            });
        migrationBuilder.CreateIndex("IX_SessionPageViews_SessionId", "SessionPageViews", "SessionId");

        // ----- Products -----
        migrationBuilder.CreateTable(
            name: "Products",
            columns: table => new
            {
                Id = table.Column<Guid>(nullable: false),
                Sku = table.Column<string>(maxLength: 64, nullable: false),
                Name = table.Column<string>(maxLength: 256, nullable: false),
                Category = table.Column<string>(maxLength: 128, nullable: false),
                PriceUsd = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                StockQuantity = table.Column<int>(nullable: false),
                MarginPercent = table.Column<decimal>(type: "decimal(5,2)", nullable: false),
                AbandonmentRate = table.Column<decimal>(type: "decimal(5,4)", nullable: false),
                CreatedAtUtc = table.Column<DateTime>(nullable: false),
                UpdatedAtUtc = table.Column<DateTime>(nullable: false)
            },
            constraints: table => table.PrimaryKey("PK_Products", x => x.Id));
        migrationBuilder.CreateIndex("IX_Products_Sku", "Products", "Sku", unique: true);
        migrationBuilder.CreateIndex("IX_Products_Category", "Products", "Category");

        // ----- AbandonmentRules -----
        migrationBuilder.CreateTable(
            name: "AbandonmentRules",
            columns: table => new
            {
                Id = table.Column<Guid>(nullable: false),
                Name = table.Column<string>(maxLength: 128, nullable: false),
                Category = table.Column<int>(nullable: false),
                CartValueThreshold = table.Column<decimal>(type: "decimal(18,2)", nullable: true),
                IdleSecondsThreshold = table.Column<int>(nullable: true),
                PageScope = table.Column<string>(maxLength: 256, nullable: true),
                Operator = table.Column<string>(maxLength: 8, nullable: false),
                Active = table.Column<bool>(nullable: false),
                CreatedAtUtc = table.Column<DateTime>(nullable: false),
                UpdatedAtUtc = table.Column<DateTime>(nullable: false)
            },
            constraints: table => table.PrimaryKey("PK_AbandonmentRules", x => x.Id));
        migrationBuilder.CreateIndex("IX_AbandonmentRules_Category", "AbandonmentRules", "Category");

        // ----- Interventions -----
        migrationBuilder.CreateTable(
            name: "Interventions",
            columns: table => new
            {
                Id = table.Column<Guid>(nullable: false),
                Name = table.Column<string>(maxLength: 128, nullable: false),
                Type = table.Column<int>(nullable: false),
                Priority = table.Column<int>(nullable: false),
                CooldownHours = table.Column<int>(nullable: false),
                DiscountPercent = table.Column<decimal>(type: "decimal(5,2)", nullable: true),
                FreeShippingThresholdUsd = table.Column<decimal>(type: "decimal(18,2)", nullable: true),
                CountdownMinutes = table.Column<int>(nullable: true),
                MessageTemplate = table.Column<string>(maxLength: 2048, nullable: true),
                Active = table.Column<bool>(nullable: false),
                CreatedAtUtc = table.Column<DateTime>(nullable: false),
                UpdatedAtUtc = table.Column<DateTime>(nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Interventions", x => x.Id);
                table.CheckConstraint("CK_Intervention_Priority", "[Priority] BETWEEN 1 AND 10");
                table.CheckConstraint("CK_Intervention_Cooldown", "[CooldownHours] BETWEEN 1 AND 24");
                table.CheckConstraint("CK_Intervention_DiscountRange",
                    "[DiscountPercent] IS NULL OR ([DiscountPercent] >= 5 AND [DiscountPercent] <= 25)");
            });

        // ----- InterventionVariants -----
        migrationBuilder.CreateTable(
            name: "InterventionVariants",
            columns: table => new
            {
                Id = table.Column<Guid>(nullable: false),
                InterventionId = table.Column<Guid>(nullable: false),
                VariantTag = table.Column<string>(maxLength: 8, nullable: false),
                WeightPercent = table.Column<int>(nullable: false),
                Payload = table.Column<string>(maxLength: 2048, nullable: true),
                CreatedAtUtc = table.Column<DateTime>(nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_InterventionVariants", x => x.Id);
                table.ForeignKey("FK_InterventionVariants_Interventions_InterventionId",
                    x => x.InterventionId, "Interventions", "Id", onDelete: ReferentialAction.Cascade);
                table.CheckConstraint("CK_InterventionVariant_Weight",
                    "[WeightPercent] BETWEEN 0 AND 100");
            });
        migrationBuilder.CreateIndex("IX_InterventionVariants_InterventionId_VariantTag",
            "InterventionVariants", new[] { "InterventionId", "VariantTag" }, unique: true);

        // ----- InterventionTriggers -----
        migrationBuilder.CreateTable(
            name: "InterventionTriggers",
            columns: table => new
            {
                Id = table.Column<Guid>(nullable: false),
                InterventionId = table.Column<Guid>(nullable: false),
                VariantId = table.Column<Guid>(nullable: true),
                VisitorId = table.Column<string>(maxLength: 128, nullable: false),
                TriggeredAtUtc = table.Column<DateTime>(nullable: false),
                ConvertedToSuccess = table.Column<bool>(nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_InterventionTriggers", x => x.Id);
                table.ForeignKey("FK_InterventionTriggers_Interventions_InterventionId",
                    x => x.InterventionId, "Interventions", "Id", onDelete: ReferentialAction.Cascade);
            });
        migrationBuilder.CreateIndex("IX_InterventionTriggers_InterventionId", "InterventionTriggers", "InterventionId");
        migrationBuilder.CreateIndex("IX_InterventionTriggers_TriggeredAtUtc", "InterventionTriggers", "TriggeredAtUtc");
        migrationBuilder.CreateIndex("IX_InterventionTriggers_VisitorId", "InterventionTriggers", "VisitorId");

        // ----- Campaigns -----
        migrationBuilder.CreateTable(
            name: "Campaigns",
            columns: table => new
            {
                Id = table.Column<Guid>(nullable: false),
                Name = table.Column<string>(maxLength: 128, nullable: false),
                Description = table.Column<string>(maxLength: 1024, nullable: true),
                StartUtc = table.Column<DateTime>(nullable: false),
                EndUtc = table.Column<DateTime>(nullable: false),
                Active = table.Column<bool>(nullable: false),
                CreatedAtUtc = table.Column<DateTime>(nullable: false),
                UpdatedAtUtc = table.Column<DateTime>(nullable: false)
            },
            constraints: table => table.PrimaryKey("PK_Campaigns", x => x.Id));
        migrationBuilder.CreateIndex("IX_Campaigns_Name", "Campaigns", "Name", unique: true);

        // ----- Coupons -----
        migrationBuilder.CreateTable(
            name: "Coupons",
            columns: table => new
            {
                Id = table.Column<Guid>(nullable: false),
                Code = table.Column<string>(maxLength: 64, nullable: false),
                Type = table.Column<int>(nullable: false),
                Amount = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                CampaignId = table.Column<Guid>(nullable: false),
                PerVisitorPurchaseLimit = table.Column<int>(nullable: false),
                VisitorWhitelistJson = table.Column<string>(type: "nvarchar(max)", nullable: true),
                VisitorBlacklistJson = table.Column<string>(type: "nvarchar(max)", nullable: true),
                ValidFromUtc = table.Column<DateTime>(nullable: false),
                ValidToUtc = table.Column<DateTime>(nullable: false),
                Active = table.Column<bool>(nullable: false),
                CreatedAtUtc = table.Column<DateTime>(nullable: false),
                UpdatedAtUtc = table.Column<DateTime>(nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Coupons", x => x.Id);
                table.ForeignKey("FK_Coupons_Campaigns_CampaignId",
                    x => x.CampaignId, "Campaigns", "Id", onDelete: ReferentialAction.Restrict);
                table.CheckConstraint("CK_Coupon_PurchaseLimit", "[PerVisitorPurchaseLimit] >= 0");
            });
        migrationBuilder.CreateIndex("IX_Coupons_Code", "Coupons", "Code", unique: true);
        migrationBuilder.CreateIndex("IX_Coupons_CampaignId", "Coupons", "CampaignId");

        // ----- CouponRedemptions -----
        migrationBuilder.CreateTable(
            name: "CouponRedemptions",
            columns: table => new
            {
                Id = table.Column<Guid>(nullable: false),
                CouponId = table.Column<Guid>(nullable: false),
                CampaignId = table.Column<Guid>(nullable: false),
                VisitorId = table.Column<string>(maxLength: 128, nullable: false),
                RedeemedAtUtc = table.Column<DateTime>(nullable: false),
                AmountAppliedUsd = table.Column<decimal>(type: "decimal(18,2)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CouponRedemptions", x => x.Id);
                table.ForeignKey("FK_CouponRedemptions_Coupons_CouponId",
                    x => x.CouponId, "Coupons", "Id", onDelete: ReferentialAction.Cascade);
            });
        migrationBuilder.CreateIndex("IX_CouponRedemptions_CouponId_VisitorId",
            "CouponRedemptions", new[] { "CouponId", "VisitorId" });
        migrationBuilder.CreateIndex("IX_CouponRedemptions_CampaignId_VisitorId",
            "CouponRedemptions", new[] { "CampaignId", "VisitorId" });

        // ----- MerchandisingSlots -----
        migrationBuilder.CreateTable(
            name: "MerchandisingSlots",
            columns: table => new
            {
                Id = table.Column<Guid>(nullable: false),
                CampaignId = table.Column<Guid>(nullable: false),
                Channel = table.Column<string>(maxLength: 64, nullable: false),
                SlotKey = table.Column<string>(maxLength: 64, nullable: false),
                ProductId = table.Column<Guid>(nullable: true),
                Position = table.Column<int>(nullable: false),
                UpdatedAtUtc = table.Column<DateTime>(nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_MerchandisingSlots", x => x.Id);
                table.ForeignKey("FK_MerchandisingSlots_Campaigns_CampaignId",
                    x => x.CampaignId, "Campaigns", "Id", onDelete: ReferentialAction.Cascade);
            });
        migrationBuilder.CreateIndex("IX_MerchandisingSlots_CampaignId_Channel_SlotKey",
            "MerchandisingSlots", new[] { "CampaignId", "Channel", "SlotKey" }, unique: true);

        // ----- AdPlacements -----
        migrationBuilder.CreateTable(
            name: "AdPlacements",
            columns: table => new
            {
                Id = table.Column<Guid>(nullable: false),
                CampaignId = table.Column<Guid>(nullable: false),
                Channel = table.Column<string>(maxLength: 64, nullable: false),
                PlacementKey = table.Column<string>(maxLength: 64, nullable: false),
                Creative = table.Column<string>(maxLength: 2048, nullable: true),
                TargetUrl = table.Column<string>(maxLength: 512, nullable: true),
                Active = table.Column<bool>(nullable: false),
                UpdatedAtUtc = table.Column<DateTime>(nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AdPlacements", x => x.Id);
                table.ForeignKey("FK_AdPlacements_Campaigns_CampaignId",
                    x => x.CampaignId, "Campaigns", "Id", onDelete: ReferentialAction.Cascade);
            });
        migrationBuilder.CreateIndex("IX_AdPlacements_CampaignId_Channel_PlacementKey",
            "AdPlacements", new[] { "CampaignId", "Channel", "PlacementKey" }, unique: true);

        // ----- FlashSales -----
        migrationBuilder.CreateTable(
            name: "FlashSales",
            columns: table => new
            {
                Id = table.Column<Guid>(nullable: false),
                CampaignId = table.Column<Guid>(nullable: false),
                ProductId = table.Column<Guid>(nullable: false),
                ReservedStockQuantity = table.Column<int>(nullable: false),
                SalePriceUsd = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                StartUtc = table.Column<DateTime>(nullable: false),
                EndUtc = table.Column<DateTime>(nullable: false),
                CreatedAtUtc = table.Column<DateTime>(nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_FlashSales", x => x.Id);
                table.ForeignKey("FK_FlashSales_Campaigns_CampaignId",
                    x => x.CampaignId, "Campaigns", "Id", onDelete: ReferentialAction.Cascade);
                table.ForeignKey("FK_FlashSales_Products_ProductId",
                    x => x.ProductId, "Products", "Id", onDelete: ReferentialAction.Restrict);
                table.CheckConstraint("CK_FlashSale_ReservedStock", "[ReservedStockQuantity] >= 0");
            });
        migrationBuilder.CreateIndex("IX_FlashSales_CampaignId_ProductId",
            "FlashSales", new[] { "CampaignId", "ProductId" }, unique: true);
        migrationBuilder.CreateIndex("IX_FlashSales_ProductId", "FlashSales", "ProductId");

        // ----- ProductTagSortRules -----
        migrationBuilder.CreateTable(
            name: "ProductTagSortRules",
            columns: table => new
            {
                Id = table.Column<Guid>(nullable: false),
                Channel = table.Column<string>(maxLength: 64, nullable: false),
                Tag = table.Column<string>(maxLength: 64, nullable: false),
                SortPriority = table.Column<int>(nullable: false),
                SortDirection = table.Column<string>(maxLength: 8, nullable: false),
                Active = table.Column<bool>(nullable: false),
                UpdatedAtUtc = table.Column<DateTime>(nullable: false)
            },
            constraints: table => table.PrimaryKey("PK_ProductTagSortRules", x => x.Id));
        migrationBuilder.CreateIndex("IX_ProductTagSortRules_Channel_Tag",
            "ProductTagSortRules", new[] { "Channel", "Tag" }, unique: true);

        // ----- ConfigVersions -----
        migrationBuilder.CreateTable(
            name: "ConfigVersions",
            columns: table => new
            {
                Id = table.Column<Guid>(nullable: false),
                EntityType = table.Column<string>(maxLength: 64, nullable: false),
                EntityId = table.Column<string>(maxLength: 64, nullable: false),
                PayloadJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                ChangedByUserId = table.Column<Guid>(nullable: true),
                ChangedAtUtc = table.Column<DateTime>(nullable: false),
                Note = table.Column<string>(maxLength: 512, nullable: true)
            },
            constraints: table => table.PrimaryKey("PK_ConfigVersions", x => x.Id));
        migrationBuilder.CreateIndex("IX_ConfigVersions_EntityType_EntityId_ChangedAtUtc",
            "ConfigVersions", new[] { "EntityType", "EntityId", "ChangedAtUtc" });

        // ----- AuditLogs -----
        migrationBuilder.CreateTable(
            name: "AuditLogs",
            columns: table => new
            {
                Id = table.Column<Guid>(nullable: false),
                ActorUserId = table.Column<Guid>(nullable: true),
                ActorUsername = table.Column<string>(maxLength: 64, nullable: false),
                Action = table.Column<string>(maxLength: 128, nullable: false),
                ResourceType = table.Column<string>(maxLength: 64, nullable: false),
                ResourceId = table.Column<string>(maxLength: 64, nullable: true),
                Outcome = table.Column<int>(nullable: false),
                AtUtc = table.Column<DateTime>(nullable: false),
                Details = table.Column<string>(type: "nvarchar(max)", nullable: true)
            },
            constraints: table => table.PrimaryKey("PK_AuditLogs", x => x.Id));
        migrationBuilder.CreateIndex("IX_AuditLogs_AtUtc", "AuditLogs", "AtUtc");
        migrationBuilder.CreateIndex("IX_AuditLogs_ActorUserId", "AuditLogs", "ActorUserId");
        migrationBuilder.CreateIndex("IX_AuditLogs_ResourceType", "AuditLogs", "ResourceType");

        // ----- Notifications -----
        migrationBuilder.CreateTable(
            name: "Notifications",
            columns: table => new
            {
                Id = table.Column<Guid>(nullable: false),
                Title = table.Column<string>(maxLength: 256, nullable: false),
                Body = table.Column<string>(maxLength: 2048, nullable: false),
                Severity = table.Column<int>(nullable: false),
                Read = table.Column<bool>(nullable: false),
                CreatedAtUtc = table.Column<DateTime>(nullable: false),
                ReadAtUtc = table.Column<DateTime>(nullable: true),
                TargetUserId = table.Column<Guid>(nullable: true),
                Category = table.Column<string>(maxLength: 64, nullable: true)
            },
            constraints: table => table.PrimaryKey("PK_Notifications", x => x.Id));
        migrationBuilder.CreateIndex("IX_Notifications_CreatedAtUtc", "Notifications", "CreatedAtUtc");
        migrationBuilder.CreateIndex("IX_Notifications_Read", "Notifications", "Read");

        // ----- CanaryConfigs -----
        migrationBuilder.CreateTable(
            name: "CanaryConfigs",
            columns: table => new
            {
                Id = table.Column<Guid>(nullable: false),
                EntityType = table.Column<string>(maxLength: 64, nullable: false),
                EntityId = table.Column<string>(maxLength: 64, nullable: false),
                Percentage = table.Column<int>(nullable: false),
                SuccessThreshold = table.Column<decimal>(type: "decimal(5,4)", nullable: false),
                IsActive = table.Column<bool>(nullable: false),
                CreatedAtUtc = table.Column<DateTime>(nullable: false),
                UpdatedAtUtc = table.Column<DateTime>(nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CanaryConfigs", x => x.Id);
                table.CheckConstraint("CK_CanaryConfig_Percentage", "[Percentage] BETWEEN 0 AND 100");
            });
        migrationBuilder.CreateIndex("IX_CanaryConfigs_EntityType_EntityId",
            "CanaryConfigs", new[] { "EntityType", "EntityId" }, unique: true);

        // ----- CanaryAssignments -----
        migrationBuilder.CreateTable(
            name: "CanaryAssignments",
            columns: table => new
            {
                Id = table.Column<Guid>(nullable: false),
                VisitorId = table.Column<string>(maxLength: 128, nullable: false),
                CanaryConfigId = table.Column<Guid>(nullable: false),
                InCanary = table.Column<bool>(nullable: false),
                VariantTag = table.Column<string>(maxLength: 8, nullable: true),
                AssignedAtUtc = table.Column<DateTime>(nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CanaryAssignments", x => x.Id);
                table.ForeignKey("FK_CanaryAssignments_CanaryConfigs_CanaryConfigId",
                    x => x.CanaryConfigId, "CanaryConfigs", "Id", onDelete: ReferentialAction.Cascade);
            });
        migrationBuilder.CreateIndex("IX_CanaryAssignments_CanaryConfigId_VisitorId",
            "CanaryAssignments", new[] { "CanaryConfigId", "VisitorId" }, unique: true);

        // ----- RateLimitCounters -----
        migrationBuilder.CreateTable(
            name: "RateLimitCounters",
            columns: table => new
            {
                Id = table.Column<Guid>(nullable: false),
                SessionKey = table.Column<string>(maxLength: 128, nullable: false),
                WindowStartUtc = table.Column<DateTime>(nullable: false),
                RequestCount = table.Column<int>(nullable: false),
                UpdatedAtUtc = table.Column<DateTime>(nullable: false)
            },
            constraints: table => table.PrimaryKey("PK_RateLimitCounters", x => x.Id));
        migrationBuilder.CreateIndex("IX_RateLimitCounters_SessionKey_WindowStartUtc",
            "RateLimitCounters", new[] { "SessionKey", "WindowStartUtc" }, unique: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable("RateLimitCounters");
        migrationBuilder.DropTable("CanaryAssignments");
        migrationBuilder.DropTable("CanaryConfigs");
        migrationBuilder.DropTable("Notifications");
        migrationBuilder.DropTable("AuditLogs");
        migrationBuilder.DropTable("ConfigVersions");
        migrationBuilder.DropTable("ProductTagSortRules");
        migrationBuilder.DropTable("FlashSales");
        migrationBuilder.DropTable("AdPlacements");
        migrationBuilder.DropTable("MerchandisingSlots");
        migrationBuilder.DropTable("CouponRedemptions");
        migrationBuilder.DropTable("Coupons");
        migrationBuilder.DropTable("Campaigns");
        migrationBuilder.DropTable("InterventionTriggers");
        migrationBuilder.DropTable("InterventionVariants");
        migrationBuilder.DropTable("Interventions");
        migrationBuilder.DropTable("AbandonmentRules");
        migrationBuilder.DropTable("Products");
        migrationBuilder.DropTable("SessionPageViews");
        migrationBuilder.DropTable("Sessions");
        migrationBuilder.DropTable("LoginAttempts");
        migrationBuilder.DropTable("Users");
        migrationBuilder.DropTable("Roles");
    }
}
