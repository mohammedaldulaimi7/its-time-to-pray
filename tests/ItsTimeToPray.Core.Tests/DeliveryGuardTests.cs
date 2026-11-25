using ItsTimeToPray.Core.Notifications;
using Xunit;

namespace ItsTimeToPray.Core.Tests;

/// <summary>
/// The delivery guard is the single rule that decides whether a late or
/// early alarm may still ring its prayer. Its boundaries are the contract
/// both delivery paths (service + broadcast fallback) rely on, so every
/// edge is pinned here.
/// </summary>
public class DeliveryGuardTests
{
    private static readonly long FireAt = 1_795_606_684_145; // 2026-11-25 14:38:04.145

    [Fact]
    public void OnTimeDelivery_Rings()
    {
        // The healthy case observed live on 2026-11-25: posted +1.6 s.
        Assert.True(DeliveryGuard.IsTimely(FireAt + 1_600, FireAt));
    }

    [Fact]
    public void ExactlyEarlyBoundary_Rings()
    {
        Assert.True(DeliveryGuard.IsTimely(FireAt - DeliveryGuard.EarlyToleranceMs, FireAt));
    }

    [Fact]
    public void OneMsEarlierThanEarlyBoundary_IsRejected()
    {
        Assert.False(DeliveryGuard.IsTimely(FireAt - DeliveryGuard.EarlyToleranceMs - 1, FireAt));
    }

    [Fact]
    public void ExactlyLateBoundary_Rings()
    {
        Assert.True(DeliveryGuard.IsTimely(FireAt + DeliveryGuard.LateToleranceMs, FireAt));
    }

    [Fact]
    public void OneMsLaterThanLateBoundary_IsRejected()
    {
        Assert.False(DeliveryGuard.IsTimely(FireAt + DeliveryGuard.LateToleranceMs + 1, FireAt));
    }

    [Fact]
    public void ClockJumpBurst_IsRejected()
    {
        // 2026-11-21 incident: a +10 day clock jump made every pending alarm
        // fire at once — each delivery must be rejected, not ring.
        Assert.False(DeliveryGuard.IsTimely(FireAt + 10L * 24 * 60 * 60 * 1000, FireAt));
    }

    [Fact]
    public void DeliveryBeforeThePrayer_IsRejected()
    {
        // A prayer that has not been called yet must never ring: the
        // 2026-11-21 incident rang prayers whose time was days away.
        Assert.False(DeliveryGuard.IsTimely(FireAt - 10 * 60_000, FireAt));
    }
}
