using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using PersonalFinance.Application.Profiles;
using PersonalFinance.Domain.Profiles;

namespace PersonalFinance.Infrastructure.Profiles;

public sealed partial class EfCardPaymentMethodStore : ICardRetirementStore
{
    public async Task<CardRetirementResult> RetireAsync(Guid accountId, Guid profileId, Guid methodId, byte[] expectedVersion,
        string matchingKeyId, DateTimeOffset retiredAt, CancellationToken cancellationToken)
    {
        try
        {
            await using var transaction = await database.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
            await LockCardWritesAsync(cancellationToken);
            var role = await GetRoleAsync(accountId, profileId, cancellationToken);
            if (role is null) return new(CardRetirementStatus.NotFound);
            var method = await database.PaymentMethods.SingleOrDefaultAsync(row => row.ProfileId == profileId && row.Id == methodId, cancellationToken);
            if (method is null) return new(CardRetirementStatus.NotFound);
            if (role is not ("owner" or "editor")) return new(CardRetirementStatus.Forbidden);

            var kind = method.Kind == "credit_card" ? PaymentMethodKind.CreditCard : PaymentMethodKind.Cash;
            var lifecycle = PaymentMethod.GetCardLifecycleState(kind, method.RetiredAt);
            if (lifecycle == CardLifecycleState.Unsupported) return new(CardRetirementStatus.InvalidKind);
            if (lifecycle == CardLifecycleState.Retired || !method.Version.AsSpan().SequenceEqual(expectedVersion))
                return new(CardRetirementStatus.Stale);
            if (await HasOtherMatchingKeyAsync(matchingKeyId, cancellationToken)) return new(CardRetirementStatus.Unavailable);

            method.RetiredAt = retiredAt;
            await database.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return new(CardRetirementStatus.Retired,
                new(method.Id, method.Kind, "•••• " + method.LastFour, method.Version, true, method.Nickname));
        }
        catch (DbUpdateConcurrencyException) { return new(CardRetirementStatus.Stale); }
        catch (Exception error) when (error is DbUpdateException or SqlException) { return new(CardRetirementStatus.Unavailable); }
    }
}
