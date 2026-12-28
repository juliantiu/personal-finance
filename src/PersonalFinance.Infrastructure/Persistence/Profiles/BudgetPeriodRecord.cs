namespace PersonalFinance.Infrastructure.Persistence.Profiles;

public sealed class BudgetPeriodRecord
{
    public Guid Id { get; set; }
    public Guid ProfileId { get; set; }
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }
}
