// Comment ID: CLASS-046. Identifies a saved card and the version the user reviewed before retiring it.
// Comment ID: CLASS-047. Carries the retirement outcome and masked details for a successful change.
// Comment ID: CLASS-048. Authorizes and coordinates retirement of an existing profile card.
using Mediator;
using PersonalFinance.Application.Common;
using PersonalFinance.Domain.Profiles;

namespace PersonalFinance.Application.Profiles;

public sealed record RetireCardCommand(Guid ProfileId, Guid MethodId, byte[]? ExpectedVersion) : ICommand<CardRetirementResult>;

public enum CardRetirementStatus { Retired, NotFound, Forbidden, InvalidKind, Stale, Unavailable }

public sealed record CardRetirementResult(CardRetirementStatus Status, ProfilePaymentMethodDetails? Method = null);

public interface ICardRetirementStore
{
    Task<CardRetirementResult> RetireAsync(Guid accountId, Guid profileId, Guid methodId, byte[] expectedVersion,
        string matchingKeyId, DateTimeOffset retiredAt, CancellationToken cancellationToken);
}

public sealed class RetireCardHandler(ICurrentAccount account, IPaymentMethodEditStore lookup, ICardRetirementStore store,
    ICardEditReadiness readiness, TimeProvider clock) : ICommandHandler<RetireCardCommand, CardRetirementResult>
{
    public async ValueTask<CardRetirementResult> Handle(RetireCardCommand command, CancellationToken cancellationToken)
    {
        var accountId = await account.GetAccountIdAsync(cancellationToken) ?? throw new UnauthenticatedAccountException();
        try
        {
            var method = await lookup.FindAsync(accountId, command.ProfileId, command.MethodId, cancellationToken);
            if (method.Status == PaymentMethodEditStatus.NotFound) return new(CardRetirementStatus.NotFound);
            if (method.Status == PaymentMethodEditStatus.Forbidden) return new(CardRetirementStatus.Forbidden);
            if (method.Status != PaymentMethodEditStatus.Ready) return new(CardRetirementStatus.Unavailable);
            if (command.ExpectedVersion is not { Length: 8 } version)
                throw new RequestValidationException(new Dictionary<string, string[]>
                    { ["Version"] = ["Refresh payment methods to get the current version."] });
            if (method.Kind != PaymentMethodKind.CreditCard) return new(CardRetirementStatus.InvalidKind);

            return await store.RetireAsync(accountId, command.ProfileId, command.MethodId, version,
                readiness.GetMatchingKeyId(), clock.GetUtcNow(), cancellationToken);
        }
        catch (CardSavingUnavailableException) { return new(CardRetirementStatus.Unavailable); }
    }
}
