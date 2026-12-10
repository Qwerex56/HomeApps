using System.Globalization;
using System.Security.Cryptography;

namespace Jarvis.Domain.Automations;

/// <summary>automations 2.10–2.12: the settings of a <c>trigger_schedule</c> node.</summary>
/// <param name="Mode"><c>daily</c>, <c>weekly</c> or <c>interval</c>.</param>
/// <param name="Time">The local <c>HH:mm</c> of a daily or weekly schedule.</param>
/// <param name="Days">The days of a weekly one: <c>mon</c> … <c>sun</c>.</param>
public sealed record ScheduleConfig(
    string Scope, string Mode, string? Time = null, IReadOnlyList<string>? Days = null, int? EveryMinutes = null)
{
    public const string Daily = "daily";
    public const string Weekly = "weekly";
    public const string Interval = "interval";
    public const int MinIntervalMinutes = 5;
    public const int MaxIntervalMinutes = 7 * 24 * 60;

    /// <summary>2.11: a slot missed by this much or more is not made up for.</summary>
    public static readonly TimeSpan CatchUp = TimeSpan.FromMinutes(15);

    private static readonly string[] DayNames = ["sun", "mon", "tue", "wed", "thu", "fri", "sat"];

    public bool IsValid() => Mode switch
    {
        Daily => TryTime(out _),
        Weekly => TryTime(out _) && Days is { Count: > 0 and <= 7 } && Days.All(d => DayNames.Contains(d)),
        Interval => EveryMinutes is >= MinIntervalMinutes and <= MaxIntervalMinutes,
        _ => false,
    };

    /// <summary>
    /// The first slot after <paramref name="after"/>. Daily and weekly slots are local to <paramref name="zone"/>: a time the
    /// clock skips becomes the first one that exists, a repeated one counts the first time only (2.12). Intervals are
    /// counted from the Unix epoch, so they stay the same across restarts.
    /// </summary>
    public DateTimeOffset NextAfter(DateTimeOffset after, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(zone);
        if (Mode == Interval)
        {
            var step = TimeSpan.FromMinutes(EveryMinutes!.Value).Ticks;
            var passed = (after - DateTimeOffset.UnixEpoch).Ticks / step;
            return DateTimeOffset.UnixEpoch.AddTicks((passed + 1) * step);
        }

        TryTime(out var time);
        var first = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(after, zone).DateTime).AddDays(-1);
        for (var date = first; date <= first.AddDays(9); date = date.AddDays(1))
        {
            if (Mode == Weekly && !Days!.Contains(DayNames[(int)date.DayOfWeek]))
            {
                continue;
            }

            var slot = At(date.ToDateTime(time), zone);
            if (slot > after)
            {
                return slot;
            }
        }

        throw new InvalidOperationException("A schedule without a next slot.");
    }

    /// <summary>The newest slot not older than <see cref="CatchUp"/> that is due by now, from <paramref name="due"/> on.</summary>
    public DateTimeOffset? LatestDue(DateTimeOffset due, DateTimeOffset now, TimeZoneInfo zone)
    {
        var from = due.AddTicks(-1) > now - CatchUp ? due.AddTicks(-1) : now - CatchUp;
        DateTimeOffset? latest = null;
        for (var slot = NextAfter(from, zone); slot <= now; slot = NextAfter(slot, zone))
        {
            latest = slot;
        }

        return latest;
    }

    /// <summary>The same slot of the same automation is the same event: UUIDv5, so it never runs twice (2.11).</summary>
    public static Guid SlotId(Guid automationId, DateTimeOffset slot)
    {
        var name = System.Text.Encoding.UTF8.GetBytes(slot.UtcTicks.ToString(CultureInfo.InvariantCulture));
#pragma warning disable CA5350 // UUIDv5 is defined with SHA-1; nothing here is secret.
        var hash = SHA1.HashData([.. automationId.ToByteArray(bigEndian: true), .. name]);
#pragma warning restore CA5350
        hash[6] = (byte)((hash[6] & 0x0F) | 0x50);
        hash[8] = (byte)((hash[8] & 0x3F) | 0x80);
        return new Guid(hash.AsSpan(0, 16), bigEndian: true);
    }

    /// <summary>How long after its slot an automation starts, so that those of one minute do not all start at once.</summary>
    public static TimeSpan Spread(Guid automationId) => TimeSpan.FromSeconds(automationId.ToByteArray(bigEndian: true)[15] % 60);

    private static DateTimeOffset At(DateTime local, TimeZoneInfo zone)
    {
        while (zone.IsInvalidTime(local))
        {
            local = local.AddMinutes(1);
        }

        var offset = zone.IsAmbiguousTime(local) ? zone.GetAmbiguousTimeOffsets(local).Max() : zone.GetUtcOffset(local);
        return new DateTimeOffset(local, offset).ToUniversalTime();
    }

    private bool TryTime(out TimeOnly time) =>
        TimeOnly.TryParseExact(Time, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out time);
}
