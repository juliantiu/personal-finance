using PersonalFinance.Domain.Profiles;
using Xunit;

namespace PersonalFinance.Domain.Tests.Profiles;

public sealed class BudgetPeriodTests
{
    [Fact]
    public void Creates_a_period_with_inclusive_single_day_dates_and_rounded_allocations()
    {
        var profileId = Guid.NewGuid();
        var categoryId = Guid.NewGuid();
        var subcategoryId = Guid.NewGuid();
        var date = new DateOnly(2026, 11, 21);

        var period = BudgetPeriod.Create(profileId, date, date,
        [
            new BudgetPeriodCategorySelection(categoryId, "income",
            [
                new BudgetPeriodSubcategoryAllocation(subcategoryId, 1.245m)
            ])
        ]);

        Assert.Equal(profileId, period.ProfileId);
        Assert.Equal(date, period.StartDate);
        Assert.Equal(date, period.EndDate);
        Assert.Equal(1.25m, period.SelectedCategories.Single().Subcategories.Single().AllocationAmount);
        Assert.Equal(1.25m, period.GetCategoryAllocation(categoryId));
        Assert.Equal(1.25m, period.ExpectedIncome);
    }

    [Fact]
    public void Requires_ordered_dates_and_at_least_one_category_and_subcategory()
    {
        var categoryId = Guid.NewGuid();
        var subcategoryId = Guid.NewGuid();
        var selections = new[]
        {
            new BudgetPeriodCategorySelection(categoryId, "ordinary",
            [new BudgetPeriodSubcategoryAllocation(subcategoryId, 0m)])
        };
        var start = new DateOnly(2026, 11, 22);
        var end = new DateOnly(2026, 11, 21);

        Assert.Throws<ArgumentException>(() => BudgetPeriod.Create(Guid.NewGuid(), start, end, selections));
        Assert.Throws<ArgumentException>(() => BudgetPeriod.Create(Guid.NewGuid(), end, end, []));
        Assert.Throws<ArgumentException>(() => BudgetPeriod.Create(Guid.NewGuid(), end, end,
            [new BudgetPeriodCategorySelection(categoryId, "ordinary", [])]));
    }

    [Fact]
    public void Rejects_negative_allocations_and_sums_each_category_from_rounded_children()
    {
        var profileId = Guid.NewGuid();
        var incomeId = Guid.NewGuid();
        var incomeChild = Guid.NewGuid();
        var otherId = Guid.NewGuid();
        var childOne = Guid.NewGuid();
        var childTwo = Guid.NewGuid();
        var date = new DateOnly(2026, 11, 21);

        Assert.Throws<ArgumentOutOfRangeException>(() => BudgetPeriod.Create(profileId, date, date,
        [new BudgetPeriodCategorySelection(incomeId, "income",
        [new BudgetPeriodSubcategoryAllocation(incomeChild, -0.001m)])]));

        var period = BudgetPeriod.Create(profileId, date, date,
        [
            new BudgetPeriodCategorySelection(incomeId, "income",
            [new BudgetPeriodSubcategoryAllocation(incomeChild, 50m)]),
            new BudgetPeriodCategorySelection(otherId, "ordinary",
            [
                new BudgetPeriodSubcategoryAllocation(childOne, 1.234m),
                new BudgetPeriodSubcategoryAllocation(childTwo, 2.345m)
            ])
        ]);

        Assert.Equal(3.58m, period.GetCategoryAllocation(otherId));
        Assert.Equal(50m, period.ExpectedIncome);
    }
}
