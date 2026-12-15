using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FinalProject.Migrations;

/// <inheritdoc />
public partial class _20261201020008_AddStoreReviewHistory : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "StoreReviews",
            columns: table => new
            {
                Id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                StoreId = table.Column<string>(type: "nvarchar(450)", nullable: false),
                AdminAccountId = table.Column<string>(type: "nvarchar(450)", nullable: false),
                Action = table.Column<int>(type: "int", nullable: false),
                Reason = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_StoreReviews", x => x.Id);
                table.ForeignKey(
                    name: "FK_StoreReviews_AspNetUsers_AdminAccountId",
                    column: x => x.AdminAccountId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id");
                table.ForeignKey(
                    name: "FK_StoreReviews_Stores_StoreId",
                    column: x => x.StoreId,
                    principalTable: "Stores",
                    principalColumn: "AccountId");
            });

        migrationBuilder.CreateIndex(
            name: "IX_StoreReviews_AdminAccountId",
            table: "StoreReviews",
            column: "AdminAccountId");

        migrationBuilder.CreateIndex(
            name: "IX_StoreReviews_StoreId_CreatedAt",
            table: "StoreReviews",
            columns: new[] { "StoreId", "CreatedAt" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "StoreReviews");
    }
}
