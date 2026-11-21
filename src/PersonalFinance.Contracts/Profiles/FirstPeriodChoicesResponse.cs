namespace PersonalFinance.Contracts.Profiles;

// Comment ID: CLASS-103. Exposes the profile's main currency and current first-period choices to the browser.
public sealed record FirstPeriodChoicesResponse(Guid ProfileId, string Role, string MainCurrency,
    IReadOnlyList<FirstPeriodCategoryChoiceResponse> Categories);

// Comment ID: CLASS-104. Exposes one selectable category and its selectable subcategories.
public sealed record FirstPeriodCategoryChoiceResponse(Guid Id, string Name, string Kind,
    IReadOnlyList<FirstPeriodSubcategoryChoiceResponse> Subcategories);

// Comment ID: CLASS-105. Exposes one selectable subcategory identity and display name.
public sealed record FirstPeriodSubcategoryChoiceResponse(Guid Id, string Name);
