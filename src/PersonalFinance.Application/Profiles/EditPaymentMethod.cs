using Mediator;
using PersonalFinance.Application.Common;
using PersonalFinance.Domain.Profiles;

namespace PersonalFinance.Application.Profiles;

public sealed class EditPaymentMethodCommand(Guid profileId, Guid methodId, byte[]? expectedVersion, string? number, string? nickname)
    : ICommand<PaymentMethodEditResult>
{
    public Guid ProfileId { get; } = profileId;
    public Guid MethodId { get; } = methodId;
    public byte[]? ExpectedVersion { get; } = expectedVersion;
    public string? Number { get; } = number;
    public string? Nickname { get; } = nickname;
}

public enum PaymentMethodEditStatus { Ready, Edited, NotFound, Forbidden, Duplicate, Stale, Unavailable }

public sealed record PaymentMethodEditLookup(PaymentMethodEditStatus Status, PaymentMethodKind Kind = default);

public sealed record PaymentMethodEditResult(PaymentMethodEditStatus Status, ProfilePaymentMethodDetails? Method = null);

public sealed record PaymentMethodEditWrite(byte[] ExpectedVersion, string? Nickname, string? MatchingKeyId, ProtectedCard? Replacement);

public interface IPaymentMethodEditStore
{
    Task<PaymentMethodEditLookup> FindAsync(Guid accountId, Guid profileId, Guid methodId, CancellationToken cancellationToken);
    Task<PaymentMethodEditResult> EditAsync(Guid accountId, Guid profileId, Guid methodId, PaymentMethodEditWrite edit, CancellationToken cancellationToken);
}

public interface ICardEditReadiness
{
    string GetMatchingKeyId();
}

public sealed class EditPaymentMethodHandler(ICurrentAccount account, IPaymentMethodEditStore store, ICardNumberProtection protection, ICardEditReadiness readiness)
    : ICommandHandler<EditPaymentMethodCommand, PaymentMethodEditResult>
{
    public async ValueTask<PaymentMethodEditResult> Handle(EditPaymentMethodCommand command, CancellationToken cancellationToken)
    {
        var accountId = await account.GetAccountIdAsync(cancellationToken) ?? throw new UnauthenticatedAccountException();
        try
        {
            var lookup = await store.FindAsync(accountId, command.ProfileId, command.MethodId, cancellationToken);
            if (lookup.Status != PaymentMethodEditStatus.Ready) return new(lookup.Status);
            if (command.ExpectedVersion is not { Length: 8 } version)
                throw new RequestValidationException(new Dictionary<string, string[]> { ["Version"] = ["Refresh payment methods to get the current version."] });

            var (nickname, number) = PaymentMethod.ValidateEdit(lookup.Kind, command.Number, command.Nickname);
            var replacement = number is null ? null : protection.Protect(command.ProfileId, command.MethodId, number);
            var keyId = lookup.Kind == PaymentMethodKind.CreditCard ? replacement?.KeyId ?? readiness.GetMatchingKeyId() : null;
            return await store.EditAsync(accountId, command.ProfileId, command.MethodId, new(version, nickname, keyId, replacement), cancellationToken);
        }
        catch (PaymentMethodValidationException error)
        {
            throw new RequestValidationException(new Dictionary<string, string[]> { [error.Field] = [error.Message] });
        }
        catch (CardSavingUnavailableException) { return new(PaymentMethodEditStatus.Unavailable); }
    }
}
