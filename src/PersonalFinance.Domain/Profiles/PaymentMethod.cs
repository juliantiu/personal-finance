namespace PersonalFinance.Domain.Profiles;

public enum PaymentMethodKind { Cash, CreditCard }
public enum CardLifecycleState { Unsupported, Active, Retired }

public sealed class PaymentMethod
{
    public const int MaximumNicknameLength = 100;
    public const string DefaultCashNickname = "Cash";
    public Guid Id { get; }
    public Guid ProfileId { get; }
    public PaymentMethodKind Kind { get; }
    public string? Nickname { get; }
    public CardNumber? Number { get; }

    private PaymentMethod(Guid profileId, PaymentMethodKind kind, string? nickname, CardNumber? number)
    {
        if (profileId == Guid.Empty) throw new ArgumentException("A profile is required.", nameof(profileId));
        Id = Guid.NewGuid();
        ProfileId = profileId;
        Kind = kind;
        Nickname = nickname;
        Number = number;
    }

    public static PaymentMethod CreateCash(Guid profileId) => new(profileId, PaymentMethodKind.Cash, DefaultCashNickname, null);

    public static CardLifecycleState GetCardLifecycleState(PaymentMethodKind kind, DateTimeOffset? retiredAt)
    {
        if (kind != PaymentMethodKind.CreditCard) return CardLifecycleState.Unsupported;
        return retiredAt is null ? CardLifecycleState.Active : CardLifecycleState.Retired;
    }

    public static PaymentMethod CreateCreditCard(Guid profileId, string? number, string? nickname = null)
    {
        var normalizedNickname = NormalizeNickname(nickname);
        return new(profileId, PaymentMethodKind.CreditCard, normalizedNickname, ParseCardNumber(number));
    }

    public static (string? Nickname, CardNumber? ReplacementNumber) ValidateEdit(PaymentMethodKind kind, string? number, string? nickname)
    {
        var normalizedNickname = NormalizeNickname(nickname);
        if (string.IsNullOrWhiteSpace(number)) return (normalizedNickname, null);
        if (kind != PaymentMethodKind.CreditCard)
            throw new PaymentMethodValidationException(nameof(Number), "Only credit cards can have a card number.");
        return (normalizedNickname, ParseCardNumber(number));
    }

    private static CardNumber ParseCardNumber(string? number)
    {
        if (!CardNumber.TryCreate(number, out var cardNumber))
            throw new PaymentMethodValidationException(nameof(Number), "Enter 12–19 digits with a valid card checksum. Spaces and hyphens are allowed.");
        return cardNumber!;
    }

    private static string? NormalizeNickname(string? nickname)
    {
        var normalized = nickname?.Trim();
        if (string.IsNullOrEmpty(normalized)) return null;
        if (normalized.Length > MaximumNicknameLength)
            throw new PaymentMethodValidationException(nameof(Nickname), "Use at most 100 characters after trimming.");
        return normalized;
    }
}
