using Cantera.Domain.Iam;

namespace Cantera.UnitTests;

/// <summary>
/// IAM-02 as a state machine: five failures lock, the window lapses on its own, and the
/// budget restarts instead of resuming at five. The handler test proves the wiring; this
/// one proves the rule.
/// </summary>
public sealed class UserAccountLockoutTests
{
    private static readonly DateTimeOffset Noon = new(2026, 11, 24, 12, 0, 0, TimeSpan.Zero);

    private static UserAccount AnAccount() => new() { TenantId = Guid.CreateVersion7(), Email = "a@b.test", FullName = "A" };

    [Fact]
    public void Four_failures_leave_the_account_usable()
    {
        var user = AnAccount();

        for (var attempt = 1; attempt <= 4; attempt++)
        {
            user.RegisterFailedAttempt(Noon);
        }

        Assert.Equal(4, user.FailedAttempts);
        Assert.False(user.IsLocked(Noon));
    }

    [Fact]
    public void The_fifth_failure_locks_the_account_for_fifteen_minutes()
    {
        var user = AnAccount();

        for (var attempt = 1; attempt <= UserAccount.MaxFailedAttempts; attempt++)
        {
            user.RegisterFailedAttempt(Noon);
        }

        Assert.True(user.IsLocked(Noon));
        Assert.True(user.IsLocked(Noon.AddMinutes(14)));
        Assert.False(user.IsLocked(Noon.AddMinutes(15)));
    }

    [Fact]
    public void A_lapsed_lock_restarts_the_budget_instead_of_resuming_at_five()
    {
        var user = AnAccount();

        for (var attempt = 1; attempt <= UserAccount.MaxFailedAttempts; attempt++)
        {
            user.RegisterFailedAttempt(Noon);
        }

        var afterWindow = Noon.AddMinutes(16);
        user.RegisterFailedAttempt(afterWindow);

        Assert.Equal(1, user.FailedAttempts);
        Assert.False(user.IsLocked(afterWindow));
    }

    [Fact]
    public void A_valid_sign_in_clears_the_counter_and_the_lock()
    {
        var user = AnAccount();

        for (var attempt = 1; attempt <= UserAccount.MaxFailedAttempts; attempt++)
        {
            user.RegisterFailedAttempt(Noon);
        }

        user.RegisterSuccessfulSignIn();

        Assert.Equal(0, user.FailedAttempts);
        Assert.Null(user.LockedUntil);
        Assert.False(user.IsLocked(Noon));
    }
}
