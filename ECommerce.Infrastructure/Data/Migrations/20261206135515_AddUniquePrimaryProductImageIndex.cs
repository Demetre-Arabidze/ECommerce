using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ECommerce.Infrastructure.Data.Migrations
{
    public partial class AddUniquePrimaryProductImageIndex : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF EXISTS (
                    SELECT [ProductId]
                    FROM [ProductImages] WITH (TABLOCKX, HOLDLOCK)
                    WHERE [IsPrimary] = 1
                    GROUP BY [ProductId]
                    HAVING COUNT_BIG(*) > 1
                )
                BEGIN
                    THROW 51001, 'Products have multiple primary images. Choose one primary per affected product before applying this migration.', 1;
                END;
                """);

            migrationBuilder.CreateIndex(
                name: "UX_ProductImages_PrimaryPerProduct",
                table: "ProductImages",
                column: "ProductId",
                unique: true,
                filter: "[IsPrimary] = 1");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "UX_ProductImages_PrimaryPerProduct",
                table: "ProductImages");
        }
    }
}
