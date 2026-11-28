namespace Lernkicker.Client.Services;

/// <summary>
/// How the hands of the clock to set (ClockFace) move. Angles are degrees, 0 at the 12, clockwise. The long hand takes
/// the short one along like a real clock: turning it past the 12 moves the hour on (or back).
/// </summary>
public static class ClockHands
{
    public static double MinuteAngle(int minute) => minute * 6;

    public static double HourAngle(int hour, int minute) => (hour % 12 + minute / 60.0) * 30;

    /// <summary>Which hand a touch grabs: the one pointing closest; when both are close, the outer part of the face is the long hand.</summary>
    public static bool GrabsMinuteHand(int hour, int minute, double angle, double distance)
    {
        var toMinute = Gap(angle, MinuteAngle(minute));
        var toHour = Gap(angle, HourAngle(hour, minute));
        return Math.Abs(toMinute - toHour) < 20 ? distance > 55 : toMinute < toHour;
    }

    /// <summary>The time after a hand is dragged to <paramref name="angle"/>; the long hand snaps to <paramref name="snap"/> minutes.</summary>
    public static (int Hour, int Minute) Turn(int hour, int minute, bool minuteHand, double angle, int snap)
    {
        if (minuteHand)
        {
            snap = Math.Max(1, snap);
            var snapped = (int)(Math.Round(angle / 6 / snap) * snap) % 60;
            if (minute >= 45 && snapped < 15)
            {
                hour++;
            }
            else if (minute < 15 && snapped >= 45)
            {
                hour--;
            }

            return Normal(hour, snapped);
        }

        // The short hand stands between the numbers by the minutes, so the hour is where it points minus that part
        return Normal((int)Math.Round(angle / 30 - minute / 60.0), minute);
    }

    /// <summary>The time <paramref name="minutes"/> later (or earlier).</summary>
    public static (int Hour, int Minute) Step(int hour, int minute, int minutes)
    {
        var total = (((hour % 12) * 60 + minute + minutes) % 720 + 720) % 720;
        return Normal(total / 60, total % 60);
    }

    private static (int Hour, int Minute) Normal(int hour, int minute)
    {
        hour = (hour % 12 + 12) % 12;
        return (hour == 0 ? 12 : hour, (minute % 60 + 60) % 60);
    }

    private static double Gap(double a, double b)
    {
        var d = Math.Abs(a - b) % 360;
        return d > 180 ? 360 - d : d;
    }
}
