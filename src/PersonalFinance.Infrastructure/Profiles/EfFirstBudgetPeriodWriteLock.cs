using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using PersonalFinance.Infrastructure.Persistence;

namespace PersonalFinance.Infrastructure.Profiles;

internal static class EfFirstBudgetPeriodWriteLock
{
    internal static async Task AcquireAsync(AccountIdentityDbContext database, Guid profileId,
        CancellationToken cancellationToken)
    {
        var lockName = $"first-budget-period:{profileId:N}";
        var returnCode = new SqlParameter("@returnCode", SqlDbType.Int) { Direction = ParameterDirection.Output };
        await database.Database.ExecuteSqlInterpolatedAsync(
            $"EXEC {returnCode} = sys.sp_getapplock @Resource = {lockName}, @LockMode = N'Exclusive', @LockOwner = N'Transaction', @LockTimeout = 15000;",
            cancellationToken);
        if (returnCode.Value is int result && result < 0)
            throw new TimeoutException("The first period is currently being created. Reload the profile and check its periods.");
    }
}
