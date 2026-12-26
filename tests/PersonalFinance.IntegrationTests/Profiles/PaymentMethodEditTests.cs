using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using PersonalFinance.Contracts.Profiles;
using PersonalFinance.Infrastructure.Accounts;
using PersonalFinance.Infrastructure.Persistence;
using PersonalFinance.Infrastructure.Persistence.Profiles;
using PersonalFinance.Tests.Support;
using Xunit;

namespace PersonalFinance.IntegrationTests.Profiles;

public sealed class PaymentMethodEditTests
{
    private const string Original = "4111111111111111";
    private const string Corrected = "5555555555554444";
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Replacement_keeps_identity_and_retirement_and_updates_mask_reveal_and_matching()
    {
        await using var host = SaveCardTests.NewHost();
        var (client, profile, _) = await SaveCardTests.Setup(host, "editor");
        using var writer = client;
        var saved = await SaveAsync(writer, profile, Original);
        var retiredAt = new DateTimeOffset(2026, 11, 15, 18, 0, 0, TimeSpan.Zero);
        await host.WithDatabaseAsync(db => db.PaymentMethods.Where(row => row.Id == saved.Id)
            .ExecuteUpdateAsync(update => update.SetProperty(row => row.RetiredAt, retiredAt), Token));
        var before = await ReadRowAsync(host, saved.Id);

        using var response = await EditAsync(writer, profile, saved.Id, Convert.ToBase64String(before.Version), "5555-5555 5555 4444", "  Updated  ");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        var body = await response.Content.ReadAsStringAsync(Token);
        Assert.DoesNotContain(Corrected, body);
        Assert.DoesNotContain("fingerprint", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("cipher", body, StringComparison.OrdinalIgnoreCase);
        var edited = (await response.Content.ReadFromJsonAsync<ProfilePaymentMethodDetailsResponse>(Token))!;
        Assert.Equal((saved.Id, "credit_card", "•••• 4444", true, "Updated"), (edited.Id, edited.Kind, edited.MaskedIdentifier, edited.IsRetired, edited.Nickname));

        var after = await ReadRowAsync(host, saved.Id);
        Assert.Equal((before.Id, before.ProfileId, before.Kind, before.RetiredAt), (after.Id, after.ProfileId, after.Kind, after.RetiredAt));
        Assert.NotEqual(before.Version, after.Version);
        Assert.NotEqual(before.ProtectedNumber, after.ProtectedNumber);
        Assert.NotEqual(before.NumberFingerprint, after.NumberFingerprint);
        Assert.DoesNotContain(Corrected, after.ProtectedNumber!);
        using var reveal = await writer.PostAsync($"{Route(profile)}/{saved.Id}/reveal", null, Token);
        Assert.Equal(Corrected, (await reveal.Content.ReadFromJsonAsync<RevealedCardResponse>(Token))!.Number);
        Assert.NotEqual(saved.Id, (await SaveAsync(writer, profile, Original)).Id);
        using var restore = await writer.PostAsJsonAsync(Route(profile), new { Number = Corrected }, Token);
        Assert.Equal(HttpStatusCode.OK, restore.StatusCode);
        var restored = (await restore.Content.ReadFromJsonAsync<ProfilePaymentMethodDetailsResponse>(Token))!;
        Assert.Equal(edited with { IsRetired = false, Version = restored.Version }, restored);
        Assert.NotEqual(edited.Version, restored.Version);
        using var duplicate = await writer.PostAsJsonAsync(Route(profile), new { Number = Corrected }, Token);
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
    }

    [Fact]
    public async Task Cash_and_cards_can_be_renamed_and_cleared_and_accepting_same_number_advances_version()
    {
        await using var host = SaveCardTests.NewHost();
        var (client, profile, _) = await SaveCardTests.Setup(host);
        using var writer = client;
        var saved = await SaveAsync(writer, profile, Original);
        var initial = await ReadRowAsync(host, saved.Id);
        var cash = await host.WithDatabaseAsync(db => db.PaymentMethods.SingleAsync(row => row.ProfileId == profile && row.Kind == "cash", Token));
        using var cashRename = await EditAsync(writer, profile, cash.Id, Convert.ToBase64String(cash.Version), null, "  Shared ");
        Assert.Equal(HttpStatusCode.OK, cashRename.StatusCode);
        var renamedCash = (await cashRename.Content.ReadFromJsonAsync<ProfilePaymentMethodDetailsResponse>(Token))!;
        Assert.Equal((cash.Id, "cash", "Shared"), (renamedCash.Id, renamedCash.Kind, renamedCash.Nickname));
        using var cashNumber = await EditAsync(writer, profile, cash.Id, renamedCash.Version, Corrected, "Other");
        Assert.Equal(HttpStatusCode.BadRequest, cashNumber.StatusCode);
        Assert.Contains("Number", await cashNumber.Content.ReadAsStringAsync(Token));
        using var clearCash = await EditAsync(writer, profile, cash.Id, renamedCash.Version, null, " ");
        Assert.Equal(HttpStatusCode.OK, clearCash.StatusCode);
        Assert.Null((await ReadRowAsync(host, cash.Id)).Nickname);

        using var rename = await EditAsync(writer, profile, saved.Id, saved.Version, " ", "  Shared  ");
        Assert.Equal(HttpStatusCode.OK, rename.StatusCode);
        var renamed = await ReadRowAsync(host, saved.Id);
        Assert.Equal("Shared", renamed.Nickname);
        Assert.Equal(initial.ProtectedNumber, renamed.ProtectedNumber);
        Assert.Equal(initial.NumberFingerprint, renamed.NumberFingerprint);
        Assert.NotEqual(initial.Version, renamed.Version);
        using var equivalent = await EditAsync(writer, profile, saved.Id, Convert.ToBase64String(renamed.Version), "4111-1111 1111 1111", " ");
        Assert.Equal(HttpStatusCode.OK, equivalent.StatusCode);
        var sameNumber = await ReadRowAsync(host, saved.Id);
        Assert.Equal(renamed.NumberFingerprint, sameNumber.NumberFingerprint);
        Assert.Equal("1111", sameNumber.LastFour);
        Assert.NotEqual(renamed.Version, sameNumber.Version);
        Assert.Null(sameNumber.Nickname);
    }

    [Fact]
    public async Task Stale_and_duplicate_edits_have_distinct_safe_conflicts_and_neither_overwrites()
    {
        await using var host = SaveCardTests.NewHost();
        var (client, profile, _) = await SaveCardTests.Setup(host, "editor");
        using var editor = client;
        var secondEditor = Guid.NewGuid();
        await host.WithDatabaseAsync(async db =>
        {
            db.Users.Add(new AccountIdentityUser { Id = secondEditor, UserName = "second@example.test", Email = "second@example.test", EmailConfirmed = true });
            db.ProfileAccess.Add(new ProfileAccessRecord { ProfileId = profile, AccountId = secondEditor, Role = "editor" });
            await db.SaveChangesAsync(Token);
            return true;
        });
        using var otherEditor = await SaveCardTests.SignInAsync(host, secondEditor);
        var card = await SaveAsync(editor, profile, Original);
        var duplicateCard = await SaveAsync(editor, profile, Corrected);
        await host.WithDatabaseAsync(db => db.PaymentMethods.Where(row => row.Id == duplicateCard.Id)
            .ExecuteUpdateAsync(update => update.SetProperty(row => row.RetiredAt, DateTimeOffset.UtcNow), Token));
        using var duplicate = await EditAsync(editor, profile, card.Id, card.Version, Corrected, "Duplicate");
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        var duplicateBody = await duplicate.Content.ReadAsStringAsync(Token);
        Assert.Contains("Number", duplicateBody);
        Assert.DoesNotContain(Corrected, duplicateBody);
        Assert.Equal(card.Version, Convert.ToBase64String((await ReadRowAsync(host, card.Id)).Version));

        var results = await Task.WhenAll(EditAsync(editor, profile, card.Id, card.Version, null, "First edit"),
            EditAsync(otherEditor, profile, card.Id, card.Version, null, "Second edit"));
        using var accepted = Assert.Single(results, response => response.StatusCode == HttpStatusCode.OK);
        using var stale = Assert.Single(results, response => response.StatusCode == HttpStatusCode.Conflict);
        Assert.Contains("stale_payment_method", await stale.Content.ReadAsStringAsync(Token));
        var winner = (await accepted.Content.ReadFromJsonAsync<ProfilePaymentMethodDetailsResponse>(Token))!;
        Assert.Equal(winner.Nickname, (await ReadRowAsync(host, card.Id)).Nickname);
    }

    [Fact]
    public async Task Permission_scope_antiforgery_and_version_are_required_before_editing()
    {
        await using var host = SaveCardTests.NewHost();
        var (client, profile, account) = await SaveCardTests.Setup(host, "editor");
        using var editor = client;
        var card = await SaveAsync(editor, profile, Original);
        using var invalidVersion = await EditAsync(editor, profile, card.Id, null, null, "Missing version");
        Assert.Equal(HttpStatusCode.BadRequest, invalidVersion.StatusCode);
        Assert.Contains("Version", await invalidVersion.Content.ReadAsStringAsync(Token));
        using var weakVersion = await EditAsync(editor, profile, card.Id, "W/\"" + card.Version + "\"", null, "Weak version", rawVersion: true);
        Assert.Equal(HttpStatusCode.BadRequest, weakVersion.StatusCode);
        var otherProfile = Guid.NewGuid();
        await host.WithDatabaseAsync(async db =>
        {
            db.BudgetProfiles.Add(new BudgetProfileRecord { Id = otherProfile, OwnerAccountId = account, Name = "Other profile", MainCurrencyCode = "GBP" });
            await db.SaveChangesAsync(Token);
            return true;
        });
        using var wrongProfile = await EditAsync(editor, otherProfile, card.Id, card.Version, "bad", null);
        using var missing = await EditAsync(editor, profile, Guid.NewGuid(), card.Version, "bad", null);
        Assert.Equal(HttpStatusCode.NotFound, wrongProfile.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        using var anonymous = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost:7207") });
        using var unauthenticated = await EditAsync(anonymous, profile, card.Id, card.Version, null, null);
        Assert.Equal(HttpStatusCode.Unauthorized, unauthenticated.StatusCode);
        using (var noProof = await SaveCardTests.SignInAsync(host, account))
        {
            noProof.DefaultRequestHeaders.Remove("X-CSRF-TOKEN");
            using var rejected = await EditAsync(noProof, profile, card.Id, card.Version, null, null);
            Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
        }
        await host.WithDatabaseAsync(db => db.ProfileAccess.Where(row => row.ProfileId == profile)
            .ExecuteUpdateAsync(update => update.SetProperty(row => row.Role, "view_only"), Token));
        using var viewer = await EditAsync(editor, profile, card.Id, null, "bad", null);
        Assert.Equal(HttpStatusCode.Forbidden, viewer.StatusCode);
        await host.WithDatabaseAsync(db => db.ProfileAccess.Where(row => row.ProfileId == profile).ExecuteDeleteAsync(Token));
        using var removed = await EditAsync(editor, profile, card.Id, card.Version, "bad", null);
        Assert.Equal(HttpStatusCode.NotFound, removed.StatusCode);
        Assert.Equal(card.Version, Convert.ToBase64String((await ReadRowAsync(host, card.Id)).Version));
    }

    [Fact]
    public async Task Concurrent_replacements_enforce_provider_uniqueness()
    {
        await using var host = SaveCardTests.NewHost();
        var (client, profile, _) = await SaveCardTests.Setup(host);
        using var writer = client;
        var first = await SaveAsync(writer, profile, Original);
        var second = await SaveAsync(writer, profile, "000000000000");
        var responses = await Task.WhenAll(EditAsync(writer, profile, first.Id, first.Version, Corrected, "First"),
            EditAsync(writer, profile, second.Id, second.Version, Corrected, "Second"));
        using var accepted = Assert.Single(responses, response => response.StatusCode == HttpStatusCode.OK);
        using var conflict = Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Conflict);
        var winner = (await accepted.Content.ReadFromJsonAsync<ProfilePaymentMethodDetailsResponse>(Token))!;
        var loser = winner.Id == first.Id ? second : first;
        var numberFingerprint = (await ReadRowAsync(host, winner.Id)).NumberFingerprint;
        Assert.Equal(loser.Version, Convert.ToBase64String((await ReadRowAsync(host, loser.Id)).Version));
        await Assert.ThrowsAsync<Microsoft.Data.SqlClient.SqlException>(() => host.WithDatabaseAsync(db => db.PaymentMethods.Where(row => row.Id == loser.Id)
            .ExecuteUpdateAsync(update => update.SetProperty(row => row.NumberFingerprint, numberFingerprint), Token)));
    }

    [Fact]
    public async Task Failure_after_SQL_update_leaves_all_previous_card_details_intact()
    {
        await using var host = new AccountTestHost
        {
            Settings = new() { ["Cards:MatchingKey"] = Convert.ToBase64String(new byte[32]) },
            ConfigureAdditionalServices = services => services.AddDbContext<AccountIdentityDbContext>(options => options.AddInterceptors(new FailAfterUpdate()))
        };
        var (client, profile, _) = await SaveCardTests.Setup(host);
        using var writer = client;
        var card = await SaveAsync(writer, profile, Original);
        var before = await ReadRowAsync(host, card.Id);
        using var edit = await EditAsync(writer, profile, card.Id, card.Version, Corrected, "Rollback");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, edit.StatusCode);
        var after = await ReadRowAsync(host, card.Id);
        Assert.Equal((before.Nickname, before.ProtectedNumber, before.LastFour, before.MatchingKeyId), (after.Nickname, after.ProtectedNumber, after.LastFour, after.MatchingKeyId));
        Assert.Equal(before.NumberFingerprint, after.NumberFingerprint);
        Assert.Equal(before.Version, after.Version);
    }

