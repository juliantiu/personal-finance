using Mediator;

namespace PersonalFinance.Application.Profiles;

public sealed record FirstPeriodSubcategoryChoice(Guid Id, string Name);

public sealed record FirstPeriodCategoryChoice(Guid Id, string Name, string Kind,
    IReadOnlyList<FirstPeriodSubcategoryChoice> Subcategories);

public sealed record FirstPeriodChoices(Guid ProfileId, string Role, string MainCurrency,
    IReadOnlyList<FirstPeriodCategoryChoice> Categories);

public interface IFirstPeriodChoicesReader
{
    Task<FirstPeriodChoices?> GetAsync(Guid accountId, Guid profileId, CancellationToken cancellationToken);
}

public sealed record GetFirstPeriodChoicesQuery(Guid ProfileId) : IQuery<FirstPeriodChoices?>;

public sealed class GetFirstPeriodChoicesHandler(ICurrentAccount currentAccount, IFirstPeriodChoicesReader choices)
    : IQueryHandler<GetFirstPeriodChoicesQuery, FirstPeriodChoices?>
{
    public async ValueTask<FirstPeriodChoices?> Handle(GetFirstPeriodChoicesQuery query, CancellationToken cancellationToken)
    {
        var accountId = await currentAccount.GetAccountIdAsync(cancellationToken)
            ?? throw new UnauthenticatedAccountException();
        return await choices.GetAsync(accountId, query.ProfileId, cancellationToken);
    }
}
