using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PersonalFinance.Application.Accounts;
using PersonalFinance.Infrastructure.Accounts;
using PersonalFinance.Infrastructure.Persistence.Profiles;
using PersonalFinance.Tests.Support;
using Xunit;

namespace PersonalFinance.IntegrationTests.Profiles;

public sealed class FirstPeriodChoicesTests
{
    [Fact]
    public async Task Accessible_participants_receive_only_current_choices_and_profile_currency()
    {
        await using var host = new AccountTestHost();
        await host.MigrateAsync();
        var owner = await AddAccount(host);
        var editor = await AddAccount(host);
        var viewer = await AddAccount(host);
        var outsider = await AddAccount(host);
        var profileId = Guid.NewGuid();
        var otherProfileId = Guid.NewGuid();
        var activeCategoryId = Guid.NewGuid();
        var stoppedCategoryId = Guid.NewGuid();
        var stoppedChildParentId = Guid.NewGuid();
        var activeSubcategoryId = Guid.NewGuid();
        var stoppedSubcategoryId = Guid.NewGuid();
        var childOfStoppedCategoryId = Guid.NewGuid();
        await host.WithDatabaseAsync(async db =>
        {
            db.BudgetProfiles.AddRange(
                new BudgetProfileRecord { Id = profileId, OwnerAccountId = owner, Name = "Choices", MainCurrencyCode = "GBP" },
                new BudgetProfileRecord { Id = otherProfileId, OwnerAccountId = outsider, Name = "Other", MainCurrencyCode = "GBP" });
            db.ProfileAccess.Add(new ProfileAccessRecord { ProfileId = profileId, AccountId = viewer, Role = "view_only" });
            db.ProfileAccess.Add(new ProfileAccessRecord { ProfileId = profileId, AccountId = editor, Role = "editor" });
            db.Categories.AddRange(
                new CategoryRecord { Id = activeCategoryId, ProfileId = profileId, Name = "Income", Kind = "income" },
                new CategoryRecord { Id = stoppedCategoryId, ProfileId = profileId, Name = "Stopped", Kind = "ordinary", TrackingStoppedAt = DateTimeOffset.UtcNow },
                new CategoryRecord { Id = stoppedChildParentId, ProfileId = profileId, Name = "Groceries", Kind = "ordinary" },
                new CategoryRecord { Id = Guid.NewGuid(), ProfileId = otherProfileId, Name = "Other profile category", Kind = "ordinary" });
            db.Subcategories.AddRange(
                new SubcategoryRecord { Id = activeSubcategoryId, CategoryId = activeCategoryId, Name = "Salary" },
                new SubcategoryRecord { Id = stoppedSubcategoryId, CategoryId = activeCategoryId, Name = "Old salary", TrackingStoppedAt = DateTimeOffset.UtcNow },
                new SubcategoryRecord { Id = childOfStoppedCategoryId, CategoryId = stoppedCategoryId, Name = "Stopped child" },
                new SubcategoryRecord { Id = Guid.NewGuid(), CategoryId = stoppedChildParentId, Name = "Market" });
            return await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        });

        foreach (var (accountId, role) in new[] { (owner, "owner"), (editor, "editor"), (viewer, "view_only") })
        {
            using var client = await ClientFor(host, accountId);
            using var response = await client.GetAsync($"/api/budget-profiles/{profileId}/first-period-choices", TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.True(response.Headers.CacheControl?.NoStore);
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
            Assert.Equal("GBP", json.RootElement.GetProperty("mainCurrency").GetString());
            var categories = json.RootElement.GetProperty("categories").EnumerateArray().ToArray();
            Assert.Equal(role, json.RootElement.GetProperty("role").GetString());
            Assert.Equal(2, categories.Length);
            var selectedCategory = Assert.Single(categories, category => category.GetProperty("id").GetGuid() == activeCategoryId);
            Assert.Equal("Income", selectedCategory.GetProperty("name").GetString());
            var selectedSubcategory = Assert.Single(selectedCategory.GetProperty("subcategories").EnumerateArray());
            Assert.Equal(activeSubcategoryId, selectedSubcategory.GetProperty("id").GetGuid());
            Assert.Equal("Salary", selectedSubcategory.GetProperty("name").GetString());
            var groceryCategory = Assert.Single(categories, category => category.GetProperty("id").GetGuid() == stoppedChildParentId);
            Assert.Equal("Market", Assert.Single(groceryCategory.GetProperty("subcategories").EnumerateArray()).GetProperty("name").GetString());
            Assert.DoesNotContain("Stopped", json.RootElement.ToString());
            Assert.DoesNotContain("Other profile category", json.RootElement.ToString());
        }

        using var outsiderClient = await ClientFor(host, outsider);
        using var inaccessible = await outsiderClient.GetAsync($"/api/budget-profiles/{profileId}/first-period-choices", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.NotFound, inaccessible.StatusCode);
        Assert.True(inaccessible.Headers.CacheControl?.NoStore);
    }

    [Fact]
    public async Task Anonymous_and_revoked_participants_cannot_read_first_period_choices()
    {
        await using var host = new AccountTestHost();
        await host.MigrateAsync();
        var owner = await AddAccount(host);
        var participant = await AddAccount(host);
        var profileId = Guid.NewGuid();
        await host.WithDatabaseAsync(async db =>
        {
            db.BudgetProfiles.Add(new BudgetProfileRecord { Id = profileId, OwnerAccountId = owner, Name = "Private", MainCurrencyCode = "GBP" });
            db.ProfileAccess.Add(new ProfileAccessRecord { ProfileId = profileId, AccountId = participant, Role = "editor" });
            return await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        });

        using var client = await ClientFor(host, participant);
        await host.WithDatabaseAsync(db => db.ProfileAccess.Where(access => access.ProfileId == profileId && access.AccountId == participant)
            .ExecuteDeleteAsync(TestContext.Current.CancellationToken));
        using var revoked = await client.GetAsync($"/api/budget-profiles/{profileId}/first-period-choices", TestContext.Current.CancellationToken);
        using var anonymous = host.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        using var unauthenticated = await anonymous.GetAsync($"/api/budget-profiles/{profileId}/first-period-choices", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.NotFound, revoked.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, unauthenticated.StatusCode);
        Assert.True(revoked.Headers.CacheControl?.NoStore);
        Assert.True(unauthenticated.Headers.CacheControl?.NoStore);
    }

    private static async Task<HttpClient> ClientFor(AccountTestHost host, Guid accountId)
    {
        using var scope = host.Services.CreateScope();
        var sessionId = await scope.ServiceProvider.GetRequiredService<IBffSessionStore>().CreateAsync(
            new BffSession(accountId, "synthetic-access", "synthetic-refresh", DateTimeOffset.UtcNow.AddMinutes(15),
                DateTimeOffset.UtcNow.AddHours(1)), TestContext.Current.CancellationToken);
        var client = host.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Add("Cookie", "__Host-PF.Session=" + sessionId);
        return client;
    }

    private static async Task<Guid> AddAccount(AccountTestHost host)
    {
        var id = Guid.NewGuid();
        await host.WithDatabaseAsync(async db =>
        {
            db.Users.Add(new AccountIdentityUser { Id = id, UserName = id + "@example.test", Email = id + "@example.test", EmailConfirmed = true });
            return await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        });
        return id;
    }
}
