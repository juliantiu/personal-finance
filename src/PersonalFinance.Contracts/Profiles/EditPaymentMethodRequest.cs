namespace PersonalFinance.Contracts.Profiles;

public sealed class EditPaymentMethodRequest
{
    public string? Nickname { get; init; }
    public string? Number { get; init; }
}
