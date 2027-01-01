using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using PersonalFinance.Application.Accounts;
using PersonalFinance.Contracts.Profiles;
using PersonalFinance.Infrastructure.Accounts;
using PersonalFinance.Infrastructure.Persistence.Profiles;
using PersonalFinance.Tests.Support;
using Xunit;

namespace PersonalFinance.IntegrationTests.Profiles;

public sealed class CreateFirstBudgetPeriodTests
{
    [Fact]
    public async Task Owner_can_create_one_first_period_with_rounded_main_currency_allocations()
    {
        await using var host = new AccountTestHost();
        await host.MigrateAsync();
        var ownerId = await AddAccount(host);
        var profileId = Guid.NewGuid();
        var categoryId = Guid.NewGuid();
        var subcategoryId = Guid.NewGuid();
        await host.WithDatabaseAsync(async db =>
        {
            db.BudgetProfiles.Add(new BudgetProfileRecord
            { Id = profileId, OwnerAccountId = ownerId, Name = "Period", MainCurrencyCode = "GBP" });
            db.Categories.Add(new CategoryRecord { Id = categoryId, ProfileId = profileId, Name = "Income", Kind = "income" });
            db.Subcategories.Add(new SubcategoryRecord { Id = subcategoryId, CategoryId = categoryId, Name = "Salary" });
            return await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        });

        using var client = await ClientFor(host, ownerId);
        var requestBody = new
        {
            startDate = new DateOnly(2026, 11, 1),
            endDate = new DateOnly(2026, 11, 30),
            categories = new[]
            {
                new { categoryId, subcategories = new[] { new { subcategoryId, allocationAmount = 123.455m } } }
            }
        };
        using var response = await client.PostAsJsonAsync($"/api/budget-profiles/{profileId}/periods", requestBody,
            TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        var created = await response.Content.ReadFromJsonAsync<CreatedBudgetPeriodResponse>(TestContext.Current.CancellationToken);
        Assert.NotNull(created);
        Assert.Equal(profileId, created.ProfileId);
        using var periodResponse = await client.GetAsync($"/api/budget-profiles/{profileId}/periods/{created.PeriodId}",
            TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, periodResponse.StatusCode);
        Assert.True(periodResponse.Headers.CacheControl?.NoStore);
        var period = await periodResponse.Content.ReadFromJsonAsync<BudgetPeriodResponse>(TestContext.Current.CancellationToken);
        Assert.NotNull(period);
        Assert.Equal(new DateOnly(2026, 11, 1), period.StartDate);
        Assert.Equal(new DateOnly(2026, 11, 30), period.EndDate);
        Assert.Equal("GBP", period.MainCurrency);
        Assert.Equal(123.46m, Assert.Single(Assert.Single(period.Categories).Subcategories).AllocationAmount);
        Assert.Equal(123.46m, Assert.Single(period.Categories).AllocationAmount);
        var profile = await client.GetFromJsonAsync<ProfileDetailsResponse>($"/api/budget-profiles/{profileId}",
            TestContext.Current.CancellationToken);
        Assert.Equal(created.PeriodId, profile!.FirstPeriodId);

        using var duplicate = await client.PostAsJsonAsync($"/api/budget-profiles/{profileId}/periods", requestBody,
            TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        await host.WithDatabaseAsync(async db =>
        {
            Assert.Equal(1, await db.BudgetPeriods.CountAsync(TestContext.Current.CancellationToken));
            Assert.Equal(1, await db.PeriodCategories.CountAsync(TestContext.Current.CancellationToken));
            Assert.Equal(1, await db.PeriodSubcategories.CountAsync(TestContext.Current.CancellationToken));
            return true;
        });
    }

    [Fact]
    public async Task Concurrent_owner_and_editor_saves_create_exactly_one_complete_period()
    {
        await using var host = new AccountTestHost();
        await host.MigrateAsync();
        var ownerId = await AddAccount(host);
        var editorId = await AddAccount(host);
        var profileId = Guid.NewGuid();
        var categoryId = Guid.NewGuid();
        var subcategoryId = Guid.NewGuid();
        await host.WithDatabaseAsync(async db =>
        {
            db.BudgetProfiles.Add(new BudgetProfileRecord
            { Id = profileId, OwnerAccountId = ownerId, Name = "Concurrent", MainCurrencyCode = "GBP" });
            db.ProfileAccess.Add(new ProfileAccessRecord { ProfileId = profileId, AccountId = editorId, Role = "editor" });
            db.Categories.Add(new CategoryRecord { Id = categoryId, ProfileId = profileId, Name = "Income", Kind = "income" });
            db.Subcategories.Add(new SubcategoryRecord { Id = subcategoryId, CategoryId = categoryId, Name = "Salary" });
            return await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        });
        using var owner = await ClientFor(host, ownerId);
        using var editor = await ClientFor(host, editorId);
        var body = RequestBody(categoryId, subcategoryId, 400m);

        var responses = await Task.WhenAll(
            owner.PostAsJsonAsync($"/api/budget-profiles/{profileId}/periods", body, TestContext.Current.CancellationToken),
            editor.PostAsJsonAsync($"/api/budget-profiles/{profileId}/periods", body, TestContext.Current.CancellationToken));
        try
        {
            Assert.Equal(1, responses.Count(response => response.StatusCode == HttpStatusCode.Created));
            Assert.Equal(1, responses.Count(response => response.StatusCode == HttpStatusCode.Conflict));
            await host.WithDatabaseAsync(async db =>
            {
                Assert.Equal(1, await db.BudgetPeriods.CountAsync(TestContext.Current.CancellationToken));
                Assert.Equal(1, await db.PeriodCategories.CountAsync(TestContext.Current.CancellationToken));
                Assert.Equal(1, await db.PeriodSubcategories.CountAsync(TestContext.Current.CancellationToken));
                return true;
            });
        }
        finally
        {
            foreach (var response in responses) response.Dispose();
        }
    }

    [Fact]
    public async Task Viewer_invalid_input_and_stopped_choices_cannot_create_partial_periods()
    {
        await using var host = new AccountTestHost();
        await host.MigrateAsync();
        var ownerId = await AddAccount(host);
        var viewerId = await AddAccount(host);
        var profileId = Guid.NewGuid();
        var categoryId = Guid.NewGuid();
        var subcategoryId = Guid.NewGuid();
        await host.WithDatabaseAsync(async db =>
        {
            db.BudgetProfiles.Add(new BudgetProfileRecord
            { Id = profileId, OwnerAccountId = ownerId, Name = "Rules", MainCurrencyCode = "GBP" });
            db.ProfileAccess.Add(new ProfileAccessRecord { ProfileId = profileId, AccountId = viewerId, Role = "view_only" });
            db.Categories.Add(new CategoryRecord { Id = categoryId, ProfileId = profileId, Name = "Income", Kind = "income" });
            db.Subcategories.Add(new SubcategoryRecord { Id = subcategoryId, CategoryId = categoryId, Name = "Salary" });
            return await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        });
        using var owner = await ClientFor(host, ownerId);
        using var viewer = await ClientFor(host, viewerId);
        using var noProof = await ClientFor(host, ownerId, includeAntiforgery: false);

        using var missingProof = await noProof.PostAsJsonAsync($"/api/budget-profiles/{profileId}/periods",
            RequestBody(categoryId, subcategoryId, 10m), TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.BadRequest, missingProof.StatusCode);
        using var denied = await viewer.PostAsJsonAsync($"/api/budget-profiles/{profileId}/periods",
            RequestBody(categoryId, subcategoryId, 10m), TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.NotFound, denied.StatusCode);
        using var invalid = await owner.PostAsJsonAsync($"/api/budget-profiles/{profileId}/periods",
            RequestBody(categoryId, subcategoryId, -1m), TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        using var noSelection = await owner.PostAsJsonAsync($"/api/budget-profiles/{profileId}/periods", new
        {
            startDate = new DateOnly(2026, 11, 21), endDate = new DateOnly(2026, 11, 21), categories = Array.Empty<object>()
        }, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.BadRequest, noSelection.StatusCode);

        await host.WithDatabaseAsync(async db =>
        {
            var subcategory = await db.Subcategories.SingleAsync(value => value.Id == subcategoryId,
                TestContext.Current.CancellationToken);
            subcategory.TrackingStoppedAt = DateTimeOffset.UtcNow;
            return await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        });
        using var stale = await owner.PostAsJsonAsync($"/api/budget-profiles/{profileId}/periods",
            RequestBody(categoryId, subcategoryId, 10m), TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        await host.WithDatabaseAsync(async db =>
        {
            Assert.Empty(await db.BudgetPeriods.ToListAsync(TestContext.Current.CancellationToken));
            Assert.Empty(await db.PeriodCategories.ToListAsync(TestContext.Current.CancellationToken));
            Assert.Empty(await db.PeriodSubcategories.ToListAsync(TestContext.Current.CancellationToken));
            return true;
        });
    }

    [Fact]
    public async Task Rejected_antiforgery_and_expired_session_cannot_create_a_period()
    {
        await using var host = new AccountTestHost();
        await host.MigrateAsync();
        var ownerId = await AddAccount(host);
        var profileId = Guid.NewGuid();
        var categoryId = Guid.NewGuid();
        var subcategoryId = Guid.NewGuid();
        await host.WithDatabaseAsync(async db =>
        {
            db.BudgetProfiles.Add(new BudgetProfileRecord
            { Id = profileId, OwnerAccountId = ownerId, Name = "Recovery", MainCurrencyCode = "GBP" });
            db.Categories.Add(new CategoryRecord { Id = categoryId, ProfileId = profileId, Name = "Income", Kind = "income" });
            db.Subcategories.Add(new SubcategoryRecord { Id = subcategoryId, CategoryId = categoryId, Name = "Salary" });
            return await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        });
        using var client = await ClientFor(host, ownerId);
        var body = RequestBody(categoryId, subcategoryId, 10m);
        client.DefaultRequestHeaders.Remove("X-CSRF-TOKEN");
        client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", "rejected-proof");
        using var rejectedProof = await client.PostAsJsonAsync($"/api/budget-profiles/{profileId}/periods", body,
            TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.BadRequest, rejectedProof.StatusCode);

        await host.WithDatabaseAsync(async db =>
        {
            await db.BffSessions.Where(session => session.AccountId == ownerId)
                .ExecuteUpdateAsync(update => update.SetProperty(session => session.ExpiresAt, DateTimeOffset.UtcNow.AddMinutes(-1)),
                    TestContext.Current.CancellationToken);
            return true;
        });
        using var expiredSession = await client.PostAsJsonAsync($"/api/budget-profiles/{profileId}/periods", body,
            TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Unauthorized, expiredSession.StatusCode);
        await host.WithDatabaseAsync(async db =>
        {
            Assert.Empty(await db.BudgetPeriods.ToListAsync(TestContext.Current.CancellationToken));
            return true;
        });
    }

    [Fact]
    public async Task Incremental_period_migration_preserves_existing_account_and_profile_rows()
    {
        await using var host = new AccountTestHost();
        var accountId = Guid.NewGuid();
        var profileId = Guid.NewGuid();
        await host.WithDatabaseAsync(async db =>
        {
            await db.GetService<IMigrator>().MigrateAsync("20261112140131_StopTrackingCategories",
                TestContext.Current.CancellationToken);
            db.Users.Add(new AccountIdentityUser
            { Id = accountId, UserName = "existing@example.test", Email = "existing@example.test", EmailConfirmed = true });
            db.BudgetProfiles.Add(new BudgetProfileRecord
            { Id = profileId, OwnerAccountId = accountId, Name = "Existing profile", MainCurrencyCode = "GBP" });
            return await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        });

        await host.MigrateAsync();

        await host.WithDatabaseAsync(async db =>
        {
            Assert.True(await db.Users.AnyAsync(user => user.Id == accountId, TestContext.Current.CancellationToken));
            Assert.True(await db.BudgetProfiles.AnyAsync(profile => profile.Id == profileId && profile.Name == "Existing profile",
                TestContext.Current.CancellationToken));
            Assert.Empty(await db.BudgetPeriods.ToListAsync(TestContext.Current.CancellationToken));
            return true;
        });
    }

    private static async Task<HttpClient> ClientFor(AccountTestHost host, Guid accountId, bool includeAntiforgery = true)
    {
        using var scope = host.Services.CreateScope();
        var sessionId = await scope.ServiceProvider.GetRequiredService<IBffSessionStore>().CreateAsync(
            new BffSession(accountId, "synthetic-access", "synthetic-refresh", DateTimeOffset.UtcNow.AddMinutes(15),
                DateTimeOffset.UtcNow.AddHours(1)), TestContext.Current.CancellationToken);
        var client = host.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Add("Cookie", "__Host-PF.Session=" + sessionId);
        if (includeAntiforgery)
        {
            var token = await client.GetFromJsonAsync<AntiforgeryToken>("/api/auth/antiforgery", TestContext.Current.CancellationToken);
            client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", token!.RequestToken);
        }
        return client;
    }

    private static object RequestBody(Guid categoryId, Guid subcategoryId, decimal amount) => new
    {
        startDate = new DateOnly(2026, 11, 1),
        endDate = new DateOnly(2026, 11, 30),
        categories = new[]
        {
            new { categoryId, subcategories = new[] { new { subcategoryId, allocationAmount = amount } } }
        }
    };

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

    private sealed record AntiforgeryToken(string RequestToken);
}
