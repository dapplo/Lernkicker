using System.Globalization;
using System.Text.RegularExpressions;

namespace Lernkicker.Domain.Quizzes;

/// <summary>
/// Reading and setting an analog clock. In <see cref="ClockMode.Set"/> the child drags the hands to the time asked;
/// in <see cref="ClockMode.Read"/> the clock shows a time and the child types it. The times are either fixed in the
/// file (<see cref="Times"/>) or drawn anew every round (<see cref="Count"/> times in steps of
/// <see cref="MinuteStep"/> minutes), so practising again means new times. Each time is a part.
/// </summary>
public sealed record ClockExercise : Exercise
{
    public const int DefaultCount = 5;
    public const int MaxCount = 20;
    public const int DefaultMinuteStep = 5;

    /// <summary>The minute steps a file may ask for.</summary>
    public static readonly IReadOnlyList<int> MinuteSteps = [1, 5, 15, 30, 60];

    public ClockMode Mode { get; init; } = ClockMode.Set;

    /// <summary>Fixed times ("H:MM", 12-hour clock); null draws <see cref="Count"/> random times every round.</summary>
    public IReadOnlyList<string>? Times { get; init; }

    /// <summary>How many random times; ignored when <see cref="Times"/> is set.</summary>
    public int? Count { get; init; }

    /// <summary>Random times are multiples of this many minutes: 1, 5, 15 (quarters), 30 (halves) or 60 (full hours).</summary>
    public int MinuteStep { get; init; } = DefaultMinuteStep;

    /// <summary>How the time to set is written: as on a digital clock, in words ("Viertel vor vier"), or both.</summary>
    public ClockPrompt Prompt { get; init; } = ClockPrompt.Both;

    public override int PartCount => Times?.Count ?? Count ?? DefaultCount;

    /// <summary>Minutes the long hand snaps to when dragged: 5, or 1 when a time needs single minutes.</summary>
    public int Snap => Times is { } times
        ? times.All(t => ClockTime.Parse(t) is { } time && time.Minute % 5 == 0) ? 5 : 1
        : MinuteStep % 5 == 0 ? 5 : 1;

    /// <summary>The time asked in part <paramref name="index"/>: the fixed one, else the one the round drew (sent back with the answer).</summary>
    public ClockTime? Asked(int index, string? drawn)
    {
        if (Times is { } times)
        {
            return index < times.Count ? ClockTime.Parse(times[index]) : null;
        }

        // A drawn time comes back from the device: it only counts if this exercise could have drawn it
        return ClockTime.Parse(drawn) is { } time && time.Minute % Math.Max(1, MinuteStep) == 0 ? time : null;
    }

    /// <summary>The times for one round: the fixed ones, or new random ones (no time twice when there are enough).</summary>
    public IReadOnlyList<ClockTime> Round(Random random)
    {
        if (Times is { } times)
        {
            return times.Select(t => ClockTime.Parse(t) ?? new ClockTime(12, 0)).ToList();
        }

        var step = Math.Max(1, MinuteStep);
        var possible = 12 * (60 / step);
        var drawn = new List<ClockTime>();
        while (drawn.Count < PartCount)
        {
            var time = new ClockTime(random.Next(1, 13), random.Next(60 / step) * step);
            if (!drawn.Contains(time) || drawn.Count >= possible)
            {
                drawn.Add(time);
            }
        }

        return drawn;
    }
}

public enum ClockMode
{
    /// <summary>The child drags the hands to show the time asked.</summary>
    Set,

    /// <summary>The clock shows a time, the child types it.</summary>
    Read,
}

public enum ClockPrompt
{
    /// <summary>Words and digits: "Viertel vor vier (3:45)".</summary>
    Both,

    /// <summary>Only as on a digital clock: "3:45".</summary>
    Digital,

    /// <summary>Only in words: "Viertel vor vier" (digits where the language has no words, or for single minutes).</summary>
    Words,
}

/// <summary>A time on the analog clock: <c>Hour</c> 1–12, <c>Minute</c> 0–59.</summary>
public readonly partial record struct ClockTime(int Hour, int Minute)
{
    /// <summary>"3:45".</summary>
    public override string ToString() => $"{Hour}:{Minute:00}";

    /// <summary>
    /// Reads a typed time: "3:45", "03:45", "3.45", "3 45", "15:45" (the clock shows 3:45 as well) and "3:45 Uhr".
    /// Null when it is no time.
    /// </summary>
    public static ClockTime? Parse(string? text)
    {
        if (text is null || TimePattern().Match(text.Trim()) is not { Success: true } match)
        {
            return null;
        }

        var hour = int.Parse(match.Groups["h"].Value, CultureInfo.InvariantCulture);
        var minute = int.Parse(match.Groups["m"].Value, CultureInfo.InvariantCulture);
        return hour > 24 || minute > 59 ? null : new ClockTime(hour % 12 == 0 ? 12 : hour % 12, minute);
    }

    /// <summary>
    /// How the time is said in <paramref name="language"/> (German or English), e.g. "Viertel vor vier" or
    /// "quarter to four"; null for other languages and for times that are not a multiple of five minutes.
    /// </summary>
    public string? Words(string language)
    {
        if (Minute % 5 != 0)
        {
            return null;
        }

        var next = Hour % 12 + 1;
        return language.Split('-')[0].ToLowerInvariant() switch
        {
            "de" => German(next),
            "en" => English(next),
            _ => null,
        };
    }

    /// <summary>The Bavarian way for quarters: "viertel vier" (3:15), "dreiviertel vier" (3:45); null otherwise.</summary>
    public string? Bavarian() => Minute switch
    {
        15 => $"viertel {GermanHours[Hour % 12 + 1]}",
        45 => $"dreiviertel {GermanHours[Hour % 12 + 1]}",
        _ => null,
    };

    private static readonly string[] GermanHours = ["zwölf", "eins", "zwei", "drei", "vier", "fünf", "sechs", "sieben", "acht", "neun", "zehn", "elf", "zwölf"];
    private static readonly string[] EnglishHours = ["twelve", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "eleven", "twelve"];

    private string German(int next)
    {
        var h = GermanHours[Hour];
        var n = GermanHours[next];
        return Minute switch
        {
            0 => Hour == 1 ? "ein Uhr" : $"{h} Uhr",
            5 => $"fünf nach {h}",
            10 => $"zehn nach {h}",
            15 => $"Viertel nach {h}",
            20 => $"zwanzig nach {h}",
            25 => $"fünf vor halb {n}",
            30 => $"halb {n}",
            35 => $"fünf nach halb {n}",
            40 => $"zwanzig vor {n}",
            45 => $"Viertel vor {n}",
            50 => $"zehn vor {n}",
            _ => $"fünf vor {n}",
        };
    }

    private string English(int next)
    {
        var h = EnglishHours[Hour];
        var n = EnglishHours[next];
        return Minute switch
        {
            0 => $"{h} o'clock",
            15 => $"quarter past {h}",
            30 => $"half past {h}",
            45 => $"quarter to {n}",
            < 30 => $"{EnglishMinutes(Minute)} past {h}",
            _ => $"{EnglishMinutes(60 - Minute)} to {n}",
        };
    }

    private static string EnglishMinutes(int minutes) => minutes switch
    {
        5 => "five",
        10 => "ten",
        20 => "twenty",
        _ => "twenty-five",
    };

    [GeneratedRegex(@"^(?<h>\d{1,2})\s*[:.\s]\s*(?<m>\d{2})(\s*(uhr|h|o'clock))?$", RegexOptions.IgnoreCase)]
    private static partial Regex TimePattern();
}
