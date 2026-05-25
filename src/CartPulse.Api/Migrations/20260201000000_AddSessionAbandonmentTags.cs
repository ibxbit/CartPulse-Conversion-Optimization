using System;
using CartPulse.Api.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CartPulse.Api.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20260201000000_AddSessionAbandonmentTags")]
public partial class AddSessionAbandonmentTags : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "SessionAbandonmentTags",
            columns: table => new
            {
                Id = table.Column<Guid>(nullable: false),
                SessionId = table.Column<Guid>(nullable: false),
                RuleId = table.Column<Guid>(nullable: false),
                Category = table.Column<int>(nullable: false),
                CreatedAtUtc = table.Column<DateTime>(nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_SessionAbandonmentTags", x => x.Id);
                table.ForeignKey("FK_SessionAbandonmentTags_Sessions_SessionId",
                    x => x.SessionId, "Sessions", "Id", onDelete: ReferentialAction.Cascade);
                table.ForeignKey("FK_SessionAbandonmentTags_AbandonmentRules_RuleId",
                    x => x.RuleId, "AbandonmentRules", "Id", onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            "IX_SessionAbandonmentTags_SessionId_RuleId",
            "SessionAbandonmentTags",
            new[] { "SessionId", "RuleId" },
            unique: true);

        migrationBuilder.CreateIndex(
            "IX_SessionAbandonmentTags_RuleId",
            "SessionAbandonmentTags",
            "RuleId");

        migrationBuilder.CreateIndex(
            "IX_SessionAbandonmentTags_Category",
            "SessionAbandonmentTags",
            "Category");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable("SessionAbandonmentTags");
    }
}
