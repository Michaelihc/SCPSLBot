using SCPSLBot.Warmup;

namespace SCPSLBot.PolicyTests;

public class TourPlaceTests
{
    [Fact]
    public void ThirtyVisitorsCanChooseEitherSideWithoutLosingTheirSeats()
    {
        for (int split = 0; split <= 30; ++split)
        {
            var players = new List<TourPlace>();
            for (int i = 0; i < 30; ++i)
            {
                var place = new TourPlace();
                Assert.True(place.Reserve(players, Activity.Visit));
                players.Add(place);
                Assert.True(place.Reserve(players, i < split ? Activity.Fox : Activity.Guard));
            }
            Assert.False(new TourPlace().Reserve(players, Activity.Visit));
            Assert.Equal(30, players.Select(p => p.Seat).Distinct().Count());
            Assert.Equal(30, players.Select(p => (p.Activity, p.Room, p.Station)).Distinct().Count());
            Assert.All(players, p => { Assert.InRange(p.Room, 0, 5); Assert.InRange(p.Station, 0, 4); });
        }
    }

    [Fact]
    public void ReuseAndFullLessonsDoNotDisplaceAnotherPlayer()
    {
        var players = new List<TourPlace>();
        for (int i = 0; i < 30; ++i)
        {
            var place = new TourPlace();
            Assert.True(place.Reserve(players, Activity.Visit));
            players.Add(place);
            Assert.True(place.Reserve(players, Activity.Fox));
        }
        var seats = players.Select(p => p.Seat).ToArray();
        foreach (var player in players.Take(4))
        {
            player.LeavePractice();
            Assert.True(player.Reserve(players, Activity.Controls));
        }
        Assert.False(players[4].Reserve(players, Activity.Controls));
        Assert.Equal(Activity.Fox, players[4].Activity);
        Assert.Equal(4, players[4].Slot);
        Assert.Equal(seats, players.Select(p => p.Seat));
        players.RemoveAt(2);
        var replacement = new TourPlace();
        Assert.True(replacement.Reserve(players, Activity.Visit));
        Assert.Equal(2, replacement.Seat);
        Assert.True(replacement.Reserve(players, Activity.Controls));
        Assert.Equal(2, replacement.Room);
        Assert.Equal(29, players.Last().Slot);
    }

    [Fact]
    public void APartlyOccupiedRoomTakesPriorityOverAnEmptyOne()
    {
        var players = new List<TourPlace>();
        for (int i = 0; i < 6; i++)
        {
            var visitor = new TourPlace();
            Assert.True(visitor.Reserve(players, Activity.Visit));
            players.Add(visitor);
            Assert.True(visitor.Reserve(players, Activity.Guard));
        }
        foreach (var visitor in players.Take(5)) visitor.LeavePractice();
        Assert.True(players[0].Reserve(players, Activity.Guard));
        Assert.Equal(players[5].Room, players[0].Room);
        Assert.NotEqual(players[5].Station, players[0].Station);
    }
}
