using Agrovesto.Backend.Core.Exceptions;
using Agrovesto.Backend.Core.V2.Onboarding;
using Agrovesto.Backend.Infrastructure.DB;
using Agrovesto.Backend.Infrastructure.ExternalServices.NotificationService;
using Agrovesto.Backend.Wallet.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace Agrovesto.Backend.Wallet.Tests.Otp;

/// <summary>
/// <see cref="OtpService"/> is the only thing standing between "I know a wallet id" and
/// "I can spend from it", via the PIN-update token. These tests cover hashing at rest,
/// single use, expiry, attempt burning and the OTP rate limit.
/// </summary>
public class OtpServiceTests
{
    private const string UserId = "user-1";

    private static OtpService CreateService(out DataContext context)
    {
        context = InMemoryContextFactory.Create();
        return new OtpService(context);
    }

    private static GenerateOtpRequest NewOtpRequest(OtpPurpose purpose = OtpPurpose.WalletPinReset) => new()
    {
        UserId = UserId,
        Target = OtpTarget.Email,
        Destination = "farmer@example.com",
        Purpose = purpose,
        ExpiryMinutes = 5
    };

    [Fact]
    public async Task GenerateOtpAsync_stores_only_a_hash_of_the_code()
    {
        var service = CreateService(out var context);

        var result = await service.GenerateOtpAsync(NewOtpRequest());

        var stored = await context.OneTimePasswords.SingleAsync();

        Assert.Equal(OtpGenerator.Hash(result.Code), stored.CodeHash);
        Assert.NotEqual(result.Code, stored.CodeHash);
        Assert.Equal(result.Destination, stored.Destination);
        Assert.Null(stored.UsedAt);
        Assert.Equal(0, stored.AttemptCount);
    }

    [Fact]
    public async Task VerifyOtpAsync_accepts_the_generated_code_and_burns_it()
    {
        var service = CreateService(out _);
        var generated = await service.GenerateOtpAsync(NewOtpRequest());

        var verified = await service.VerifyOtpAsync(UserId, generated.Code, OtpPurpose.WalletPinReset);
        var replayed = await service.VerifyOtpAsync(UserId, generated.Code, OtpPurpose.WalletPinReset);

        Assert.NotNull(verified);
        Assert.NotNull(verified!.UsedAt);
        Assert.Null(replayed);
    }

    [Fact]
    public async Task VerifyOtpAsync_rejects_a_wrong_code_without_burning_it()
    {
        var service = CreateService(out var context);
        var generated = await service.GenerateOtpAsync(NewOtpRequest());
        var wrong = generated.Code == "000000" ? "111111" : "000000";

        var verified = await service.VerifyOtpAsync(UserId, wrong, OtpPurpose.WalletPinReset);

        var stored = await context.OneTimePasswords.SingleAsync();
        Assert.Null(verified);
        Assert.Null(stored.UsedAt);
        Assert.Equal(1, stored.AttemptCount);
    }

    [Fact]
    public async Task VerifyOtpAsync_burns_the_code_after_five_wrong_attempts()
    {
        var service = CreateService(out var context);
        var generated = await service.GenerateOtpAsync(NewOtpRequest());
        var wrong = generated.Code == "000000" ? "111111" : "000000";

        for (var attempt = 0; attempt < 5; attempt++)
            await service.VerifyOtpAsync(UserId, wrong, OtpPurpose.WalletPinReset);

        // The correct code must no longer work once the attempt budget is spent.
        var verified = await service.VerifyOtpAsync(UserId, generated.Code, OtpPurpose.WalletPinReset);

        var stored = await context.OneTimePasswords.SingleAsync(x => x.UserId == UserId && x.Purpose == OtpPurpose.WalletPinReset);
        Assert.Null(verified);
        Assert.NotNull(stored.UsedAt);
    }

    [Fact]
    public async Task VerifyOtpAsync_rejects_an_expired_code()
    {
        var service = CreateService(out var context);
        var generated = await service.GenerateOtpAsync(NewOtpRequest());

        var stored = await context.OneTimePasswords.SingleAsync();
        stored.ExpiresAt = DateTime.UtcNow.AddMinutes(-1);
        await context.SaveChangesAsync();

        var verified = await service.VerifyOtpAsync(UserId, generated.Code, OtpPurpose.WalletPinReset);

        Assert.Null(verified);
    }

    [Fact]
    public async Task VerifyOtpAsync_only_matches_the_code_issued_for_that_purpose()
    {
        var service = CreateService(out _);
        var generated = await service.GenerateOtpAsync(NewOtpRequest(OtpPurpose.Onboarding));

        var verified = await service.VerifyOtpAsync(UserId, generated.Code, OtpPurpose.WalletPinReset);

        Assert.Null(verified);
    }

