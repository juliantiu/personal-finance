using System.Data;
using Microsoft.EntityFrameworkCore;
using PersonalFinance.Application.Profiles;
using PersonalFinance.Domain.Profiles;
using PersonalFinance.Infrastructure.Persistence;
using PersonalFinance.Infrastructure.Persistence.Profiles;

namespace PersonalFinance.Infrastructure.Profiles;

public sealed class EfFirstBudgetPeriodWriter(AccountIdentityDbContext database) : IFirstBudgetPeriodWriter
{
    public async Task<CreateFirstBudgetPeriodResult> CreateAsync(Guid accountId, Guid profileId, BudgetPeriod period,
        CancellationToken cancellationToken)
    {
        await using var transaction = await database.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        try
        {
            await EfFirstBudgetPeriodWriteLock.AcquireAsync(database, profileId, cancellationToken);
        }
        catch (TimeoutException)
        {
            return new CreateFirstBudgetPeriodResult(CreateFirstBudgetPeriodStatus.Conflict, null);
        }

        if (!await CanEditAsync(accountId, profileId, cancellationToken))
            return new CreateFirstBudgetPeriodResult(CreateFirstBudgetPeriodStatus.NotFound, null);
        if (await database.BudgetPeriods.AnyAsync(value => value.ProfileId == profileId, cancellationToken))
            return new CreateFirstBudgetPeriodResult(CreateFirstBudgetPeriodStatus.Conflict, null);

        var categoryIds = period.SelectedCategories.Select(value => value.CategoryId).ToArray();
        var currentCategories = await database.Categories
            .Where(value => value.ProfileId == profileId && categoryIds.Contains(value.Id) && value.TrackingStoppedAt == null)
            .ToDictionaryAsync(value => value.Id, cancellationToken);
        if (currentCategories.Count != categoryIds.Length)
            return new CreateFirstBudgetPeriodResult(CreateFirstBudgetPeriodStatus.SelectionChanged, null);

        var subcategoryIds = period.SelectedCategories.SelectMany(value => value.Subcategories)
            .Select(value => value.SubcategoryId).ToArray();
        var currentSubcategories = await database.Subcategories
            .Where(value => subcategoryIds.Contains(value.Id) && value.TrackingStoppedAt == null)
            .ToDictionaryAsync(value => value.Id, cancellationToken);
        if (currentSubcategories.Count != subcategoryIds.Length)
            return new CreateFirstBudgetPeriodResult(CreateFirstBudgetPeriodStatus.SelectionChanged, null);

        foreach (var selection in period.SelectedCategories)
        {
            var category = currentCategories[selection.CategoryId];
            if (category.Kind != selection.Kind || selection.Subcategories.Any(item =>
                    !currentSubcategories.TryGetValue(item.SubcategoryId, out var subcategory) || subcategory.CategoryId != category.Id))
                return new CreateFirstBudgetPeriodResult(CreateFirstBudgetPeriodStatus.SelectionChanged, null);
        }

        database.BudgetPeriods.Add(new BudgetPeriodRecord
        {
            Id = period.Id,
            ProfileId = profileId,
            StartDate = period.StartDate,
            EndDate = period.EndDate
        });
        database.PeriodCategories.AddRange(period.SelectedCategories.Select(value => new PeriodCategoryRecord
        {
            PeriodId = period.Id,
            CategoryId = value.CategoryId
        }));
        database.PeriodSubcategories.AddRange(period.SelectedCategories.SelectMany(category => category.Subcategories.Select(item =>
            new PeriodSubcategoryRecord
            {
                PeriodId = period.Id,
                SubcategoryId = item.SubcategoryId,
                AllocationAmount = item.AllocationAmount
            })));

        await database.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new CreateFirstBudgetPeriodResult(CreateFirstBudgetPeriodStatus.Created, period.Id);
    }

    // Comment ID: METHOD-210. Requires current owner or editor access at the write boundary.
    private async Task<bool> CanEditAsync(Guid accountId, Guid profileId, CancellationToken cancellationToken) =>
        await database.BudgetProfiles.AnyAsync(profile => profile.Id == profileId && profile.OwnerAccountId == accountId, cancellationToken)
        || await database.ProfileAccess.AnyAsync(access => access.ProfileId == profileId && access.AccountId == accountId && access.Role == "editor", cancellationToken);
}
