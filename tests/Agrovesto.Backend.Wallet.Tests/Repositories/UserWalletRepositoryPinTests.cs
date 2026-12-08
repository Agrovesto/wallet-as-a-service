using Agrovesto.Backend.Infrastructure.DB;
using Agrovesto.Backend.Infrastructure.Entities.Common;
using Agrovesto.Backend.Infrastructure.ExternalServices.NotificationService;
using Agrovesto.Backend.Infrastructure.Logic.Repositories.V2;
using Agrovesto.Backend.Wallet.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace Agrovesto.Backend.Wallet.Tests.Repositories;

/// <summary>
/// The transaction PIN is the last control before money leaves a wallet, and the repository
/// (not the service) owns the hashing and lockout counters. These tests pin the lockout
/// policy at five attempts / ten minutes and make sure the PIN is never stored in the clear.
/// </summary>
public class UserWalletRepositoryPinTests
{
    private const long WalletId = 1;
    private const string CorrectPin = "1234";

    private static async Task<(DataContext Context, UserWalletRepository Repository)> SeededAsync(
        Action<WalletSecurity>? configureSecurity = null)
    {
        var context = InMemoryContextFactory.Create();

        context.UserWallets.Add(new UserWallet
        {
            Id = WalletId,
            UserId = "user-1",
            WalletProviderId = 1,
            WalletNumber = "0123456789",
            // RowVersion is a [Timestamp] concurrency token. SQL Server generates it, but the
            // in-memory provider does not, and it refuses to insert the row without a value.
            RowVersion = new byte[] { 0, 0, 0, 0, 0, 0, 0, 1 }
        });

        var security = new WalletSecurity
        {
            Id = 1,
            UserWalletId = WalletId,
            TransactionPinHash = BCrypt.Net.BCrypt.HashPassword(CorrectPin),
            // Non-nullable in the model, so EF marks it required and the in-memory provider
            // (unlike SQL Server, where the column has a default) refuses a null insert.
            Txn = "seed-transaction-reference"
        };

        configureSecurity?.Invoke(security);
        context.WalletSecurities.Add(security);

        await context.SaveChangesAsync();

        return (context, new UserWalletRepository(context, Mock.Of<IAWSService>()));
    }

    [Fact]
    public async Task ValidateTransactionPin_accepts_the_correct_pin_and_clears_previous_failures()
    {
        var (context, repository) = await SeededAsync(security =>
        {
            security.PinFailedAttempts = 3;
            security.PinLockedUntil = DateTimeOffset.UtcNow.AddMinutes(-1);
        });

        await repository.ValidateTransactionPin(WalletId, CorrectPin);

        var stored = await context.WalletSecurities.SingleAsync();
        Assert.Equal(0, stored.PinFailedAttempts);
        Assert.Null(stored.PinLockedUntil);
    }

    [Fact]
    public async Task ValidateTransactionPin_rejects_a_wrong_pin_and_counts_the_attempt()
    {
        var (context, repository) = await SeededAsync();

        var exception = await Assert.ThrowsAnyAsync<Exception>(
            () => repository.ValidateTransactionPin(WalletId, "9999"));

        var stored = await context.WalletSecurities.SingleAsync();
        Assert.Contains("Invalid transaction PIN", exception.Message);
        Assert.Equal(1, stored.PinFailedAttempts);
        Assert.Null(stored.PinLockedUntil);
    }

    [Fact]
    public async Task ValidateTransactionPin_locks_the_wallet_for_ten_minutes_after_five_failures()
    {
        var (context, repository) = await SeededAsync();
        var before = DateTimeOffset.UtcNow;

        for (var attempt = 0; attempt < 5; attempt++)
            await Assert.ThrowsAnyAsync<Exception>(() => repository.ValidateTransactionPin(WalletId, "9999"));

        var stored = await context.WalletSecurities.SingleAsync();

        Assert.NotNull(stored.PinLockedUntil);
        Assert.InRange(stored.PinLockedUntil!.Value, before.AddMinutes(9), DateTimeOffset.UtcNow.AddMinutes(11));
        // The counter resets when the lock is applied, so the lockout is not extended by
        // further attempts during the window.
        Assert.Equal(0, stored.PinFailedAttempts);
    }

    [Fact]
    public async Task ValidateTransactionPin_rejects_even_the_correct_pin_while_locked()
    {
        var lockExpiry = DateTimeOffset.UtcNow.AddMinutes(5);
        var (context, repository) = await SeededAsync(security =>
        {
            security.PinFailedAttempts = 2;
            security.PinLockedUntil = lockExpiry;
        });

        var exception = await Assert.ThrowsAnyAsync<Exception>(
            () => repository.ValidateTransactionPin(WalletId, CorrectPin));

        var stored = await context.WalletSecurities.SingleAsync();
        Assert.Contains("locked", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(lockExpiry, stored.PinLockedUntil);
        Assert.Equal(2, stored.PinFailedAttempts);
    }

    [Fact]
    public async Task ValidateTransactionPin_throws_when_the_wallet_has_no_security_record()
    {
        var (_, repository) = await SeededAsync();

        await Assert.ThrowsAnyAsync<Exception>(() => repository.ValidateTransactionPin(9999, CorrectPin));
    }

    [Fact]
    public async Task UpdateTransactionPin_stores_a_hash_and_clears_the_lockout()
    {
        var (context, repository) = await SeededAsync(security =>
        {
            security.PinFailedAttempts = 4;
            security.PinLockedUntil = DateTimeOffset.UtcNow.AddMinutes(10);
        });

        await repository.UpdateTransactionPin(WalletId, "5678");

        var stored = await context.WalletSecurities.SingleAsync();
        Assert.NotEqual("5678", stored.TransactionPinHash);
        Assert.True(BCrypt.Net.BCrypt.Verify("5678", stored.TransactionPinHash));
        Assert.False(BCrypt.Net.BCrypt.Verify(CorrectPin, stored.TransactionPinHash));
        Assert.Equal(0, stored.PinFailedAttempts);
        Assert.Null(stored.PinLockedUntil);
        Assert.NotNull(stored.LastPinChangeDate);
        Assert.InRange(stored.LastPinChangeDate!.Value, DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddMinutes(1));
    }

    [Fact]
    public async Task UpdateTransactionPin_allows_the_new_pin_and_rejects_the_old_one()
    {
        var (_, repository) = await SeededAsync();

        await repository.UpdateTransactionPin(WalletId, "5678");

        await repository.ValidateTransactionPin(WalletId, "5678");
        await Assert.ThrowsAnyAsync<Exception>(() => repository.ValidateTransactionPin(WalletId, CorrectPin));
    }

    [Fact]
    public async Task UpdateTransactionPin_throws_when_the_wallet_has_no_security_record()
    {
        var (_, repository) = await SeededAsync();

        await Assert.ThrowsAnyAsync<Exception>(() => repository.UpdateTransactionPin(9999, "5678"));
    }
}
