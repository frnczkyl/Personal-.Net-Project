using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace BidPit.Infrastructure.Data.Migrations;

/// <inheritdoc />
public partial class InitialSchema : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "Categories",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                Name = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                Slug = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Categories", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "Auctions",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                Title = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                Slug = table.Column<string>(type: "character varying(180)", maxLength: 180, nullable: false),
                Description = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                ImageUrl = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                SellerName = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                CategoryId = table.Column<int>(type: "integer", nullable: false),
                StartingPrice = table.Column<decimal>(type: "numeric", nullable: false),
                CurrentPrice = table.Column<decimal>(type: "numeric", nullable: false),
                ReservePrice = table.Column<decimal>(type: "numeric", nullable: true),
                BidCount = table.Column<int>(type: "integer", nullable: false),
                StartsAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                EndsAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                Status = table.Column<int>(type: "integer", nullable: false),
                WinningBidderId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                WinningBidderName = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                Version = table.Column<int>(type: "integer", nullable: false),
                IsDemoData = table.Column<bool>(type: "boolean", nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Auctions", x => x.Id);
                table.ForeignKey(
                    name: "FK_Auctions_Categories_CategoryId",
                    column: x => x.CategoryId,
                    principalTable: "Categories",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "Bids",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                AuctionId = table.Column<int>(type: "integer", nullable: false),
                BidderId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                BidderName = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                Amount = table.Column<decimal>(type: "numeric", nullable: false),
                MaxAmount = table.Column<decimal>(type: "numeric", nullable: false),
                IsProxyBid = table.Column<bool>(type: "boolean", nullable: false),
                IsBot = table.Column<bool>(type: "boolean", nullable: false),
                PlacedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Bids", x => x.Id);
                table.ForeignKey(
                    name: "FK_Bids_Auctions_AuctionId",
                    column: x => x.AuctionId,
                    principalTable: "Auctions",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_Auctions_CategoryId",
            table: "Auctions",
            column: "CategoryId");

        migrationBuilder.CreateIndex(
            name: "IX_Auctions_EndsAt",
            table: "Auctions",
            column: "EndsAt");

        migrationBuilder.CreateIndex(
            name: "IX_Auctions_Slug",
            table: "Auctions",
            column: "Slug",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_Auctions_Status_EndsAt",
            table: "Auctions",
            columns: new[] { "Status", "EndsAt" });

        migrationBuilder.CreateIndex(
            name: "IX_Bids_AuctionId_PlacedAt",
            table: "Bids",
            columns: new[] { "AuctionId", "PlacedAt" });

        migrationBuilder.CreateIndex(
            name: "IX_Categories_Slug",
            table: "Categories",
            column: "Slug",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "Bids");

        migrationBuilder.DropTable(
            name: "Auctions");

        migrationBuilder.DropTable(
            name: "Categories");
    }
}
