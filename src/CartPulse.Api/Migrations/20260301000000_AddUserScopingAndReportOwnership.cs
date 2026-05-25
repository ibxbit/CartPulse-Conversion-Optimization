using System;
using CartPulse.Api.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CartPulse.Api.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20260301000000_AddUserScopingAndReportOwnership")]
public partial class AddUserScopingAndReportOwnership : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // ----- NotificationReads (per-user read receipts for broadcast notifications) -----
        migrationBuilder.CreateTable(
            name: "NotificationReads",
            columns: table => new
            {
                Id = table.Column<Guid>(nullable: false),
                NotificationId = table.Column<Guid>(nullable: false),
                UserId = table.Column<Guid>(nullable: false),
                ReadAtUtc = table.Column<DateTime>(nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_NotificationReads", x => x.Id);
                table.ForeignKey(
                    "FK_NotificationReads_Notifications_NotificationId",
                    x => x.NotificationId, "Notifications", "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            "IX_NotificationReads_NotificationId_UserId",
            "NotificationReads",
            new[] { "NotificationId", "UserId" },
            unique: true);

        migrationBuilder.CreateIndex(
            "IX_NotificationReads_UserId",
            "NotificationReads",
            "UserId");

        migrationBuilder.CreateIndex(
            "IX_Notifications_TargetUserId",
            "Notifications",
            "TargetUserId");

        // ----- ReportExports (object-level authorization metadata) -----
        migrationBuilder.CreateTable(
            name: "ReportExports",
            columns: table => new
            {
                Id = table.Column<Guid>(nullable: false),
                OwnerUserId = table.Column<Guid>(nullable: false),
                OwnerUsername = table.Column<string>(maxLength: 64, nullable: false),
                FileName = table.Column<string>(maxLength: 256, nullable: false),
                FilePath = table.Column<string>(maxLength: 1024, nullable: false),
                FileSizeBytes = table.Column<long>(nullable: false),
                GeneratedAtUtc = table.Column<DateTime>(nullable: false),
                FromUtc = table.Column<DateTime>(nullable: false),
                ToUtc = table.Column<DateTime>(nullable: false),
                ChartCount = table.Column<int>(nullable: false),
                ChartsAvailable = table.Column<int>(nullable: false),
                ChartCap = table.Column<int>(nullable: false),
                ChartsTruncated = table.Column<bool>(nullable: false)
            },
            constraints: table => table.PrimaryKey("PK_ReportExports", x => x.Id));

        migrationBuilder.CreateIndex(
            "IX_ReportExports_OwnerUserId",
            "ReportExports",
            "OwnerUserId");

        migrationBuilder.CreateIndex(
            "IX_ReportExports_GeneratedAtUtc",
            "ReportExports",
            "GeneratedAtUtc");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable("ReportExports");
        migrationBuilder.DropIndex("IX_Notifications_TargetUserId", "Notifications");
        migrationBuilder.DropTable("NotificationReads");
    }
}
