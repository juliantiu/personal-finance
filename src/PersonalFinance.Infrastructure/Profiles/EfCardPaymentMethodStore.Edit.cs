using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using PersonalFinance.Application.Profiles;
using PersonalFinance.Domain.Profiles;

namespace PersonalFinance.Infrastructure.Profiles;

public sealed partial class EfCardPaymentMethodStore
{
    public async Task<PaymentMethodEditLookup> FindAsync(Guid accountId, Guid profileId, Guid methodId, CancellationToken cancellationToken)
    {
        try
        {
            var role = await GetRoleAsync(accountId, profileId, cancellationToken);
            if (role is null) return new(PaymentMethodEditStatus.NotFound);
            var kind = await database.PaymentMethods.AsNoTracking()
                .Where(method => method.ProfileId == profileId && method.Id == methodId)
                .Select(method => method.Kind).SingleOrDefaultAsync(cancellationToken);
            if (kind is null) return new(PaymentMethodEditStatus.NotFound);
            if (role is not ("owner" or "editor")) return new(PaymentMethodEditStatus.Forbidden);
            return new(PaymentMethodEditStatus.Ready, kind == "cash" ? PaymentMethodKind.Cash : PaymentMethodKind.CreditCard);
        }
        catch (SqlException) { throw new CardSavingUnavailableException(); }
    }

    public async Task<PaymentMethodEditResult> EditAsync(Guid accountId, Guid profileId, Guid methodId, PaymentMethodEditWrite edit, CancellationToken cancellationToken)
    {
        try
        {
            await using var transaction = await database.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
            await LockCardWritesAsync(cancellationToken);
            var role = await GetRoleAsync(accountId, profileId, cancellationToken);
            if (role is null) return new(PaymentMethodEditStatus.NotFound);
            var method = await database.PaymentMethods.SingleOrDefaultAsync(row => row.ProfileId == profileId && row.Id == methodId, cancellationToken);
            if (method is null) return new(PaymentMethodEditStatus.NotFound);
            if (role is not ("owner" or "editor")) return new(PaymentMethodEditStatus.Forbidden);
            if (!method.Version.AsSpan().SequenceEqual(edit.ExpectedVersion)) return new(PaymentMethodEditStatus.Stale);

            var isCard = method.Kind == "credit_card";
            if (isCard && (edit.MatchingKeyId is null || await HasOtherMatchingKeyAsync(edit.MatchingKeyId, cancellationToken)))
                return new(PaymentMethodEditStatus.Unavailable);
            if (edit.Replacement is { } card)
            {
                if (!isCard || edit.MatchingKeyId != card.KeyId) return new(PaymentMethodEditStatus.Unavailable);
                if (await database.PaymentMethods.AnyAsync(row => row.ProfileId == profileId && row.Id != methodId &&
                        row.NumberFingerprint == card.Fingerprint, cancellationToken))
                    return new(PaymentMethodEditStatus.Duplicate);
                method.ProtectedNumber = card.Ciphertext;
                method.NumberFingerprint = card.Fingerprint;
                method.MatchingKeyId = card.KeyId;
                method.LastFour = card.LastFour;
            }
            method.Nickname = edit.Nickname;
            // Even an otherwise identical accepted edit consumes its version.
            database.Entry(method).Property(row => row.Nickname).IsModified = true;
            await database.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return new(PaymentMethodEditStatus.Edited,
                new(method.Id, method.Kind, isCard ? "•••• " + method.LastFour : null, method.Version, method.RetiredAt is not null, method.Nickname));
        }
        catch (DbUpdateConcurrencyException) { return new(PaymentMethodEditStatus.Stale); }
        catch (DbUpdateException error) when (IsDuplicateCard(error)) { return new(PaymentMethodEditStatus.Duplicate); }
        catch (Exception error) when (error is DbUpdateException or SqlException) { throw new CardSavingUnavailableException(); }
    }
}