    [Fact]
    public async Task GenerateOtpAsync_invalidates_the_previous_active_code()
    {
        var service = CreateService(out var context);

        var first = await service.GenerateOtpAsync(NewOtpRequest());
        await service.GenerateOtpAsync(NewOtpRequest());

        var firstRecord = await context.OneTimePasswords.SingleAsync(x => x.CodeHash == OtpGenerator.Hash(first.Code));
        var verifiedWithFirstCode = await service.VerifyOtpAsync(UserId, first.Code, OtpPurpose.WalletPinReset);

        Assert.NotNull(firstRecord.UsedAt);
        Assert.Null(verifiedWithFirstCode);
    }

    [Fact]
    public async Task GenerateOtpAsync_rate_limits_to_three_codes_per_ten_minutes()
    {
        var service = CreateService(out _);

        for (var i = 0; i < 3; i++)
            await service.GenerateOtpAsync(NewOtpRequest());

        var exception = await Assert.ThrowsAsync<BaseException>(() => service.GenerateOtpAsync(NewOtpRequest()));

        Assert.Contains("Too many OTP requests", exception.ExceptionMessage);
    }

    [Fact]
    public async Task GenerateOtpAsync_is_not_blocked_by_previously_issued_tokens()
    {
        // PIN-update tokens live in the same table but are never delivered to the user, so
        // they must not consume the user's OTP budget.
        var service = CreateService(out _);

        for (var i = 0; i < 5; i++)
            await service.GenerateTokenAsync(UserId, OtpPurpose.WalletPinUpdate);

        var generated = await service.GenerateOtpAsync(NewOtpRequest());

        Assert.False(string.IsNullOrWhiteSpace(generated.Code));
    }

    [Fact]
    public async Task ValidateTokenAsync_accepts_a_freshly_issued_token()
    {
        var service = CreateService(out _);

        var token = await service.GenerateTokenAsync(UserId, OtpPurpose.WalletPinUpdate);

        var (isValid, _) = await service.ValidateTokenAsync(UserId, token.Token, OtpPurpose.WalletPinUpdate);

        Assert.True(isValid);
    }

    [Fact]
    public async Task ValidateTokenAsync_rejects_a_token_that_was_never_issued()
    {
        var service = CreateService(out _);
        await service.GenerateTokenAsync(UserId, OtpPurpose.WalletPinUpdate);

        var (isValid, _) = await service.ValidateTokenAsync(UserId, "not-the-token", OtpPurpose.WalletPinUpdate);

        Assert.False(isValid);
    }

    [Fact]
    public async Task ValidateTokenAsync_rejects_an_empty_token()
    {
        var service = CreateService(out _);

        var (isValid, message) = await service.ValidateTokenAsync(UserId, " ", OtpPurpose.WalletPinUpdate);

        Assert.False(isValid);
        Assert.Contains("Invalid token", message);
    }

    [Fact]
    public async Task ValidateTokenAsync_rejects_an_expired_token()
    {
        var service = CreateService(out _);

        var token = await service.GenerateTokenAsync(UserId, OtpPurpose.WalletPinUpdate, expiryMinutes: -1);

        var (isValid, message) = await service.ValidateTokenAsync(UserId, token.Token, OtpPurpose.WalletPinUpdate);

        Assert.False(isValid);
        Assert.Contains("expired", message);
    }

    [Fact]
    public async Task InvalidateTokenAsync_makes_a_used_token_unusable()
    {
        // UpdateWalletPin calls exactly this sequence: validate, spend, invalidate.
        var service = CreateService(out _);
        var token = await service.GenerateTokenAsync(UserId, OtpPurpose.WalletPinUpdate);

        var (beforeUse, _) = await service.ValidateTokenAsync(UserId, token.Token, OtpPurpose.WalletPinUpdate);
        await service.InvalidateTokenAsync(UserId, token.Token, OtpPurpose.WalletPinUpdate);
        var (afterUse, message) = await service.ValidateTokenAsync(UserId, token.Token, OtpPurpose.WalletPinUpdate);

        Assert.True(beforeUse);
        Assert.False(afterUse);
        Assert.False(string.IsNullOrWhiteSpace(message));
    }

    [Fact]
    public async Task GenerateTokenAsync_replaces_the_previous_token_for_the_same_purpose()
    {
        var service = CreateService(out _);

        var first = await service.GenerateTokenAsync(UserId, OtpPurpose.WalletPinUpdate);
        var second = await service.GenerateTokenAsync(UserId, OtpPurpose.WalletPinUpdate);

        var (firstStillValid, _) = await service.ValidateTokenAsync(UserId, first.Token, OtpPurpose.WalletPinUpdate);
        var (secondValid, _) = await service.ValidateTokenAsync(UserId, second.Token, OtpPurpose.WalletPinUpdate);

        Assert.False(firstStillValid);
        Assert.True(secondValid);
    }

    [Fact]
    public async Task GenerateTokenAsync_requires_a_user_id()
    {
        var service = CreateService(out _);

        await Assert.ThrowsAsync<BaseException>(
            () => service.GenerateTokenAsync(string.Empty, OtpPurpose.WalletPinUpdate));
    }
}
