namespace Rawr.Core.Streak;

public sealed class StreakData
{
    public int Current { get; set; }

    public int Best { get; set; }

    public int Siestas { get; set; } = 1;

    public DateOnly? LastActive { get; set; }

    public DateOnly? LastGrantWeek { get; set; }

    public List<DateOnly> ActiveDays { get; set; } = [];

    public List<DateOnly> SiestaDays { get; set; } = [];
}

public enum StreakDay
{
    Active,
    Siesta,
    Missed,
    Today,
    Future,
}

public static class StreakTracker
{
    public const int MaxSiestas = 2;
    private const int HistoryDays = 14;

    public static int RecordActivity(StreakData data, DateOnly today)
    {
        GrantSiestas(data, today);
        if (data.LastActive == today) return 0;

        var spent = 0;
        if (data.LastActive is not { } last || last > today)
        {
            data.Current = 1;
        }
        else
        {
            var missed = today.DayNumber - last.DayNumber - 1;
            if (missed <= 0)
            {
                data.Current++;
            }
            else if (missed <= data.Siestas)
            {
                data.Siestas -= missed;
                spent = missed;
                for (var i = 1; i <= missed; i++) data.SiestaDays.Add(last.AddDays(i));
                data.Current++;
            }
            else
            {
                data.Current = 1;
            }
        }

        data.LastActive = today;
        data.ActiveDays.Add(today);
        data.Best = Math.Max(data.Best, data.Current);
        Trim(data, today);
        return spent;
    }

    public static int DisplayStreak(StreakData data, DateOnly today)
    {
        if (data.LastActive is not { } last) return 0;
        var missed = today.DayNumber - last.DayNumber - 1;
        return missed <= AvailableSiestas(data, today) ? data.Current : 0;
    }

    public static int AvailableSiestas(StreakData data, DateOnly today)
    {
        var copy = new StreakData { Siestas = data.Siestas, LastGrantWeek = data.LastGrantWeek };
        GrantSiestas(copy, today);
        return copy.Siestas;
    }

    public static IReadOnlyList<(DateOnly Day, StreakDay Status)> Week(StreakData data, DateOnly today)
    {
        var monday = WeekStart(today);
        var days = new List<(DateOnly, StreakDay)>(7);
        for (var i = 0; i < 7; i++)
        {
            var day = monday.AddDays(i);
            StreakDay status;
            if (data.ActiveDays.Contains(day)) status = StreakDay.Active;
            else if (data.SiestaDays.Contains(day)) status = StreakDay.Siesta;
            else if (day == today) status = StreakDay.Today;
            else if (day > today) status = StreakDay.Future;
            else status = StreakDay.Missed;
            days.Add((day, status));
        }

        return days;
    }

    public static DateOnly WeekStart(DateOnly day) => day.AddDays(-(((int)day.DayOfWeek + 6) % 7));

    private static void GrantSiestas(StreakData data, DateOnly today)
    {
        var week = WeekStart(today);
        if (data.LastGrantWeek is not { } granted)
        {
            data.LastGrantWeek = week;
            return;
        }

        var weeks = (week.DayNumber - granted.DayNumber) / 7;
        if (weeks <= 0) return;
        data.Siestas = Math.Min(MaxSiestas, data.Siestas + weeks);
        data.LastGrantWeek = week;
    }

    private static void Trim(StreakData data, DateOnly today)
    {
        var cutoff = today.AddDays(-HistoryDays);
        data.ActiveDays = data.ActiveDays.Where(d => d > cutoff).Distinct().Order().ToList();
        data.SiestaDays = data.SiestaDays.Where(d => d > cutoff).Distinct().Order().ToList();
    }
}
