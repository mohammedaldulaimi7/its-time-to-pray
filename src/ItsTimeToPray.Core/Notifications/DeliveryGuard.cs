namespace ItsTimeToPray.Core.Notifications;

/// <summary>
/// Decides whether a delivered prayer alert is still close enough to its
/// prayer moment to ring. Shared by every platform's delivery path — and by
/// the unit tests — so the policy cannot drift apart per platform:
///
/// A clock that jumps makes every pending alarm fire in one burst (the
/// 2026-11-21 incident: the device read 2026-12-01 for a moment and every
/// alert of the next two days fired at once), and the system's broadcast
/// queue can deliver hours late (the 2026-11-23 Maghrib arrived 8 h late).
/// The fire time in the payload tells "Maghrib in 8 minutes" from "Maghrib
/// in two days" — and one rejected delivery is always better than an adhan
/// for a prayer that has not been called yet, or one heard long after.
/// </summary>
public static class DeliveryGuard
{
    /// <summary>Deliveries this early (clock jitter) still belong to the moment.</summary>
    public const long EarlyToleranceMs = 60_000;

    /// <summary>
    /// The latest a delivery may still ring its prayer. Generous enough for
    /// the worst observed BroadcastQueue jam (35 min on 2026-11-21), tight
    /// enough to reject stale wake-ups.
    /// </summary>
    public const long LateToleranceMs = 2 * 60 * 60_000;

    /// <summary>
    /// True when a delivery happening at <paramref name="nowMs"/> belongs to
    /// the prayer moment <paramref name="fireAtMs"/>: no more than
    /// <see cref="EarlyToleranceMs"/> before it and no more than
    /// <see cref="LateToleranceMs"/> after it (both boundaries included).
    /// </summary>
    public static bool IsTimely(long nowMs, long fireAtMs)
    {
        var skew = nowMs - fireAtMs;
        return skew >= -EarlyToleranceMs && skew <= LateToleranceMs;
    }
}
