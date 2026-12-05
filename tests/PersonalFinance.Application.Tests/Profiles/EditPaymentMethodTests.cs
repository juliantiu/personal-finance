using PersonalFinance.Application.Common;
using PersonalFinance.Application.Profiles;
using PersonalFinance.Domain.Profiles;
using Xunit;

namespace PersonalFinance.Application.Tests.Profiles;

public sealed class EditPaymentMethodTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private readonly Guid _account = Guid.NewGuid();
    private readonly Guid _profile = Guid.NewGuid();
    private readonly Guid _method = Guid.NewGuid();
    private readonly byte[] _version = [0, 0, 0, 0, 0, 0, 0, 1];

    [Theory]
    [InlineData(PaymentMethodEditStatus.NotFound)]
    [InlineData(PaymentMethodEditStatus.Forbidden)]
    public async Task Denied_lookup_precedes_field_validation_and_protection(PaymentMethodEditStatus denial)
    {
        var store = new Store { Lookup = new(denial) };
        var protection = new Protection();
        var result = await Handler(store, protection).Handle(new(_profile, _method, null, "invalid", null), Token);
        Assert.Equal(denial, result.Status);
        Assert.Null(store.Write);
        Assert.Null(protection.ProtectionTarget);
    }

    [Theory]
    [InlineData(PaymentMethodKind.Cash, null, false)]
    [InlineData(PaymentMethodKind.CreditCard, "  ", false)]
    [InlineData(PaymentMethodKind.CreditCard, "5555-5555 5555 4444", true)]
    public async Task Edit_carries_the_expected_version_and_protects_only_a_supplied_replacement(PaymentMethodKind kind, string? number, bool replacement)
    {
        var store = new Store { Lookup = new(PaymentMethodEditStatus.Ready, kind) };
        var protection = new Protection();
        var result = await Handler(store, protection).Handle(new(_profile, _method, _version, number, "  Travel  "), Token);
        Assert.Equal(PaymentMethodEditStatus.Edited, result.Status);
        Assert.Equal((_account, _profile, _method), store.Target);
        Assert.NotNull(store.Write);
        Assert.Equal(_version, store.Write.ExpectedVersion);
        Assert.Equal("Travel", store.Write.Nickname);
        Assert.Equal(kind == PaymentMethodKind.CreditCard ? "test-key" : null, store.Write.MatchingKeyId);
        Assert.Equal(replacement, store.Write.Replacement is not null);
        if (replacement) Assert.Equal((_profile, _method, "5555555555554444"), protection.ProtectionTarget);
        else Assert.Null(protection.ProtectionTarget);
    }

    [Fact]
    public async Task Missing_version_is_field_feedback_and_key_failure_never_writes()
    {
        var store = new Store();
        var protection = new Protection { Fail = true };
        var handler = Handler(store, protection);
        var error = await Assert.ThrowsAsync<RequestValidationException>(() => handler.Handle(new(_profile, _method, null, null, null), Token).AsTask());
        Assert.Contains("Version", error.Errors.Keys);
        var result = await handler.Handle(new(_profile, _method, _version, null, null), Token);
        Assert.Equal(PaymentMethodEditStatus.Unavailable, result.Status);
        Assert.Null(store.Write);
    }

    private EditPaymentMethodHandler Handler(Store store, Protection protection) => new(new Account(_account), store, protection, protection);

    private sealed class Account(Guid id) : ICurrentAccount
    {
        public Task<Guid?> GetAccountIdAsync(CancellationToken cancellationToken) => Task.FromResult<Guid?>(id);
    }

    private sealed class Protection : ICardNumberProtection, ICardEditReadiness
    {
        public (Guid Profile, Guid Method, string Number)? ProtectionTarget { get; private set; }
        public bool Fail { get; init; }

        public string GetMatchingKeyId() => Fail ? throw new CardSavingUnavailableException() : "test-key";

        public ProtectedCard Protect(Guid profileId, Guid methodId, CardNumber number)
        {
            ProtectionTarget = (profileId, methodId, number.Value);
            return new("synthetic ciphertext", new byte[32], GetMatchingKeyId(), number.LastFour);
        }
    }

    private sealed class Store : IPaymentMethodEditStore
    {
        public PaymentMethodEditLookup Lookup { get; init; } = new(PaymentMethodEditStatus.Ready, PaymentMethodKind.CreditCard);
        public (Guid Account, Guid Profile, Guid Method) Target { get; private set; }
        public PaymentMethodEditWrite? Write { get; private set; }

        public Task<PaymentMethodEditLookup> FindAsync(Guid accountId, Guid profileId, Guid methodId, CancellationToken cancellationToken) => Task.FromResult(Lookup);

        public Task<PaymentMethodEditResult> EditAsync(Guid accountId, Guid profileId, Guid methodId, PaymentMethodEditWrite edit, CancellationToken cancellationToken)
        {
            Target = (accountId, profileId, methodId);
            Write = edit;
            return Task.FromResult(new PaymentMethodEditResult(PaymentMethodEditStatus.Edited));
        }
    }
}
