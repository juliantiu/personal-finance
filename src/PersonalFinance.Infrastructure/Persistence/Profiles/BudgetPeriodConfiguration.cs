using Microsoft.EntityFrameworkCore;

namespace PersonalFinance.Infrastructure.Persistence.Profiles;

internal static class BudgetPeriodConfiguration
{
    internal static void ConfigureBudgetPeriods(this ModelBuilder builder)
    {
        builder.Entity<BudgetPeriodRecord>(period =>
        {
            period.ToTable("BudgetPeriods", table =>
                table.HasCheckConstraint("CK_BudgetPeriods_DateRange", "[StartDate] <= [EndDate]"));
            period.HasKey(value => value.Id);
            period.Property(value => value.StartDate).HasColumnType("date");
            period.Property(value => value.EndDate).HasColumnType("date");
            period.HasIndex(value => value.ProfileId);
            period.HasOne<BudgetProfileRecord>().WithMany().HasForeignKey(value => value.ProfileId)
                .OnDelete(DeleteBehavior.Cascade);
        });
        builder.Entity<PeriodCategoryRecord>(selection =>
        {
            selection.ToTable("PeriodCategories");
            selection.HasKey(value => new { value.PeriodId, value.CategoryId });
            selection.HasOne<BudgetPeriodRecord>().WithMany().HasForeignKey(value => value.PeriodId)
                .OnDelete(DeleteBehavior.Cascade);
            selection.HasOne<CategoryRecord>().WithMany().HasForeignKey(value => value.CategoryId)
                .OnDelete(DeleteBehavior.NoAction);
        });
        builder.Entity<PeriodSubcategoryRecord>(selection =>
        {
            selection.ToTable("PeriodSubcategories", table =>
                table.HasCheckConstraint("CK_PeriodSubcategories_AllocationAmount", "[AllocationAmount] >= 0"));
            selection.HasKey(value => new { value.PeriodId, value.SubcategoryId });
            selection.Property(value => value.AllocationAmount).HasColumnType("decimal(38,2)");
            selection.HasOne<BudgetPeriodRecord>().WithMany().HasForeignKey(value => value.PeriodId)
                .OnDelete(DeleteBehavior.Cascade);
            selection.HasOne<SubcategoryRecord>().WithMany().HasForeignKey(value => value.SubcategoryId)
                .OnDelete(DeleteBehavior.NoAction);
        });
    }
}
