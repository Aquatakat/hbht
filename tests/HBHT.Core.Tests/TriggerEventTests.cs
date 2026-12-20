using HBHT.Core.Events;
using HBHT.Plugins.Forms;

namespace HBHT.Core.Tests;

/// <summary>The events an editor offers a trigger (<see cref="TriggerEvents"/>), which the plugins' library lists as it can't see the core, are those the core fires.</summary>
public sealed class TriggerEventTests
{
    [Fact]
    public void EveryEventTheCoreFiresIsOffered() =>
        Assert.Equal(GameEvents.All.Order(StringComparer.Ordinal), TriggerEvents.All.Select(e => e.Name).Order(StringComparer.Ordinal));
}
