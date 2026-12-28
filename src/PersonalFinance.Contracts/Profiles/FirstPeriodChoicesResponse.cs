namespace PersonalFinance.Contracts.Profiles;

public sealed record FirstPeriodChoicesResponse(Guid ProfileId, string Role, string MainCurrency,
    IReadOnlyList<FirstPeriodCategoryChoiceResponse> Categories);

public sealed record FirstPeriodCategoryChoiceResponse(Guid Id, string Name, string Kind,
    IReadOnlyList<FirstPeriodSubcategoryChoiceResponse> Subcategories);

public sealed record FirstPeriodSubcategoryChoiceResponse(Guid Id, string Name);

public sealed record CreateFirstBudgetPeriodRequest(DateOnly StartDate, DateOnly EndDate,
    IReadOnlyList<CreateFirstPeriodCategoryRequest>? Categories);

public sealed record CreateFirstPeriodCategoryRequest(Guid CategoryId,
    IReadOnlyList<CreateFirstPeriodSubcategoryRequest>? Subcategories);

public sealed record CreateFirstPeriodSubcategoryRequest(Guid SubcategoryId, decimal AllocationAmount);

public sealed record CreatedBudgetPeriodResponse(Guid PeriodId, Guid ProfileId);
