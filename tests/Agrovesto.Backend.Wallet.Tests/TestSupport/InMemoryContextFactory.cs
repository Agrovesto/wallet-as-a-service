using Agrovesto.Backend.Infrastructure.DB;
using Microsoft.EntityFrameworkCore;

namespace Agrovesto.Backend.Wallet.Tests.TestSupport;

/// <summary>
/// Builds a throwaway <see cref="DataContext"/> backed by the EF in-memory provider.
/// Every call gets its own database name, so tests are isolated and can run in parallel.
/// </summary>
/// <remarks>
/// The in-memory provider does not support transactions. Only exercise repository/service
/// members that do not open one (the PIN and OTP paths do not); anything that calls
/// <c>BeginTransactionAsync</c> needs a real SQL Server instance and belongs in an
/// integration-test suite instead.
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
