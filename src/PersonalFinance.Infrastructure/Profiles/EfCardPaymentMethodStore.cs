using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using PersonalFinance.Application.Profiles;
using PersonalFinance.Domain.Profiles;
using PersonalFinance.Infrastructure.Persistence;
using PersonalFinance.Infrastructure.Persistence.Profiles;

namespace PersonalFinance.Infrastructure.Profiles;

public sealed partial class EfCardPaymentMethodStore(AccountIdentityDbContext database) : ICardPaymentMethodStore, IPaymentMethodEditStore
{
    public async Task<string?> GetRoleAsync(Guid accountId, Guid profileId, CancellationToken cancellationToken)
    {
        try
        {
            return await database.BudgetProfiles.Where(profile => profile.Id == profileId)
            .Select(profile => profile.OwnerAccountId == accountId ? "owner" : database.ProfileAccess
                .Where(access => access.ProfileId == profileId && access.AccountId == accountId)
                .Select(access => access.Role).FirstOrDefault())
            .SingleOrDefaultAsync(cancellationToken);
        }
        catch (SqlException) { throw new CardSavingUnavailableException(); }
    }

    public async Task<CardSaveResult> SaveAsync(Guid accountId, PaymentMethod method, ProtectedCard card, CancellationToken cancellationToken)
    {
        if (method.Kind != PaymentMethodKind.CreditCard)
            throw new ArgumentException("The card store accepts only credit-card payment methods.", nameof(method));
        try { return await SaveCoreAsync(accountId, method, card, cancellationToken); }
        catch (DbUpdateConcurrencyException) { return new(CardSaveStatus.Stale); }
        catch (Exception error) when (error is DbUpdateException or SqlException)
        { throw new CardSavingUnavailableException(); }
    }

    private async Task<CardSaveResult> SaveCoreAsync(Guid accountId, PaymentMethod method, ProtectedCard card, CancellationToken cancellationToken)
    {
        var profileId = method.ProfileId;
        var methodId = method.Id;
        var nickname = method.Nickname;
        var matchingCards = database.PaymentMethods.Where(existing => existing.ProfileId == profileId && existing.NumberFingerprint == card.Fingerprint);
        // Observe retirement before waiting on competing writes. A correction may replace the matching fingerprint.
        var observedRetirement = await matchingCards.Where(existing => existing.RetiredAt != null)
            .Select(existing => new { existing.Id, existing.Version }).SingleOrDefaultAsync(cancellationToken);
        await using var transaction = await database.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        await LockCardWritesAsync(cancellationToken);
        var role = await GetRoleAsync(accountId, profileId, cancellationToken);
        if (role is null) return new(CardSaveStatus.UnavailableProfile);
        if (role is not ("owner" or "editor")) return new(CardSaveStatus.Forbidden);
        if (await HasOtherMatchingKeyAsync(card.KeyId, cancellationToken))
            return new(CardSaveStatus.Unavailable);
        var existing = await matchingCards.SingleOrDefaultAsync(cancellationToken);
        if (observedRetirement is not null)
        {
            if (existing is null || existing.Id != observedRetirement.Id ||
                !existing.Version.AsSpan().SequenceEqual(observedRetirement.Version) ||
                PaymentMethod.GetCardLifecycleState(method.Kind, existing.RetiredAt) != CardLifecycleState.Retired)
                return new(CardSaveStatus.Stale);

            existing.RetiredAt = null;
            existing.Nickname = nickname ?? existing.Nickname;
            await database.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return new(CardSaveStatus.Restored,
                new(existing.Id, existing.Kind, "•••• " + existing.LastFour, existing.Version, false, existing.Nickname));
        }

        if (existing is not null)
            return new(existing.RetiredAt is null ? CardSaveStatus.Duplicate : CardSaveStatus.Stale);
        var record = new PaymentMethodRecord
        {
            Id = methodId, ProfileId = profileId, Kind = "credit_card", ProtectedNumber = card.Ciphertext,
            NumberFingerprint = card.Fingerprint, MatchingKeyId = card.KeyId, LastFour = card.LastFour, Nickname = nickname
        };
        database.PaymentMethods.Add(record);
        try
        {
            await database.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException error) when (IsDuplicateCard(error))
        {
            database.Entry(record).State = EntityState.Detached;
            return new(CardSaveStatus.Duplicate);
        }
        return new(CardSaveStatus.Saved, new(methodId, "credit_card", "•••• " + card.LastFour, record.Version, false, nickname));
    }

    private Task<int> LockCardWritesAsync(CancellationToken cancellationToken) =>
        database.Database.ExecuteSqlRawAsync("DECLARE @result int; EXEC @result = sp_getapplock @Resource = 'PersonalFinance.CardWrites', @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 10000; IF @result < 0 THROW 51000, 'Card write unavailable.', 1;", cancellationToken);

    private Task<bool> HasOtherMatchingKeyAsync(string keyId, CancellationToken cancellationToken) =>
        database.PaymentMethods.AnyAsync(existing => existing.Kind == "credit_card" && existing.MatchingKeyId != keyId, cancellationToken);

    private static bool IsDuplicateCard(DbUpdateException error) =>
        error.InnerException is SqlException { Number: 2601 or 2627 } sql &&
        sql.Message.Contains("IX_PaymentMethods_ProfileId_NumberFingerprint", StringComparison.Ordinal);
}
