using HBHT.Core.Characters;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Playthrough;

public sealed partial class Playthrough
{
    /// <summary>
    /// A map object a visit may go out of the way to: in the player's map set, within <paramref name="reach"/> of him as the crow flies
    /// (<see cref="WorldGraph.PositionOf"/>, where it's placed), and its own gates open.
    /// </summary>
    private bool Near(RecordId id, MapObject o, Place here, float reach) =>
        Graph.PositionOf(id) is { } at && at.MapSet == here.MapSet && System.Numerics.Vector3.Distance(at.Feet, here.Feet) <= reach
        && !WorldGraph.ObjectGates(id, o).Any(g => g.Closed(Game.Flags));

    /// <summary>Whether the world graph's route to a map object is within 1.5 times a visit's reach.</summary>
    private bool RoutedWithin(Place here, RecordId id, float reach) =>
        Graph.Route(Game, here, id) is { Route: { } route } && route.Length <= reach * 1.5f;

    // Trainers.

    /// <summary>
    /// After a step done, a trainer within <see cref="RunOptions.TrainerReach"/> of walking from where it left the player, whose own gates
    /// are open, and who teaches something a member's build wants that the experience and gold (less the reserve) can pay for, is
    /// walked up to and trained with. A trainer isn't visited again until the party has more experience to spend than when it last was.
    /// </summary>
    private void VisitTrainer()
    {
        if (!Host.PlayerHasControl || Here() is not { } here)
            return;
        var party = Game.Party;
        var exp = (uint)party.Members.Sum(m => m.SpendableExp);
        var gold = party.Gold > Options.TrainerGoldReserve ? party.Gold - Options.TrainerGoldReserve : 0;
        foreach (var (id, entity) in _trainers)
        {
            if (_trained.TryGetValue(entity, out var at) && exp <= at)
                continue;
            if (Model.Plugins.Get<ChunkRecord>(ChunkRecord.ChunkOf(id)).Object(id) is not { } o || !Near(id, o, here, Options.TrainerReach))
                continue;
            // One with no sheet teaches from the one it trains as; with neither, as Fyrsil (0x140D at Overworld Q27/9), it's no trainer.
            if (Model.Plugins.TryGet<EntityRecord>(entity) is not { } record || Trainer.Of(record, Game.Rules, Model.Plugins) is not { } trainer)
                continue;
            if (!party.Members.Any(m => Builds.Next(m, Levelling.Builds, trainer, gold, p => Levelling.Holds(m, p)) is not null))
                continue;
            if (!RoutedWithin(here, id, Options.TrainerReach))
                continue;
            var walk = StepPilot().Run(Host, new PilotStep(id, UseKind.Arrive), Options.StepTicks);
            if (!walk.Done || !Host.PlayerHasControl)
                return;
            var bought = Levelling.Train(Host, trainer);
            _trained[entity] = (uint)Game.Party.Members.Sum(m => m.SpendableExp);
            foreach (var b in bought)
                Report.Purchases.Add(b.ToString());
            Trainings++;
            Progress?.Invoke($"     trained with {record.Name} at {id}: {bought.Count} bought");
            return;
        }
    }

    /// <summary>
    /// After a step done, a shop within <see cref="RunOptions.ShopReach"/> of walking from where it left the player, whose keeper's
    /// conversation has a way to it that can be taken now, and whose stock has something better than the party has of its kind
    /// (<see cref="Outfitting.Gain"/>) within the gold less its reserve, is walked up to and talked to by that way; the shop policy buys
    /// (<see cref="Outfitting.Shopping"/>), and the pilot's dressing puts it on. A shop isn't visited again until the party has more gold
    /// than when it last was.
    /// </summary>
    private void VisitShop()
    {
        if (!Host.PlayerHasControl || Here() is not { } here)
            return;
        var party = Game.Party;
        if (party.Gold <= Outfitting.GoldReserve)
            return;
        var gold = party.Gold - Outfitting.GoldReserve;
        var catalog = party.Inventory.Catalog;
        PlanState? state = null;
        foreach (var (id, actions) in _shops)
        {
            if (_shopped.TryGetValue(id, out var at) && party.Gold <= at)
                continue;
            if (Model.Plugins.Get<ChunkRecord>(ChunkRecord.ChunkOf(id)).Object(id) is not NpcObject npc || !Near(id, npc, here, Options.ShopReach)
                || Items.Shop.For(Model.Plugins.All<ShopRecord>(RecordTypes.Shop), npc.Entity) is not { } shop
                || !shop.Stock.Any(s => catalog[s.Item] is var item && item.Price * 3 / 2 <= gold && Outfitting.Gain(party, item) > Outfitting.Least))
                continue;
            state ??= PlanState.From(Model, Game);
            if (actions.FirstOrDefault(state.CanDo) is not { } action
                || StepTranslation.Translate(action, Model, Game, Graph) is not { Step: { } step, Unmet.Count: 0 })
                continue;
            if (!RoutedWithin(here, id, Options.ShopReach))
                continue;
            _shopped[id] = party.Gold;
            var bought = Outfitting.Bought.Count;
            Outfitting.Shopping = true;
            try
            {
                StepPilot().Run(Host, step with { Expect = [] }, Options.StepTicks);
            }
            finally
            {
                Outfitting.Shopping = false;
            }
            foreach (var b in Outfitting.Bought.Skip(bought))
                Report.Purchases.Add($"bought {b}");
            Shops++;
            Progress?.Invoke($"     shopped with {Name(npc.Entity)} at {id}: {Outfitting.Bought.Count - bought} bought");
            return;
        }
    }

