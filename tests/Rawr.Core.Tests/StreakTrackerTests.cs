using Rawr.Core.Streak;

namespace Rawr.Core.Tests;

public class StreakTrackerTests
{
    private static readonly DateOnly Monday = new(2026, 11, 30);

    [Fact]
    public void ConsecutiveDaysGrow_SameDayCountsOnce()
    {
        var data = new StreakData();
        StreakTracker.RecordActivity(data, Monday);
        StreakTracker.RecordActivity(data, Monday);
        StreakTracker.RecordActivity(data, Monday.AddDays(1));
        StreakTracker.RecordActivity(data, Monday.AddDays(2));
        Assert.Equal(3, data.Current);
        Assert.Equal(3, data.Best);
    }

    [Fact]
    public void ASiestaCoversOneMissedDay()
    {
        var data = new StreakData();
        StreakTracker.RecordActivity(data, Monday);
        StreakTracker.RecordActivity(data, Monday.AddDays(1));

        var spent = StreakTracker.RecordActivity(data, Monday.AddDays(3));

        Assert.Equal(1, spent);
        Assert.Equal(3, data.Current);
        Assert.Equal(0, data.Siestas);
        Assert.Contains(Monday.AddDays(2), data.SiestaDays);
    }

    [Fact]
    public void TooManyMissedDaysResetTheStreak_ButKeepTheBest()
    {
        var data = new StreakData();
        for (var i = 0; i < 4; i++) StreakTracker.RecordActivity(data, Monday.AddDays(i));
        StreakTracker.RecordActivity(data, Monday.AddDays(7));
        Assert.Equal(1, data.Current);
        Assert.Equal(4, data.Best);
        Assert.Equal(2, data.Siestas);
    }

    [Fact]
    public void OneSiestaPerWeek_CappedAtTwo()
    {
        var data = new StreakData();
        StreakTracker.RecordActivity(data, Monday);
        Assert.Equal(1, data.Siestas);
        StreakTracker.RecordActivity(data, Monday.AddDays(7));
        Assert.Equal(StreakTracker.MaxSiestas, data.Siestas);
        StreakTracker.RecordActivity(data, Monday.AddDays(14));
        Assert.Equal(StreakTracker.MaxSiestas, data.Siestas);
    }

    [Fact]
    public void DisplayShowsALostStreakAsZeroBeforeTheNextActivity()
    {
        var data = new StreakData();
        StreakTracker.RecordActivity(data, Monday);
        StreakTracker.RecordActivity(data, Monday.AddDays(1));
        Assert.Equal(2, StreakTracker.DisplayStreak(data, Monday.AddDays(2)));
        Assert.Equal(2, StreakTracker.DisplayStreak(data, Monday.AddDays(3)));
        Assert.Equal(0, StreakTracker.DisplayStreak(data, Monday.AddDays(4)));
    }

    [Fact]
    public void WeekViewMarksEachDay()
    {
        var data = new StreakData();
        StreakTracker.RecordActivity(data, Monday);
        StreakTracker.RecordActivity(data, Monday.AddDays(2));
        var week = StreakTracker.Week(data, Monday.AddDays(3));
        Assert.Equal(
            [StreakDay.Active, StreakDay.Siesta, StreakDay.Active, StreakDay.Today, StreakDay.Future, StreakDay.Future, StreakDay.Future],
            week.Select(d => d.Status));
    }
}
