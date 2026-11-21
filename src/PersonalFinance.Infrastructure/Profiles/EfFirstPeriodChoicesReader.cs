using Microsoft.EntityFrameworkCore;
using PersonalFinance.Application.Profiles;
using PersonalFinance.Infrastructure.Persistence;

namespace PersonalFinance.Infrastructure.Profiles;

public sealed class EfFirstPeriodChoicesReader(AccountIdentityDbContext database) : IFirstPeriodChoicesReader
{
    public async Task<FirstPeriodChoices?> GetAsync(Guid accountId, Guid profileId, CancellationToken cancellationToken)
    {
        var profile = await database.BudgetProfiles.AsNoTracking()
            .Where(profile => profile.Id == profileId &&
                (profile.OwnerAccountId == accountId || database.ProfileAccess.Any(access =>
                    access.ProfileId == profile.Id && access.AccountId == accountId)))
            .Select(profile => new
            {
                profile.Id,
                profile.MainCurrencyCode,
                Role = profile.OwnerAccountId == accountId ? "owner" : database.ProfileAccess
                    .Where(access => access.ProfileId == profile.Id && access.AccountId == accountId)
                    .Select(access => access.Role).First(),
                Categories = database.Categories.Where(category => category.ProfileId == profile.Id && category.TrackingStoppedAt == null)
                    .OrderBy(category => category.Kind).ThenBy(category => category.Id)
                    .Select(category => new
                    {
                        category.Id,
                        category.Name,
                        category.Kind,
                        Subcategories = database.Subcategories.Where(subcategory =>
                                subcategory.CategoryId == category.Id && subcategory.TrackingStoppedAt == null)
                            .OrderBy(subcategory => subcategory.Name).ThenBy(subcategory => subcategory.Id)
                            .Select(subcategory => new { subcategory.Id, subcategory.Name }).ToList()
                    }).ToList()
            })
            .SingleOrDefaultAsync(cancellationToken);

        return profile is null ? null : new FirstPeriodChoices(profile.Id, profile.Role, profile.MainCurrencyCode,
            profile.Categories.Select(category => new FirstPeriodCategoryChoice(category.Id, category.Name, category.Kind,
                category.Subcategories.Select(subcategory => new FirstPeriodSubcategoryChoice(subcategory.Id, subcategory.Name)).ToArray()))
                .ToArray());
    }
}
