using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using PersonalFinance.Infrastructure.Accounts;
using PersonalFinance.Infrastructure.Persistence.Profiles;
using Xunit;
using static Microsoft.Playwright.Assertions;

namespace PersonalFinance.EndToEndTests;

public sealed class PaymentMethodEditBrowserTests
{
    [Fact]
    public async Task Editor_renames_cash_and_refreshes_a_stale_card_edit_before_explicitly_saving_and_revealing()
    {
        await using var browser = await BrowserSession.StartAsync();
        var profileId = Guid.NewGuid();
        using (var scope = browser.Api.Services.CreateScope())
        {
            var manager = scope.ServiceProvider.GetRequiredService<UserManager<AccountIdentityUser>>();
            var editor = new AccountIdentityUser { UserName = "edit-card@example.test", Email = "edit-card@example.test", EmailConfirmed = true };
            var owner = new AccountIdentityUser { UserName = "edit-card-owner@example.test", Email = "edit-card-owner@example.test", EmailConfirmed = true };
            Assert.True((await manager.CreateAsync(editor, "abcdefghijkl")).Succeeded);
            Assert.True((await manager.CreateAsync(owner, "abcdefghijkl")).Succeeded);
            await browser.Api.WithDatabaseAsync(async db =>
            {
                db.BudgetProfiles.Add(new BudgetProfileRecord { Id = profileId, OwnerAccountId = owner.Id, Name = "Card edit profile", MainCurrencyCode = "GBP" });
                db.ProfileAccess.Add(new ProfileAccessRecord { ProfileId = profileId, AccountId = editor.Id, Role = "editor" });
                db.PaymentMethods.Add(new PaymentMethodRecord { Id = Guid.NewGuid(), ProfileId = profileId, Kind = "cash", Nickname = "Cash" });
                await db.SaveChangesAsync(TestContext.Current.CancellationToken);
                return true;
            });
        }

        var page = browser.Page;
        var destination = $"{browser.ClientUrl}/budget-profiles/{profileId}/payment-methods";
        await page.GotoAsync(destination);
        await page.GetByLabel("Email address", new() { Exact = true }).FillAsync("edit-card@example.test");
        await page.GetByLabel("Password", new() { Exact = true }).FillAsync("abcdefghijkl");
        await page.GetByRole(AriaRole.Button, new() { Name = "Sign in", Exact = true }).ClickAsync();
        await Expect(page).ToHaveURLAsync(destination, new() { Timeout = 15000 });
        var list = page.GetByRole(AriaRole.List, new() { Name = "Profile payment methods" });
        var dialog = page.GetByRole(AriaRole.Dialog);
        await Expect(list.GetByRole(AriaRole.Button, new() { Name = "Edit", Exact = true })).ToBeVisibleAsync();
        await list.GetByRole(AriaRole.Button, new() { Name = "Edit", Exact = true }).ClickAsync();
        var nickname = dialog.GetByLabel("Nickname (optional)", new() { Exact = true });
        var replacement = dialog.GetByLabel("New card number (optional)", new() { Exact = true });
        var save = dialog.GetByRole(AriaRole.Button, new() { Name = "Save changes", Exact = true });
        await Expect(nickname).ToHaveValueAsync("Cash");
        await Expect(replacement).ToHaveCountAsync(0);
        await nickname.FillAsync("Wallet");
        await save.ClickAsync();
        await Expect(list).ToContainTextAsync("Wallet");

        await page.GetByLabel("Card number", new() { Exact = true }).FillAsync("4111111111111111");
        await page.GetByLabel("Nickname (optional)", new() { Exact = true }).FillAsync("Travel");
        await page.GetByRole(AriaRole.Button, new() { Name = "Save card", Exact = true }).ClickAsync();
        var card = list.GetByRole(AriaRole.Listitem).Filter(new() { HasText = "•••• 1111" });
        await card.GetByRole(AriaRole.Button, new() { Name = "Edit", Exact = true }).ClickAsync();
        await Expect(replacement).ToHaveValueAsync("");
        await Expect(replacement).ToHaveAttributeAsync("type", "password");
        await Expect(replacement).ToHaveAttributeAsync("autocomplete", "off");
        await replacement.FillAsync("4111111111111112");
        await save.ClickAsync();
        await Expect(dialog.GetByText("Enter 12–19 digits with a valid card checksum. Spaces and hyphens are allowed.")).ToBeVisibleAsync();

        await replacement.FillAsync("5555-5555 5555 4444");
        await nickname.FillAsync("My draft");
        await browser.Api.WithDatabaseAsync(db => db.PaymentMethods.Where(row => row.ProfileId == profileId && row.Kind == "credit_card")
            .ExecuteUpdateAsync(update => update.SetProperty(row => row.Nickname, "Concurrent edit"), TestContext.Current.CancellationToken));
        var writes = 0;
        await page.RouteAsync($"**/api/budget-profiles/{profileId}/payment-methods/*", async route =>
        {
            if (route.Request.Method == "PUT") Interlocked.Increment(ref writes);
            await route.ContinueAsync();
        });
        await save.ClickAsync();
        var refresh = dialog.GetByRole(AriaRole.Button, new() { Name = "Refresh payment methods", Exact = true });
        await Expect(refresh).ToBeVisibleAsync();
        await Expect(save).ToBeDisabledAsync();
        await refresh.ClickAsync();
        await Expect(dialog.GetByText("Saved details: Concurrent edit •••• 1111")).ToBeVisibleAsync();
        await Expect(nickname).ToHaveValueAsync("My draft");
        await Expect(replacement).ToHaveValueAsync("5555-5555 5555 4444");
        Assert.Equal(1, writes);
        await save.ClickAsync();
        await Expect(dialog).ToHaveCountAsync(0);
        await Expect(list).ToContainTextAsync("My draft •••• 4444");
        Assert.Equal(2, writes);
        await Expect(card).ToHaveCountAsync(0);
        await list.GetByRole(AriaRole.Button, new() { Name = "Reveal card", Exact = true }).ClickAsync();
        await Expect(dialog.GetByLabel("Revealed card number")).ToHaveTextAsync("5555555555554444");
        await dialog.GetByRole(AriaRole.Button, new() { Name = "Close", Exact = true }).ClickAsync();
        await Expect(page.GetByText("5555555555554444", new() { Exact = true })).ToHaveCountAsync(0);
        await page.ReloadAsync();
        await Expect(list).ToContainTextAsync("My draft •••• 4444");
        Assert.Empty(browser.PageErrors);
    }
}
