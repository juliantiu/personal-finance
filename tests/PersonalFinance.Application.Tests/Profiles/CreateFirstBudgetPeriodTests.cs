using PersonalFinance.Application.Profiles;
using Xunit;

namespace PersonalFinance.Application.Tests.Profiles;

public sealed class CreateFirstBudgetPeriodTests
{
    [Fact]
    public async Task Handler_uses_authoritative_category_kind_and_forwards_the_period_to_the_writer()
    {
        var accountId = Guid.NewGuid();
        var profileId = Guid.NewGuid();
        var categoryId = Guid.NewGuid();
        var subcategoryId = Guid.NewGuid();
        var writer = new Writer();
        var handler = new CreateFirstBudgetPeriodHandler(new CurrentAccount(accountId),
            new ChoicesReader(new FirstPeriodChoices(profileId, "editor", "GBP",
            [new FirstPeriodCategoryChoice(categoryId, "Earnings", "income",
                [new FirstPeriodSubcategoryChoice(subcategoryId, "Pay")])])), writer);

        var result = await handler.Handle(new CreateFirstBudgetPeriodCommand(profileId,
            new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30),
            [new FirstPeriodCategoryInput(categoryId,
                [new FirstPeriodSubcategoryInput(subcategoryId, 123.455m)])]), TestContext.Current.CancellationToken);

        Assert.Equal(CreateFirstBudgetPeriodStatus.Created, result.Status);
        Assert.Equal(accountId, writer.AccountId);
        Assert.Equal("income", writer.Period!.SelectedCategories.Single().Kind);
        Assert.Equal(123.46m, writer.Period.ExpectedIncome);
    }

    [Fact]
    public async Task Handler_denies_viewers_and_returns_conflict_for_choices_that_are_no_longer_current()
    {
        var profileId = Guid.NewGuid();
        var categoryId = Guid.NewGuid();
        var subcategoryId = Guid.NewGuid();
        var selection = new[] { new FirstPeriodCategoryInput(categoryId,
            [new FirstPeriodSubcategoryInput(subcategoryId, 0m)]) };
        var writer = new Writer();
        var viewer = new CreateFirstBudgetPeriodHandler(new CurrentAccount(Guid.NewGuid()),
            new ChoicesReader(new FirstPeriodChoices(profileId, "view_only", "GBP", [])), writer);
        var stale = new CreateFirstBudgetPeriodHandler(new CurrentAccount(Guid.NewGuid()),
            new ChoicesReader(new FirstPeriodChoices(profileId, "owner", "GBP", [])), writer);

        Assert.Equal(CreateFirstBudgetPeriodStatus.NotFound,
            (await viewer.Handle(new CreateFirstBudgetPeriodCommand(profileId, new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 1), selection),
                TestContext.Current.CancellationToken)).Status);
        Assert.Equal(CreateFirstBudgetPeriodStatus.SelectionChanged,
            (await stale.Handle(new CreateFirstBudgetPeriodCommand(profileId, new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 1), selection),
                TestContext.Current.CancellationToken)).Status);
        Assert.Null(writer.Period);
    }

    [Fact]
    public void Validator_rejects_invalid_dates_empty_selections_and_negative_amounts()
    {
        var profileId = Guid.NewGuid();
        var validator = new CreateFirstBudgetPeriodValidator();

        Assert.False(validator.Validate(new CreateFirstBudgetPeriodCommand(profileId, new DateOnly(2026, 1, 2),
            new DateOnly(2026, 1, 1), [])).IsValid);
        Assert.False(validator.Validate(new CreateFirstBudgetPeriodCommand(profileId, new DateOnly(2026, 1, 1),
            new DateOnly(2026, 1, 1), [new FirstPeriodCategoryInput(Guid.NewGuid(), [])])).IsValid);
        Assert.False(validator.Validate(new CreateFirstBudgetPeriodCommand(profileId, new DateOnly(2026, 1, 1),
            new DateOnly(2026, 1, 1), [new FirstPeriodCategoryInput(Guid.NewGuid(),
                [new FirstPeriodSubcategoryInput(Guid.NewGuid(), -0.01m)])])).IsValid);
    }

    private sealed class CurrentAccount(Guid? id) : ICurrentAccount
    {
        public Task<Guid?> GetAccountIdAsync(CancellationToken cancellationToken) => Task.FromResult(id);
    }

    private sealed class ChoicesReader(FirstPeriodChoices? value) : IFirstPeriodChoicesReader
    {
        public Task<FirstPeriodChoices?> GetAsync(Guid accountId, Guid profileId, CancellationToken cancellationToken) => Task.FromResult(value);
    }

    private sealed class Writer : IFirstBudgetPeriodWriter
    {
        public Guid? AccountId { get; private set; }
        public PersonalFinance.Domain.Profiles.BudgetPeriod? Period { get; private set; }

        public Task<CreateFirstBudgetPeriodResult> CreateAsync(Guid accountId, Guid profileId,
            PersonalFinance.Domain.Profiles.BudgetPeriod period, CancellationToken cancellationToken)
        {
            AccountId = accountId;
            Period = period;
            return Task.FromResult(new CreateFirstBudgetPeriodResult(CreateFirstBudgetPeriodStatus.Created, period.Id));
        }
    }
}
