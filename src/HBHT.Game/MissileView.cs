using HBHT.Core.Combat;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Game;

/// <summary>Draws an arrow, thrown weapon or flask in flight (<see cref="MissileFlight"/>), its scene at its place on its arc, turned as it is.</summary>
public partial class MissileView : Node3D
{
    private readonly Models _models;
    private readonly Dictionary<MissileFlight, Node3D?> _flying = [];

    public MissileView(Models models)
    {
        _models = models;
        Name = "Missile";
    }

    /// <summary>
    /// An arrow, thrown weapon or flask leaves (<see cref="MissileLaunched"/>): its scene is made. Under Start Early another action's may
    /// still be flying (Start Early), so each flight has its own.
    /// </summary>
    public void Launch(MissileFlight flight)
    {
        Land(flight);
        var scene = _models.Instantiate(flight.Scene);
        _flying[flight] = scene;
        if (scene is not null)
            AddChild(scene);
    }

    /// <summary>It has landed (<see cref="MissileLanded"/>): its scene goes.</summary>
    public void Land(MissileFlight flight)
    {
        if (_flying.Remove(flight, out var scene))
            scene?.QueueFree();
    }

    /// <summary>Draws each flight where the battle's recording has it on its arc on the tick drawn.</summary>
    public void Sync(IReadOnlyList<DrawnMissile> drawn)
    {
        foreach (var flight in drawn)
        {
            if (_flying.GetValueOrDefault(flight.Flight) is not { } scene)
                continue;
            // The rotation's rows are where the scene's axes go, Godot's basis's columns.
            var r = flight.Rotation;
            var basis = new Basis(new Vector3(r.M11, r.M12, r.M13), new Vector3(r.M21, r.M22, r.M23), new Vector3(r.M31, r.M32, r.M33));
            scene.Transform = new Transform3D(basis.Scaled(Vector3.One * flight.Scale), flight.Drawn.ToGodot());
        }
    }
}
