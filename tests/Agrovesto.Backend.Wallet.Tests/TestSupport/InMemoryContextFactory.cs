using Agrovesto.Backend.Infrastructure.DB;
using Microsoft.EntityFrameworkCore;

namespace Agrovesto.Backend.Wallet.Tests.TestSupport;

/// <summary>
/// Builds a throwaway <see cref="DataContext"/> backed by the EF in-memory provider.
/// Every call gets its own database name, so tests are isolated and can run in parallel.
/// </summary>
/// <remarks>
/// Two differences from SQL Server to keep in mind when seeding:
/// <list type="bullet">
/// <item>transactions are not supported, so only exercise repository/service members that do
/// not open one (the PIN and OTP paths do not) - anything that calls
/// <c>BeginTransactionAsync</c> needs a real SQL Server instance and belongs in an
/// integration-test suite instead;</item>
/// <item>a <c>[Timestamp]</c>/rowversion property is not generated, and must be given a value
/// when the row is seeded.</item>
/// </list>
/// </remarks>
internal static class InMemoryContextFactory
{
    public static DataContext Create()
    {
        var options = new DbContextOptionsBuilder<DataContext>()
            .UseInMemoryDatabase($"wallet-tests-{Guid.NewGuid():N}")
            .EnableSensitiveDataLogging()
            .Options;

        return new DataContext(options);
    }
}
