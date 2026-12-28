namespace PersonalFinance.Contracts.Profiles;

public sealed record ProfileCategoryDetailsResponse(Guid Id, string Name, string Kind);

public sealed record ProfilePaymentMethodDetailsResponse(string Kind);

public sealed record ProfileTagDetailsResponse(string Name, string? Role);

public sealed record ProfileDetailsResponse(
    Guid Id,
    string Name,
    string MainCurrency,
    IReadOnlyList<string> AdditionalCurrencies,
    string Role,
    IReadOnlyList<ProfileCategoryDetailsResponse> Categories,
    IReadOnlyList<ProfilePaymentMethodDetailsResponse> PaymentMethods,
    IReadOnlyList<ProfileTagDetailsResponse> Tags,
    Guid? FirstPeriodId = null);

public sealed record BudgetPeriodSubcategoryResponse(Guid Id, string Name, decimal AllocationAmount);

public sealed record BudgetPeriodCategoryResponse(Guid Id, string Name, string Kind,
    IReadOnlyList<BudgetPeriodSubcategoryResponse> Subcategories, decimal AllocationAmount);

public sealed record BudgetPeriodResponse(Guid Id, Guid ProfileId, DateOnly StartDate, DateOnly EndDate,
    string MainCurrency, string Role, IReadOnlyList<BudgetPeriodCategoryResponse> Categories);
