using System.Globalization;
using System.Text.RegularExpressions;

namespace HBHT.Rom.Tests;

/// <summary>
/// Rule 17 with no enemy on the field (docs/systems/battle-camera.md, section 11): the rats' fight, an ambush, empties its field with
/// reserves to come, and the three openings before they're set down look to the spawn the nearest will take, so the opening after they
/// come barely turns.
/// </summary>
public sealed partial class StartEarlyTests
{
    [Fact]
    public void WithNoEnemyOnTheFieldTheRatsOpeningsLookToWhereTheReservesWillStand()
    {
        var m = PlannerFight("rats");
        var opens = m.Notes.Select(n => Regex.Match(n, @"^event (\d+): (\w+)'s turn opens, the pose chosen turned (-?\d+)°(?:.*looking to (\w+))?"))
            .Where(x => x.Success).ToList();
        var looked = opens.Where(x => x.Groups[4].Success).ToList();
        Assert.True(looked.Count >= 3, $"openings looking to a reserve's spawn: {looked.Count}");
        Assert.All(looked, x => Assert.Equal("good0b", x.Groups[4].Value));
        // The first opening after the reserves come, on them now, turns little: the look was already theirs.
        var last = looked.Max(x => int.Parse(x.Groups[1].Value, CultureInfo.InvariantCulture));
        var next = opens.First(x => int.Parse(x.Groups[1].Value, CultureInfo.InvariantCulture) > last);
        Assert.False(next.Groups[4].Success);
        Assert.True(Math.Abs(int.Parse(next.Groups[3].Value, CultureInfo.InvariantCulture)) < 10, next.Value);
    }
}
