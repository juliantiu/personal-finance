using Mediator;

namespace PersonalFinance.Application.Profiles;

public sealed record BudgetPeriodSubcategoryDetails(Guid Id, string Name, decimal AllocationAmount);

public sealed record BudgetPeriodCategoryDetails(Guid Id, string Name, string Kind,
    IReadOnlyList<BudgetPeriodSubcategoryDetails> Subcategories, decimal AllocationAmount);

public sealed record AccessibleBudgetPeriod(Guid Id, Guid ProfileId, DateOnly StartDate, DateOnly EndDate,
    string MainCurrency, string Role, IReadOnlyList<BudgetPeriodCategoryDetails> Categories);

public interface IBudgetPeriodDetailsReader
{
    Task<AccessibleBudgetPeriod?> GetAsync(Guid accountId, Guid profileId, Guid periodId, CancellationToken cancellationToken);
}

public sealed record GetBudgetPeriodQuery(Guid ProfileId, Guid PeriodId) : IQuery<AccessibleBudgetPeriod?>;

public sealed class GetBudgetPeriodHandler(ICurrentAccount currentAccount, IBudgetPeriodDetailsReader periods)
    : IQueryHandler<GetBudgetPeriodQuery, AccessibleBudgetPeriod?>
{
    public async ValueTask<AccessibleBudgetPeriod?> Handle(GetBudgetPeriodQuery query, CancellationToken cancellationToken)
    {
        var accountId = await currentAccount.GetAccountIdAsync(cancellationToken)
            ?? throw new UnauthenticatedAccountException();
        return await periods.GetAsync(accountId, query.ProfileId, query.PeriodId, cancellationToken);
    }
}
