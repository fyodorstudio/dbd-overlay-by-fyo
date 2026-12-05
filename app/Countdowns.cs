using System;
using System.Diagnostics;

namespace OverlayConfig;

[Flags]
internal enum TimerTargets
{
    Endurance = 1,
    Strike = 2,
    Both = Endurance | Strike
}

internal readonly record struct TimerFrame(double ElapsedFraction, int SecondsLeft)
{
    public bool IsActive => SecondsLeft > 0;
}

internal sealed class Countdowns
{
    private Entry endurance;
    private Entry strike;

    public void Start(TimerTargets targets, int enduranceSeconds, int strikeSeconds, long now)
    {
        if ((targets & TimerTargets.Endurance) != 0)
            endurance = new Entry(now, enduranceSeconds);
        if ((targets & TimerTargets.Strike) != 0)
            strike = new Entry(now, strikeSeconds);
    }

    public (TimerFrame Endurance, TimerFrame Strike) Sample(long now) =>
        (endurance.Sample(now), strike.Sample(now));

    public void Reset()
    {
        endurance = default;
        strike = default;
    }

    private readonly record struct Entry(long StartedAt, int Duration)
    {
        public TimerFrame Sample(long now)
        {
            if (Duration == 0)
                return new TimerFrame(1, 0);

            double elapsed = Math.Max(0, Stopwatch.GetElapsedTime(StartedAt, now).TotalSeconds);
            return new TimerFrame(Math.Min(1, elapsed / Duration),
                (int)Math.Ceiling(Math.Max(0, Duration - elapsed)));
        }
    }
}
