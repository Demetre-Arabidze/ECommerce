using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ECommerce.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddCheckoutIdempotency : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "CheckoutKey",
                table: "Orders",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CheckoutRequestFingerprint",
                table: "Orders",
                type: "char(64)",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Orders_UserId_CheckoutKey",
                table: "Orders",
                columns: new[] { "UserId", "CheckoutKey" },
                unique: true,
                filter: "[CheckoutKey] IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Orders_CheckoutIdentity",
                table: "Orders",
                sql: "([CheckoutKey] IS NULL AND [CheckoutRequestFingerprint] IS NULL) OR ([CheckoutKey] IS NOT NULL AND [CheckoutRequestFingerprint] IS NOT NULL AND [CheckoutKey] <> '00000000-0000-0000-0000-000000000000')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Orders_UserId_CheckoutKey",
                table: "Orders");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Orders_CheckoutIdentity",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "CheckoutKey",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "CheckoutRequestFingerprint",
                table: "Orders");
        }
    }
}
