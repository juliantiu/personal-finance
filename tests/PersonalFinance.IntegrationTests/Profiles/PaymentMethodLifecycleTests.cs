using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using PersonalFinance.Contracts.Profiles;
using PersonalFinance.Infrastructure.Persistence;
using PersonalFinance.Infrastructure.Persistence.Profiles;
using PersonalFinance.Tests.Support;
using Xunit;

namespace PersonalFinance.IntegrationTests.Profiles;

public sealed class PaymentMethodLifecycleTests
{
    private const string Number = "4111111111111111";
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("owner")]
    [InlineData("editor")]
    public async Task Retirement_keeps_protected_details_and_reveal_and_rejects_old_versions(string role)
    {
        await using var host = SaveCardTests.NewHost();
        var (client, profile, account) = await SaveCardTests.Setup(host, role);
        using var writer = client;
        var saved = await SaveAsync(writer, profile);
        var before = await ReadAsync(host, saved.Id);
        var started = DateTimeOffset.UtcNow;

        using var response = await RetireAsync(writer, profile, saved.Id, saved.Version);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        var retired = (await response.Content.ReadFromJsonAsync<ProfilePaymentMethodDetailsResponse>(Token))!;
        Assert.True(retired.IsRetired);
        Assert.Equal(saved with { IsRetired = true, Version = retired.Version }, retired);
        Assert.NotEqual(saved.Version, retired.Version);
        var after = await ReadAsync(host, saved.Id);
        Assert.NotNull(after.RetiredAt);
        Assert.Equal(TimeSpan.Zero, after.RetiredAt.Value.Offset);
        Assert.InRange(after.RetiredAt.Value, started, DateTimeOffset.UtcNow);
        AssertProtectedDetails(before, after);
        using var revealed = await writer.PostAsync($"{Route(profile)}/{saved.Id}/reveal", null, Token);
        Assert.Equal(Number, (await revealed.Content.ReadFromJsonAsync<RevealedCardResponse>(Token))!.Number);
        using var stale = await RetireAsync(writer, profile, saved.Id, saved.Version);
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        Assert.Contains("stale_payment_method", await stale.Content.ReadAsStringAsync(Token));
        using var again = await RetireAsync(writer, profile, saved.Id, retired.Version);
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Equal(after.Version, (await ReadAsync(host, saved.Id)).Version);

        if (role == "editor")
        {
            await host.WithDatabaseAsync(db => db.ProfileAccess.Where(row => row.ProfileId == profile && row.AccountId == account)
                .ExecuteUpdateAsync(update => update.SetProperty(row => row.Role, "view_only"), Token));
            using var list = await writer.GetAsync(Route(profile), Token);
            var raw = await list.Content.ReadAsStringAsync(Token);
            Assert.DoesNotContain(Number, raw);
            var methods = (await list.Content.ReadFromJsonAsync<ProfilePaymentMethodsResponse>(Token))!;
            Assert.Equal(retired, Assert.Single(methods.Methods, method => method.IsRetired));
            using var forbidden = await writer.PostAsync($"{Route(profile)}/{saved.Id}/reveal", null, Token);
            Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        }
    }

    [Fact]
    public async Task Retirement_requires_scope_writer_antiforgery_and_version_and_protects_cash()
    {
        await using var host = SaveCardTests.NewHost();
        var (client, profile, account) = await SaveCardTests.Setup(host, "editor");
        using var writer = client;
        var saved = await SaveAsync(writer, profile);
        var cash = await host.WithDatabaseAsync(db => db.PaymentMethods.SingleAsync(row => row.ProfileId == profile && row.Kind == "cash", Token));
        using var wrongProfile = await RetireAsync(writer, Guid.NewGuid(), saved.Id, saved.Version);
        using var missing = await RetireAsync(writer, profile, Guid.NewGuid(), saved.Version);
        using var noVersion = await RetireAsync(writer, profile, saved.Id, null);
        using var cashResponse = await RetireAsync(writer, profile, cash.Id, Convert.ToBase64String(cash.Version));
        Assert.Equal(HttpStatusCode.NotFound, wrongProfile.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, noVersion.StatusCode);
        Assert.Contains("Version", await noVersion.Content.ReadAsStringAsync(Token));
        Assert.Equal(HttpStatusCode.BadRequest, cashResponse.StatusCode);
        using (var noProof = await SaveCardTests.SignInAsync(host, account))
        {
            noProof.DefaultRequestHeaders.Remove("X-CSRF-TOKEN");
            using var rejected = await RetireAsync(noProof, profile, saved.Id, saved.Version);
            Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
        }
        await host.WithDatabaseAsync(db => db.ProfileAccess.Where(row => row.ProfileId == profile)
            .ExecuteUpdateAsync(update => update.SetProperty(row => row.Role, "view_only"), Token));
        using var viewer = await RetireAsync(writer, profile, saved.Id, null);
        Assert.Equal(HttpStatusCode.Forbidden, viewer.StatusCode);
        await host.WithDatabaseAsync(db => db.ProfileAccess.Where(row => row.ProfileId == profile).ExecuteDeleteAsync(Token));
        using var revoked = await RetireAsync(writer, profile, saved.Id, saved.Version);
        Assert.Equal(HttpStatusCode.NotFound, revoked.StatusCode);
        Assert.Equal(saved.Version, Convert.ToBase64String((await ReadAsync(host, saved.Id)).Version));
        Assert.Equal(cash.Version, (await ReadAsync(host, cash.Id)).Version);
    }

    [Fact]
    public async Task Retirement_and_edit_from_one_version_have_one_winner()
    {
        await using var host = SaveCardTests.NewHost();
        var (client, profile, _) = await SaveCardTests.Setup(host);
        using var writer = client;
        var saved = await SaveAsync(writer, profile);
        var results = await Task.WhenAll(RetireAsync(writer, profile, saved.Id, saved.Version), EditAsync(writer, profile, saved));
        using var accepted = Assert.Single(results, response => response.StatusCode == HttpStatusCode.OK);
        using var stale = Assert.Single(results, response => response.StatusCode == HttpStatusCode.Conflict);
        Assert.Contains("stale_payment_method", await stale.Content.ReadAsStringAsync(Token));
        var updated = (await accepted.Content.ReadFromJsonAsync<ProfilePaymentMethodDetailsResponse>(Token))!;
        var stored = await ReadAsync(host, saved.Id);
        Assert.Equal((updated.Nickname, updated.IsRetired), (stored.Nickname, stored.RetiredAt is not null));
    }

    [Theory]
    [InlineData(null, "Original")]
    [InlineData("   ", "Original")]
    [InlineData("  Restored name  ", "Restored name")]
    public async Task Restoration_reuses_identity_and_original_protection_and_applies_optional_nickname(string? nickname, string expected)
    {
        await using var host = SaveCardTests.NewHost();
        var (client, profile, _) = await SaveCardTests.Setup(host);
        using var writer = client;
        var saved = await SaveAsync(writer, profile);
        await SeedRetirementAsync(host, saved.Id);
        var before = await ReadAsync(host, saved.Id);

        using var restore = await writer.PostAsJsonAsync(Route(profile), new { Number = "4111-1111 1111 1111", Nickname = nickname }, Token);
        Assert.Equal(HttpStatusCode.OK, restore.StatusCode);
        Assert.True(restore.Headers.CacheControl?.NoStore);
        var restored = (await restore.Content.ReadFromJsonAsync<ProfilePaymentMethodDetailsResponse>(Token))!;
        Assert.Equal((saved.Id, saved.MaskedIdentifier, expected, false), (restored.Id, restored.MaskedIdentifier, restored.Nickname, restored.IsRetired));
        Assert.NotEqual(Convert.ToBase64String(before.Version), restored.Version);
        var after = await ReadAsync(host, saved.Id);
        Assert.Null(after.RetiredAt);
        AssertProtectedDetails(before, after);
        Assert.Equal(expected, after.Nickname);
        using var stale = await RetireAsync(writer, profile, saved.Id, Convert.ToBase64String(before.Version));
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        using var duplicate = await writer.PostAsJsonAsync(Route(profile), new { Number, Nickname = "Do not apply" }, Token);
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        Assert.Contains("Number", await duplicate.Content.ReadAsStringAsync(Token));
        Assert.Equal(expected, (await ReadAsync(host, saved.Id)).Nickname);
        Assert.Equal(1, await host.WithDatabaseAsync(db => db.PaymentMethods.CountAsync(row => row.ProfileId == profile && row.Kind == "credit_card", Token)));
    }

    [Fact]
    public async Task Competing_restorations_commit_one_nickname_and_one_original_identity()
    {
        await using var host = SaveCardTests.NewHost();
        var (client, profile, _) = await SaveCardTests.Setup(host, "editor");
        using var writer = client;
        var saved = await SaveAsync(writer, profile);
        await SeedRetirementAsync(host, saved.Id);
        var results = await Task.WhenAll(
            writer.PostAsJsonAsync(Route(profile), new { Number, Nickname = "First" }, Token),
            writer.PostAsJsonAsync(Route(profile), new { Number, Nickname = "Second" }, Token));
        using var accepted = Assert.Single(results, response => response.StatusCode == HttpStatusCode.OK);
        using var conflict = Assert.Single(results, response => response.StatusCode == HttpStatusCode.Conflict);
        var winner = (await accepted.Content.ReadFromJsonAsync<ProfilePaymentMethodDetailsResponse>(Token))!;
        Assert.Equal(saved.Id, winner.Id);
        var row = await ReadAsync(host, saved.Id);
        Assert.Equal(winner.Nickname, row.Nickname);
        Assert.Equal(winner.Version, Convert.ToBase64String(row.Version));
    }

    [Fact]
    public async Task Restoration_conflicts_if_an_edit_changes_the_observed_retired_card_before_the_write()
    {
        var gate = new PauseBeforeCardWrite();
        await using var host = new AccountTestHost
        {
            Settings = new() { ["Cards:MatchingKey"] = Convert.ToBase64String(new byte[32]) },
            ConfigureAdditionalServices = services => services.AddDbContext<AccountIdentityDbContext>(options => options.AddInterceptors(gate))
        };
        var (client, profile, _) = await SaveCardTests.Setup(host);
        using var writer = client;
        var saved = await SaveAsync(writer, profile);
        await SeedRetirementAsync(host, saved.Id);
        var observed = await ReadAsync(host, saved.Id);
        gate.Enabled = true;
        var pending = writer.PostAsJsonAsync(Route(profile), new { Number, Nickname = "Restore draft" }, Token);
        try
        {
            await gate.Reached.Task.WaitAsync(TimeSpan.FromSeconds(15), Token);
            using var edit = await WriteAsync(writer, HttpMethod.Put, profile, saved.Id, Convert.ToBase64String(observed.Version),
                JsonContent.Create(new { Number = "5555555555554444", Nickname = "Edit won" }));
            Assert.Equal(HttpStatusCode.OK, edit.StatusCode);
        }
        finally
        {
            gate.Continue.TrySetResult();
        }

        using var response = await pending;
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Contains("stale_payment_method", await response.Content.ReadAsStringAsync(Token));
        var current = await ReadAsync(host, saved.Id);
        Assert.Equal((observed.RetiredAt, "Edit won", "4444"), (current.RetiredAt, current.Nickname, current.LastFour));
        Assert.Equal(1, await host.WithDatabaseAsync(db => db.PaymentMethods.CountAsync(row => row.ProfileId == profile && row.Kind == "credit_card", Token)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Failure_after_lifecycle_update_rolls_back_timestamp_version_and_nickname(bool restore)
    {
        var injector = new FailAfterUpdate();
        await using var host = new AccountTestHost
        {
            Settings = new() { ["Cards:MatchingKey"] = Convert.ToBase64String(new byte[32]) },
            ConfigureAdditionalServices = services => services.AddDbContext<AccountIdentityDbContext>(options => options.AddInterceptors(injector))
        };
        var (client, profile, _) = await SaveCardTests.Setup(host);
        using var writer = client;
        var saved = await SaveAsync(writer, profile);
        if (restore) await SeedRetirementAsync(host, saved.Id);
        var before = await ReadAsync(host, saved.Id);
        injector.Enabled = true;
        using var response = restore
            ? await writer.PostAsJsonAsync(Route(profile), new { Number, Nickname = "Rollback" }, Token)
            : await RetireAsync(writer, profile, saved.Id, saved.Version);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal(1, injector.Failures);
        var after = await ReadAsync(host, saved.Id);
        Assert.Equal((before.RetiredAt, before.Nickname), (after.RetiredAt, after.Nickname));
        Assert.Equal(before.Version, after.Version);
        AssertProtectedDetails(before, after);
    }

    private sealed class FailAfterUpdate : SaveChangesInterceptor
    {
        public bool Enabled { get; set; }
        public int Failures { get; private set; }

        public override ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
        {
            if (Enabled && eventData.Context!.ChangeTracker.Entries<PaymentMethodRecord>().Any(entry => entry.Entity.Kind == "credit_card"))
            {
                Failures++;
                throw new DbUpdateException("Synthetic failure after lifecycle update.");
            }
            return ValueTask.FromResult(result);
        }
    }

    private sealed class PauseBeforeCardWrite : DbCommandInterceptor
    {
        public bool Enabled { get; set; }
        public TaskCompletionSource Reached { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Continue { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override async ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command, CommandEventData eventData,
            InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (Enabled && command.CommandText.Contains("sp_getapplock", StringComparison.Ordinal) && Reached.TrySetResult())
                await Continue.Task.WaitAsync(cancellationToken);
            return result;
        }
    }

    private static void AssertProtectedDetails(PaymentMethodRecord before, PaymentMethodRecord after)
    {
        Assert.Equal((before.Id, before.ProfileId, before.Kind, before.ProtectedNumber, before.MatchingKeyId, before.LastFour),
            (after.Id, after.ProfileId, after.Kind, after.ProtectedNumber, after.MatchingKeyId, after.LastFour));
        Assert.Equal(before.NumberFingerprint, after.NumberFingerprint);
    }

    private static string Route(Guid profile) => $"/api/budget-profiles/{profile}/payment-methods";

    private static Task<PaymentMethodRecord> ReadAsync(AccountTestHost host, Guid id) =>
        host.WithDatabaseAsync(db => db.PaymentMethods.AsNoTracking().SingleAsync(row => row.Id == id, Token));

    private static Task<int> SeedRetirementAsync(AccountTestHost host, Guid id) =>
        host.WithDatabaseAsync(db => db.PaymentMethods.Where(row => row.Id == id)
            .ExecuteUpdateAsync(update => update.SetProperty(row => row.RetiredAt, DateTimeOffset.UtcNow), Token));

    private static async Task<ProfilePaymentMethodDetailsResponse> SaveAsync(HttpClient client, Guid profile)
    {
        using var response = await client.PostAsJsonAsync(Route(profile), new { Number, Nickname = "Original" }, Token);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ProfilePaymentMethodDetailsResponse>(Token))!;
    }

    private static Task<HttpResponseMessage> RetireAsync(HttpClient client, Guid profile, Guid id, string? version) =>
        WriteAsync(client, HttpMethod.Delete, profile, id, version);

    private static Task<HttpResponseMessage> EditAsync(HttpClient client, Guid profile, ProfilePaymentMethodDetailsResponse card) =>
        WriteAsync(client, HttpMethod.Put, profile, card.Id, card.Version, JsonContent.Create(new { Nickname = "Edited" }));

    private static async Task<HttpResponseMessage> WriteAsync(HttpClient client, HttpMethod verb, Guid profile, Guid id, string? version, HttpContent? content = null)
    {
        using var request = new HttpRequestMessage(verb, $"{Route(profile)}/{id}") { Content = content };
        if (version is not null) request.Headers.TryAddWithoutValidation("If-Match", $"\"{version}\"");
        return await client.SendAsync(request, Token);
    }
}
