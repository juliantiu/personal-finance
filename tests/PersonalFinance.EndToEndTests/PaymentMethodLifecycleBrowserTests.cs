using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using PersonalFinance.Infrastructure.Accounts;
using PersonalFinance.Infrastructure.Persistence.Profiles;
using Xunit;
using static Microsoft.Playwright.Assertions;

namespace PersonalFinance.EndToEndTests;

public sealed class PaymentMethodLifecycleBrowserTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Writer_corrects_and_restores_the_original_card_after_a_lost_retirement_response(bool isOwner)
    {
        await using var browser = await BrowserSession.StartAsync();
        var profileId = Guid.NewGuid();
        var token = TestContext.Current.CancellationToken;
        using (var scope = browser.Api.Services.CreateScope())
        {
            var manager = scope.ServiceProvider.GetRequiredService<UserManager<AccountIdentityUser>>();
            var editor = new AccountIdentityUser { UserName = "lifecycle@example.test", Email = "lifecycle@example.test", EmailConfirmed = true };
            var owner = new AccountIdentityUser { UserName = "lifecycle-owner@example.test", Email = "lifecycle-owner@example.test", EmailConfirmed = true };
            Assert.True((await manager.CreateAsync(editor, "abcdefghijkl")).Succeeded);
            Assert.True((await manager.CreateAsync(owner, "abcdefghijkl")).Succeeded);
            await browser.Api.WithDatabaseAsync(async db =>
            {
                db.BudgetProfiles.Add(new BudgetProfileRecord { Id = profileId, OwnerAccountId = isOwner ? editor.Id : owner.Id, Name = "Card lifecycle profile", MainCurrencyCode = "GBP" });
                if (!isOwner)
                    db.ProfileAccess.Add(new ProfileAccessRecord { ProfileId = profileId, AccountId = editor.Id, Role = "editor" });
                db.PaymentMethods.Add(new PaymentMethodRecord { Id = Guid.NewGuid(), ProfileId = profileId, Kind = "cash", Nickname = "Cash" });
                await db.SaveChangesAsync(token);
                return true;
            });
        }

        var page = browser.Page;
        var destination = $"{browser.ClientUrl}/budget-profiles/{profileId}/payment-methods";
        await page.GotoAsync(destination);
        await page.GetByLabel("Email address", new() { Exact = true }).FillAsync("lifecycle@example.test");
        await page.GetByLabel("Password", new() { Exact = true }).FillAsync("abcdefghijkl");
        await page.GetByRole(AriaRole.Button, new() { Name = "Sign in", Exact = true }).ClickAsync();
        await Expect(page).ToHaveURLAsync(destination, new() { Timeout = 15000 });

        var active = page.GetByRole(AriaRole.List, new() { Name = "Profile payment methods" });
        var history = page.GetByRole(AriaRole.List, new() { Name = "Retired cards" });
        var number = page.GetByLabel("Card number", new() { Exact = true });
        var save = page.GetByRole(AriaRole.Button, new() { Name = "Save card", Exact = true });
        var confirm = page.GetByRole(AriaRole.Region, new() { Name = "Confirm card retirement" });
        await number.FillAsync("4111111111111111");
        await page.GetByLabel("Nickname (optional)", new() { Exact = true }).FillAsync("Travel");
        await save.ClickAsync();
        await Expect(active).ToContainTextAsync("Travel •••• 1111");
        Task<PaymentMethodRecord> ReadCardAsync() => browser.Api.WithDatabaseAsync(db =>
            db.PaymentMethods.SingleAsync(row => row.ProfileId == profileId && row.Kind == "credit_card", token));
        var saved = await ReadCardAsync();
        var dialog = page.GetByRole(AriaRole.Dialog);
        var disclosed = dialog.GetByLabel("Revealed card number");
        await page.ReloadAsync();
        await Expect(active).ToContainTextAsync("Travel •••• 1111");
        await Expect(number).ToHaveValueAsync("");
        await Expect(page.GetByText("4111111111111111", new() { Exact = true })).ToHaveCountAsync(0);

        var savedRow = active.GetByRole(AriaRole.Listitem).Filter(new() { HasText = "Travel •••• 1111" });
        await savedRow.GetByRole(AriaRole.Button, new() { Name = "Reveal card", Exact = true }).ClickAsync();
        await Expect(disclosed).ToHaveTextAsync("4111111111111111");
        await dialog.GetByRole(AriaRole.Button, new() { Name = "Hide number", Exact = true }).ClickAsync();
        await Expect(disclosed).ToHaveCountAsync(0);
        await dialog.GetByRole(AriaRole.Button, new() { Name = "Close", Exact = true }).ClickAsync();

        await savedRow.GetByRole(AriaRole.Button, new() { Name = "Edit", Exact = true }).ClickAsync();
        await dialog.GetByLabel("New card number (optional)", new() { Exact = true }).FillAsync("5555-5555 5555 4444");
        await dialog.GetByRole(AriaRole.Button, new() { Name = "Save changes", Exact = true }).ClickAsync();
        var correctedRow = active.GetByRole(AriaRole.Listitem).Filter(new() { HasText = "Travel •••• 4444" });
        await Expect(correctedRow).ToBeVisibleAsync();
        await Expect(savedRow).ToHaveCountAsync(0);
        var corrected = await ReadCardAsync();
        Assert.Equal(saved.Id, corrected.Id);
        Assert.NotEqual(saved.Version, corrected.Version);
        await correctedRow.GetByRole(AriaRole.Button, new() { Name = "Reveal card", Exact = true }).ClickAsync();
        await Expect(disclosed).ToHaveTextAsync("5555555555554444");
        await dialog.GetByRole(AriaRole.Button, new() { Name = "Close", Exact = true }).ClickAsync();
        await Expect(page.GetByText("5555555555554444", new() { Exact = true })).ToHaveCountAsync(0);

        await number.FillAsync("5555555555554444");
        await save.ClickAsync();
        var duplicate = page.GetByText("This card is already saved in this profile.", new() { Exact = true });
        await Expect(duplicate).ToBeVisibleAsync();
        await number.ClearAsync();

        var writes = 0;
        await page.RouteAsync($"**/api/budget-profiles/{profileId}/payment-methods/{corrected.Id}", async route =>
        {
            if (route.Request.Method == "DELETE")
            {
                Interlocked.Increment(ref writes);
                await using var accepted = await route.FetchAsync();
                Assert.Equal(200, accepted.Status);
                await route.AbortAsync();
            }
            else await route.ContinueAsync();
        });
        await correctedRow.GetByRole(AriaRole.Button, new() { Name = "Retire card", Exact = true }).ClickAsync();
        await confirm.GetByRole(AriaRole.Button, new() { Name = "Confirm retirement" }).ClickAsync();
        await Expect(confirm).ToContainTextAsync("couldn't confirm");
        await Expect(confirm.GetByRole(AriaRole.Button, new() { Name = "Confirm retirement" })).ToHaveCountAsync(0);
        await confirm.GetByRole(AriaRole.Button, new() { Name = "Refresh payment methods" }).ClickAsync();
        await Expect(history).ToContainTextAsync("Travel •••• 4444");
        await Expect(active).Not.ToContainTextAsync("4444");
        Assert.Equal(1, writes);
        var retired = await ReadCardAsync();
        Assert.NotNull(retired.RetiredAt);
        Assert.NotEqual(corrected.Version, retired.Version);

        await page.GetByRole(AriaRole.Link, new() { Name = "Back to profile" }).ClickAsync();
        await Expect(active).ToContainTextAsync("Cash");
        await Expect(active).Not.ToContainTextAsync("4444");
        await page.GetByRole(AriaRole.Link, new() { Name = "Review payment methods" }).ClickAsync();
        await history.GetByRole(AriaRole.Button, new() { Name = "Reveal card" }).ClickAsync();
        await Expect(disclosed).ToHaveTextAsync("5555555555554444");
        await dialog.GetByRole(AriaRole.Button, new() { Name = "Close" }).ClickAsync();

        await number.FillAsync("5555-5555 5555 4444");
        await save.ClickAsync();
        await Expect(page.GetByText("Card restored.", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(correctedRow).ToBeVisibleAsync();
        await Expect(history).ToHaveCountAsync(0);
        var restored = await ReadCardAsync();
        Assert.Equal(saved.Id, restored.Id);
        Assert.Equal(corrected.ProtectedNumber, restored.ProtectedNumber);
        Assert.NotEqual(retired.Version, restored.Version);
        Assert.Null(restored.RetiredAt);
        await number.FillAsync("5555555555554444");
        await save.ClickAsync();
        await Expect(duplicate).ToBeVisibleAsync();

        await correctedRow.GetByRole(AriaRole.Button, new() { Name = "Reveal card", Exact = true }).ClickAsync();
        await Expect(disclosed).ToHaveTextAsync("5555555555554444");
        await browser.Api.WithDatabaseAsync(db => db.BffSessions.ExecuteUpdateAsync(
            update => update.SetProperty(session => session.ExpiresAt, DateTimeOffset.UtcNow.AddMinutes(-1)), token));
        await dialog.GetByRole(AriaRole.Button, new() { Name = "Hide number", Exact = true }).ClickAsync();
        await dialog.GetByRole(AriaRole.Button, new() { Name = "Reveal number", Exact = true }).ClickAsync();
        await Expect(page).ToHaveURLAsync(browser.ClientUrl + "/login?returnUrl=" +
            Uri.EscapeDataString($"/budget-profiles/{profileId}/payment-methods"));
        await Expect(disclosed).ToHaveCountAsync(0);
        await Expect(active).ToHaveCountAsync(0);
        await Expect(page.GetByText("5555555555554444", new() { Exact = true })).ToHaveCountAsync(0);
        Assert.Empty(browser.PageErrors);
    }
}
