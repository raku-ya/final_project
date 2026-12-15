using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FinalProject.Migrations;

/// <inheritdoc />
public partial class _20261202031810_AddFileMetadata : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "CoverImageUrl",
            table: "Stores");

        migrationBuilder.DropColumn(
            name: "ImageUrl",
            table: "Items");

        migrationBuilder.AddColumn<Guid>(
            name: "CoverImageFileId",
            table: "Stores",
            type: "uniqueidentifier",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "ImageFileId",
            table: "Items",
            type: "uniqueidentifier",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "FileMetadata",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                OwnerStoreAccountId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                BlobName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                ContentType = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                SizeBytes = table.Column<long>(type: "bigint", nullable: false),
                Status = table.Column<int>(type: "int", nullable: false),
                CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false, defaultValueSql: "SYSUTCDATETIME()")
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_FileMetadata", x => x.Id);
                table.CheckConstraint("CK_FileMetadata_ContentType_Webp", "[ContentType] = N'image/webp'");
                table.CheckConstraint("CK_FileMetadata_SizeBytes_Range", "[SizeBytes] > 0 AND [SizeBytes] <= 5242880");
                table.CheckConstraint("CK_FileMetadata_Status_Range", "[Status] >= 0 AND [Status] <= 2");
            });

        migrationBuilder.CreateIndex(
            name: "IX_Stores_CoverImageFileId",
            table: "Stores",
            column: "CoverImageFileId");

        migrationBuilder.CreateIndex(
            name: "IX_Items_ImageFileId",
            table: "Items",
            column: "ImageFileId");

        migrationBuilder.CreateIndex(
            name: "IX_FileMetadata_BlobName",
            table: "FileMetadata",
            column: "BlobName",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_FileMetadata_OwnerStoreAccountId",
            table: "FileMetadata",
            column: "OwnerStoreAccountId");

        migrationBuilder.CreateIndex(
            name: "IX_FileMetadata_Status_CreatedAtUtc",
            table: "FileMetadata",
            columns: new[] { "Status", "CreatedAtUtc" });

        migrationBuilder.AddForeignKey(
            name: "FK_Items_FileMetadata_ImageFileId",
            table: "Items",
            column: "ImageFileId",
            principalTable: "FileMetadata",
            principalColumn: "Id");

        migrationBuilder.AddForeignKey(
            name: "FK_Stores_FileMetadata_CoverImageFileId",
            table: "Stores",
            column: "CoverImageFileId",
            principalTable: "FileMetadata",
            principalColumn: "Id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_Items_FileMetadata_ImageFileId",
            table: "Items");

        migrationBuilder.DropForeignKey(
            name: "FK_Stores_FileMetadata_CoverImageFileId",
            table: "Stores");

        migrationBuilder.DropTable(
            name: "FileMetadata");

        migrationBuilder.DropIndex(
            name: "IX_Stores_CoverImageFileId",
            table: "Stores");

        migrationBuilder.DropIndex(
            name: "IX_Items_ImageFileId",
            table: "Items");

        migrationBuilder.DropColumn(
            name: "CoverImageFileId",
            table: "Stores");

        migrationBuilder.DropColumn(
            name: "ImageFileId",
            table: "Items");

        migrationBuilder.AddColumn<string>(
            name: "CoverImageUrl",
            table: "Stores",
            type: "nvarchar(500)",
            maxLength: 500,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "ImageUrl",
            table: "Items",
            type: "nvarchar(500)",
            maxLength: 500,
            nullable: true);
    }
}