    /// <summary>How many times a shop was visited.</summary>
    public int Shops { get; private set; }

    /// <summary>How many times a trainer was visited.</summary>
    public int Trainings { get; private set; }

    /// <summary>How many times the party went out to camp from ground it can't camp on (<see cref="GoRest"/>).</summary>
    public int RestTrips { get; private set; }

    /// <summary>The step a rest trip was last tried at: one a step at most.</summary>
    private int _restTripAt = -1;

    /// <summary>
    /// The party hurt (<see cref="Resting.Hurt"/>) where the ground won't let it camp is walked out through the nearest door of the map set
    /// it's in whose far side lets it and has a way back to the door, and camps there, until it isn't hurt (at most <see cref="MostRestCamps"/> camps), as a player whose
    /// party is worn takes it out to rest. The pilot camps by the way only on ground that lets it, so a party worn in Maxxen, where no
    /// chunk does, went on worn: damage comes off Stamina first, and the thief at 0 couldn't pick a lock again.
    /// </summary>
    internal void GoRest()
    {
        if (_restTripAt == _step || !Host.PlayerHasControl || !Resting.Hurt(Game.Party) || Here() is not { } here
            || Host.Session.Trek is not { } trek || Camps(trek.Chunks.ChunkAt(trek.Player.Sphere.Position)?.Terrain))
            return;
        _restTripAt = _step;
        // Only a door with a way back to it from its far side: a party isn't rested out of where it was going, as the tower's way out.
        var best = Graph.Portals.Where(p => p.FromSet == here.MapSet && ArrivesWhereCamps(p))
            .Select(p => (Portal: p, Route: Graph.Route(Game, here, p.Id).Route)).Where(p => p.Route is not null)
            .OrderBy(p => p.Route!.Length).Select(p => p.Portal)
            .FirstOrDefault(p => Graph.Route(Game, new Place(p.ToSet, p.Arrives), p.Id).Found);
        if (best is null)
            return;
        var walk = StepPilot().Run(Host, new PilotStep(best.Id), Options.StepTicks);
        var camps = 0;
        while (walk.Done && camps < MostRestCamps && Resting.Hurt(Game.Party) && Host.PlayerHasControl && Resting.CampNow(Host))
        {
            camps++;
            Host.RunUntilControl(Options.StepTicks);
        }
        RestTrips++;
        Progress?.Invoke($"     went out through {best.Id} to rest, hurt where the party can't camp: {(walk.Done ? $"camped {camps} times" : walk.Failure.ToString())}");
    }

    /// <summary>How many camps a rest trip makes at most.</summary>
    private const int MostRestCamps = 4;

    private bool Camps(RecordId? terrain) => terrain is { } t && Model.Plugins.TryGet<TerrainRecord>(t) is { Camp: > 0 };

    private bool ArrivesWhereCamps(Portal portal) =>
        Model.Plugins.TryGet<ChunkRecord>(ChunkRecord.ChunkOf(portal.Id)) is { } chunk && chunk.Object(portal.Id) is TeleporterObject { Arrival: { } arrival }
        && Model.Plugins.TryGet<ChunkRecord>(ChunkRecord.ChunkOf(arrival)) is { } there && Camps(there.Terrain);
}
