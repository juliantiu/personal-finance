namespace PersonalFinance.Infrastructure.Persistence.Profiles;

public sealed class PeriodSubcategoryRecord
{
    public Guid PeriodId { get; set; }
    public Guid SubcategoryId { get; set; }
    public decimal AllocationAmount { get; set; }
}
