using Microsoft.EntityFrameworkCore;
using PersonalFinance.Application.Profiles;
using PersonalFinance.Infrastructure.Persistence;

namespace PersonalFinance.Infrastructure.Profiles;

<<<<<<< HEAD
public sealed class EfBudgetPeriodDetailsReader(AccountIdentityDbContext database) : IBudgetPeriodDetailsReader
{
=======
// Comment ID: CLASS-214. Reads saved period allocations only for participants with current profile access.
public sealed class EfBudgetPeriodDetailsReader(AccountIdentityDbContext database) : IBudgetPeriodDetailsReader
{
    // Comment ID: METHOD-213. Loads persisted period dates and selected rows, deriving category sums from child amounts.
>>>>>>> 9d053a8ffa896e2c6fb66cf76f3820e30eadda6f
    public async Task<AccessibleBudgetPeriod?> GetAsync(Guid accountId, Guid profileId, Guid periodId,
        CancellationToken cancellationToken)
    {
        var header = await database.BudgetPeriods.AsNoTracking()
            .Where(period => period.Id == periodId && period.ProfileId == profileId &&
                (database.BudgetProfiles.Any(profile => profile.Id == profileId && profile.OwnerAccountId == accountId) ||
                 database.ProfileAccess.Any(access => access.ProfileId == profileId && access.AccountId == accountId)))
            .Select(period => new
            {
                period.Id,
                period.ProfileId,
                period.StartDate,
                period.EndDate,
                MainCurrency = database.BudgetProfiles.Where(profile => profile.Id == period.ProfileId)
                    .Select(profile => profile.MainCurrencyCode).Single(),
                Role = database.BudgetProfiles.Where(profile => profile.Id == period.ProfileId && profile.OwnerAccountId == accountId)
                    .Select(_ => "owner").FirstOrDefault() ?? database.ProfileAccess
                    .Where(access => access.ProfileId == period.ProfileId && access.AccountId == accountId)
                    .Select(access => access.Role).First()
            })
            .SingleOrDefaultAsync(cancellationToken);
        if (header is null) return null;

        var categories = await (from selection in database.PeriodCategories.AsNoTracking()
            join category in database.Categories.AsNoTracking() on selection.CategoryId equals category.Id
            where selection.PeriodId == periodId
            orderby category.Kind, category.Id
            select new { category.Id, category.Name, category.Kind }).ToListAsync(cancellationToken);
        var subcategories = await (from selection in database.PeriodSubcategories.AsNoTracking()
            join subcategory in database.Subcategories.AsNoTracking() on selection.SubcategoryId equals subcategory.Id
            where selection.PeriodId == periodId
            orderby subcategory.Name, subcategory.Id
            select new { subcategory.Id, subcategory.CategoryId, subcategory.Name, selection.AllocationAmount })
            .ToListAsync(cancellationToken);

        var categoryDetails = categories.Select(category =>
        {
            var children = subcategories.Where(item => item.CategoryId == category.Id)
                .Select(item => new BudgetPeriodSubcategoryDetails(item.Id, item.Name, item.AllocationAmount)).ToArray();
            return new BudgetPeriodCategoryDetails(category.Id, category.Name, category.Kind, children,
                children.Sum(item => item.AllocationAmount));
        }).ToArray();

        return new AccessibleBudgetPeriod(header.Id, header.ProfileId, header.StartDate, header.EndDate,
            header.MainCurrency, header.Role, categoryDetails);
    }
}