    private sealed class FailAfterUpdate : SaveChangesInterceptor
    {
        public override ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
        {
            if (eventData.Context!.ChangeTracker.Entries<PaymentMethodRecord>().Any(entry => entry.Entity.Nickname == "Rollback"))
                throw new DbUpdateException("Synthetic failure after SQL update.");
            return ValueTask.FromResult(result);
        }
    }

    private static string Route(Guid profile) => $"/api/budget-profiles/{profile}/payment-methods";

    private static Task<PaymentMethodRecord> ReadRowAsync(AccountTestHost host, Guid id) =>
        host.WithDatabaseAsync(db => db.PaymentMethods.AsNoTracking().SingleAsync(row => row.Id == id, Token));

    private static async Task<ProfilePaymentMethodDetailsResponse> SaveAsync(HttpClient client, Guid profile, string number)
    {
        using var response = await client.PostAsJsonAsync(Route(profile), new { Number = number }, Token);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ProfilePaymentMethodDetailsResponse>(Token))!;
    }

    private static async Task<HttpResponseMessage> EditAsync(HttpClient client, Guid profile, Guid method, string? version, string? number, string? nickname, bool rawVersion = false)
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, $"{Route(profile)}/{method}") { Content = JsonContent.Create(new { Number = number, Nickname = nickname }) };
        if (version is not null) request.Headers.TryAddWithoutValidation("If-Match", rawVersion ? version : $"\"{version}\"");
        return await client.SendAsync(request, Token);
    }
}
