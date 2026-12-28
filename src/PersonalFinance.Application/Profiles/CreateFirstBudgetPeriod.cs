using FluentValidation;
using Mediator;
using PersonalFinance.Domain.Profiles;

namespace PersonalFinance.Application.Profiles;

public sealed record FirstPeriodSubcategoryInput(Guid SubcategoryId, decimal AllocationAmount);

public sealed record FirstPeriodCategoryInput(Guid CategoryId, IReadOnlyList<FirstPeriodSubcategoryInput> Subcategories);

public sealed record CreateFirstBudgetPeriodCommand(Guid ProfileId, DateOnly StartDate, DateOnly EndDate,
    IReadOnlyList<FirstPeriodCategoryInput> Categories) : ICommand<CreateFirstBudgetPeriodResult>;

public sealed class CreateFirstBudgetPeriodValidator : AbstractValidator<CreateFirstBudgetPeriodCommand>
{
    public CreateFirstBudgetPeriodValidator()
    {
        RuleFor(command => command.ProfileId).NotEqual(Guid.Empty);
        RuleFor(command => command.StartDate).LessThanOrEqualTo(command => command.EndDate)
            .WithMessage("The start date must be on or before the end date.");
        RuleFor(command => command.Categories).NotNull().Must(categories => categories is { Count: > 0 })
            .WithMessage("Select at least one category.");
        RuleFor(command => command.Categories).Must(HasAtLeastOneSubcategory)
            .WithMessage("Select at least one subcategory.");
        RuleFor(command => command.Categories).Must(HaveUniqueCategoryIds)
            .WithMessage("A category can be selected only once.");
        RuleFor(command => command.Categories).Must(HaveUniqueSubcategoryIds)
            .WithMessage("A subcategory can be selected only once.");
        RuleForEach(command => command.Categories).ChildRules(category =>
        {
            category.RuleFor(value => value.CategoryId).NotEqual(Guid.Empty);
            category.RuleFor(value => value.Subcategories).NotNull();
            category.RuleForEach(value => value.Subcategories).ChildRules(subcategory =>
            {
                subcategory.RuleFor(value => value.SubcategoryId).NotEqual(Guid.Empty);
                subcategory.RuleFor(value => value.AllocationAmount).GreaterThanOrEqualTo(0)
                    .WithMessage("Allocations must be nonnegative.");
            });
        });
    }

    private static bool HasAtLeastOneSubcategory(IReadOnlyList<FirstPeriodCategoryInput>? categories) =>
        categories is not null && categories.SelectMany(category => category.Subcategories ?? []).Any();

    private static bool HaveUniqueCategoryIds(IReadOnlyList<FirstPeriodCategoryInput>? categories) =>
        categories is null || categories.Select(category => category.CategoryId).Distinct().Count() == categories.Count;

    private static bool HaveUniqueSubcategoryIds(IReadOnlyList<FirstPeriodCategoryInput>? categories)
    {
        if (categories is null) return true;
        var ids = categories.SelectMany(category => category.Subcategories ?? []).Select(item => item.SubcategoryId).ToArray();
        return ids.Distinct().Count() == ids.Length;
    }
}

public sealed record CreateFirstBudgetPeriodResult(CreateFirstBudgetPeriodStatus Status, Guid? PeriodId);

public enum CreateFirstBudgetPeriodStatus { Created, NotFound, Conflict, SelectionChanged }

public interface IFirstBudgetPeriodWriter
{
    Task<CreateFirstBudgetPeriodResult> CreateAsync(Guid accountId, Guid profileId, BudgetPeriod period,
        CancellationToken cancellationToken);
}

public sealed class CreateFirstBudgetPeriodHandler(ICurrentAccount currentAccount,
    IFirstPeriodChoicesReader choicesReader, IFirstBudgetPeriodWriter writer)
    : ICommandHandler<CreateFirstBudgetPeriodCommand, CreateFirstBudgetPeriodResult>
{
    public async ValueTask<CreateFirstBudgetPeriodResult> Handle(CreateFirstBudgetPeriodCommand command,
        CancellationToken cancellationToken)
    {
        var accountId = await currentAccount.GetAccountIdAsync(cancellationToken)
            ?? throw new UnauthenticatedAccountException();
        var choices = await choicesReader.GetAsync(accountId, command.ProfileId, cancellationToken);
        if (choices is null || choices.Role is not ("owner" or "editor"))
            return new CreateFirstBudgetPeriodResult(CreateFirstBudgetPeriodStatus.NotFound, null);

        var categoriesById = choices.Categories.ToDictionary(category => category.Id);
        var selectedCategories = new List<BudgetPeriodCategorySelection>();
        foreach (var requestedCategory in command.Categories)
        {
            if (!categoriesById.TryGetValue(requestedCategory.CategoryId, out var category))
                return new CreateFirstBudgetPeriodResult(CreateFirstBudgetPeriodStatus.SelectionChanged, null);
            var subcategoriesById = category.Subcategories.ToDictionary(subcategory => subcategory.Id);
            var selectedSubcategories = new List<BudgetPeriodSubcategoryAllocation>();
            foreach (var requestedSubcategory in requestedCategory.Subcategories)
            {
                if (!subcategoriesById.ContainsKey(requestedSubcategory.SubcategoryId))
                    return new CreateFirstBudgetPeriodResult(CreateFirstBudgetPeriodStatus.SelectionChanged, null);
                selectedSubcategories.Add(new BudgetPeriodSubcategoryAllocation(
                    requestedSubcategory.SubcategoryId, requestedSubcategory.AllocationAmount));
            }
            selectedCategories.Add(new BudgetPeriodCategorySelection(category.Id, category.Kind, selectedSubcategories));
        }

        var period = BudgetPeriod.Create(command.ProfileId, command.StartDate, command.EndDate, selectedCategories);
        return await writer.CreateAsync(accountId, command.ProfileId, period, cancellationToken);
    }
}
