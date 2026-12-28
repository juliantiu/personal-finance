using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PersonalFinance.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddFirstBudgetPeriod : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "BudgetPeriods",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ProfileId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StartDate = table.Column<DateOnly>(type: "date", nullable: false),
                    EndDate = table.Column<DateOnly>(type: "date", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BudgetPeriods", x => x.Id);
                    table.CheckConstraint("CK_BudgetPeriods_DateRange", "[StartDate] <= [EndDate]");
                    table.ForeignKey(
                        name: "FK_BudgetPeriods_BudgetProfiles_ProfileId",
                        column: x => x.ProfileId,
                        principalTable: "BudgetProfiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "PeriodCategories",
                columns: table => new
                {
                    PeriodId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CategoryId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PeriodCategories", x => new { x.PeriodId, x.CategoryId });
                    table.ForeignKey(
                        name: "FK_PeriodCategories_BudgetPeriods_PeriodId",
                        column: x => x.PeriodId,
                        principalTable: "BudgetPeriods",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_PeriodCategories_Categories_CategoryId",
                        column: x => x.CategoryId,
                        principalTable: "Categories",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "PeriodSubcategories",
                columns: table => new
                {
                    PeriodId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SubcategoryId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AllocationAmount = table.Column<decimal>(type: "decimal(38,2)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PeriodSubcategories", x => new { x.PeriodId, x.SubcategoryId });
                    table.CheckConstraint("CK_PeriodSubcategories_AllocationAmount", "[AllocationAmount] >= 0");
                    table.ForeignKey(
                        name: "FK_PeriodSubcategories_BudgetPeriods_PeriodId",
                        column: x => x.PeriodId,
                        principalTable: "BudgetPeriods",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_PeriodSubcategories_Subcategories_SubcategoryId",
                        column: x => x.SubcategoryId,
                        principalTable: "Subcategories",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_BudgetPeriods_ProfileId",
                table: "BudgetPeriods",
                column: "ProfileId");

            migrationBuilder.CreateIndex(
                name: "IX_PeriodCategories_CategoryId",
                table: "PeriodCategories",
                column: "CategoryId");

            migrationBuilder.CreateIndex(
                name: "IX_PeriodSubcategories_SubcategoryId",
                table: "PeriodSubcategories",
                column: "SubcategoryId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PeriodCategories");

            migrationBuilder.DropTable(
                name: "PeriodSubcategories");

            migrationBuilder.DropTable(
                name: "BudgetPeriods");
        }
    }
}
