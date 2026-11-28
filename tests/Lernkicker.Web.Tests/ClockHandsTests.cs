using Lernkicker.Client.Services;

namespace Lernkicker.Web.Tests;

/// <summary>How the hands of the clock to set move on the child's device (Lernkicker.Client).</summary>
public class ClockHandsTests
{
    [Fact]
    public void The_long_hand_snaps_to_five_minutes() =>
        Assert.Equal((3, 20), ClockHands.Turn(3, 0, true, 118, 5));

    [Fact]
    public void Turning_the_long_hand_past_twelve_moves_the_hour_on() =>
        Assert.Equal((4, 5), ClockHands.Turn(3, 55, true, 31, 5));

    [Fact]
    public void Turning_it_back_past_twelve_moves_the_hour_back() =>
        Assert.Equal((12, 50), ClockHands.Turn(1, 5, true, 300, 5));

    [Fact]
    public void The_short_hand_takes_the_hour_it_points_at_with_the_minutes()
    {
        // At 45 minutes the short hand stands three quarters of the way to the next number
        Assert.Equal((3, 45), ClockHands.Turn(12, 45, false, 112, 5));
        Assert.Equal((12, 0), ClockHands.Turn(5, 0, false, 355, 5));
    }

    [Fact]
    public void Steps_wrap_around_the_clock()
    {
        Assert.Equal((1, 0), ClockHands.Step(12, 0, 60));
        Assert.Equal((11, 55), ClockHands.Step(12, 0, -5));
    }

    [Fact]
    public void A_touch_grabs_the_hand_it_is_closest_to()
    {
        // 3:00: the long hand at 0°, the short one at 90°
        Assert.True(ClockHands.GrabsMinuteHand(3, 0, 10, 40));
        Assert.False(ClockHands.GrabsMinuteHand(3, 0, 80, 80));
        // 12:00: both hands on the 12; inside is the short hand, outside the long one
        Assert.False(ClockHands.GrabsMinuteHand(12, 0, 0, 30));
        Assert.True(ClockHands.GrabsMinuteHand(12, 0, 0, 80));
    }
}
