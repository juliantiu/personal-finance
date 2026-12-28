namespace PersonalFinance.Domain.Profiles;

// Comment ID: CLASS-200. Represents one profile budget period and its independent category and subcategory allocations.
public sealed class BudgetPeriod
{
    private BudgetPeriod(Guid id, Guid profileId, DateOnly startDate, DateOnly endDate,
        IReadOnlyList<BudgetPeriodCategorySelection> selectedCategories)
    {
        Id = id;
        ProfileId = profileId;
        StartDate = startDate;
        EndDate = endDate;
        SelectedCategories = selectedCategories;
    }

    public Guid Id { get; }
    public Guid ProfileId { get; }
    public DateOnly StartDate { get; }
    public DateOnly EndDate { get; }
    public IReadOnlyList<BudgetPeriodCategorySelection> SelectedCategories { get; }

    public static BudgetPeriod Create(Guid profileId, DateOnly startDate, DateOnly endDate,
        IEnumerable<BudgetPeriodCategorySelection> selectedCategories)
    {
        ArgumentNullException.ThrowIfNull(selectedCategories);
        if (profileId == Guid.Empty) throw new ArgumentException("A profile is required.", nameof(profileId));
        if (startDate > endDate) throw new ArgumentException("The start date must be on or before the end date.", nameof(startDate));

        var categories = selectedCategories.ToArray();
        if (categories.Length == 0) throw new ArgumentException("Select at least one category.", nameof(selectedCategories));
        if (categories.Any(category => category is null)) throw new ArgumentException("Category selections cannot be null.", nameof(selectedCategories));
        if (categories.Any(category => category.CategoryId == Guid.Empty)) throw new ArgumentException("Each category selection needs an identity.", nameof(selectedCategories));
        if (categories.Select(category => category.CategoryId).Distinct().Count() != categories.Length)
            throw new ArgumentException("A category can be selected only once.", nameof(selectedCategories));

        var normalized = categories.Select(category => category.Normalize()).ToArray();
        var subcategoryIds = normalized.SelectMany(category => category.Subcategories).Select(item => item.SubcategoryId).ToArray();
        if (subcategoryIds.Length == 0) throw new ArgumentException("Select at least one subcategory.", nameof(selectedCategories));
        if (subcategoryIds.Any(id => id == Guid.Empty)) throw new ArgumentException("Each subcategory selection needs an identity.", nameof(selectedCategories));
        if (subcategoryIds.Distinct().Count() != subcategoryIds.Length)
            throw new ArgumentException("A subcategory can be selected only once.", nameof(selectedCategories));

        return new BudgetPeriod(Guid.NewGuid(), profileId, startDate, endDate, normalized);
    }

    public decimal GetCategoryAllocation(Guid categoryId) => SelectedCategories
        .Where(category => category.CategoryId == categoryId)
        .SelectMany(category => category.Subcategories)
        .Sum(item => item.AllocationAmount);

    public decimal ExpectedIncome => SelectedCategories
        .Where(category => category.Kind == "income")
        .SelectMany(category => category.Subcategories)
        .Sum(item => item.AllocationAmount);
}

public sealed record BudgetPeriodCategorySelection(Guid CategoryId, string Kind,
    IReadOnlyList<BudgetPeriodSubcategoryAllocation> Subcategories)
{
    internal BudgetPeriodCategorySelection Normalize()
    {
        if (string.IsNullOrWhiteSpace(Kind) || Kind is not ("income" or "savings" or "debt" or "ordinary"))
            throw new ArgumentException("A supported category kind is required.", nameof(Kind));
        ArgumentNullException.ThrowIfNull(Subcategories);
        return this with { Subcategories = Subcategories.Select(item => item.Normalize()).ToArray() };
    }
}

public sealed record BudgetPeriodSubcategoryAllocation(Guid SubcategoryId, decimal AllocationAmount)
{
    internal BudgetPeriodSubcategoryAllocation Normalize()
    {
        if (SubcategoryId == Guid.Empty) throw new ArgumentException("A subcategory identity is required.", nameof(SubcategoryId));
        if (AllocationAmount < 0) throw new ArgumentOutOfRangeException(nameof(AllocationAmount), "Allocations must be nonnegative.");
        return this with { AllocationAmount = decimal.Round(AllocationAmount, 2, MidpointRounding.AwayFromZero) };
    }
}
