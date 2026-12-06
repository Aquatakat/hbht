using System.Buffers;
using System.Numerics;
using System.Text.Json;
using HBHT.Core.Cameras;
using HBHT.Core.Combat;
using HBHT.Core.Physics;
using HBHT.Core.Trek;

namespace HBHT.Core.Recording;

/// <summary>
/// The camera log (docs/systems/cameras.md, the camera recordings): what the camera drawn is doing and everything it has to consider,
/// a JSON line at a time. The runtime writes it as it plays, ten lines a second (<see cref="SessionRecording"/>), and the replay as often
/// as it's asked (<see cref="TapeReplay"/>), from the same code. <see cref="Observe"/> is called every tick, so the speeds and the peaks
/// between lines are the camera's own from tick to tick; <see cref="Write"/> writes a line of the tick just stepped.
/// </summary>
public sealed class CameraLog
{
    /// <summary>How far round the camera the log counts the solid surfaces, and how far round the player the wanderers and actors.</summary>
    public const float WallReach = 2, NearReach = 25;

    /// <summary>The probe that stands for the camera's own body in the sweeps (the enhanced trek camera's radius).</summary>
    public const float ProbeRadius = 0.25f;

    private Vector3? _eye, _aim;
    private Vector3 _velocity;
    private float _acceleration, _yawRate, _pitchRate;
    private float _peakSpeed, _peakAcceleration, _peakYawRate;
    private bool _jumped;
    private int _observed;
    private PlayerInput? _input;

    /// <summary>The camera drawn, and which: a cut-scene's, a battle's drawing's, or trek's; none on the title.</summary>
    public static (Vector3 Position, Vector3 Aim, string Source)? Shown(GameSession session)
    {
        if (session.Title is not null)
            return null;
        if (session.Scene is { } scene)
            return (scene.Camera.Position, scene.Camera.Aim, "cutscene");
        if (session.Drawing is { } drawing)
            return (drawing.Camera.Position, drawing.Camera.Aim, "battle");
        return (session.Trek.Camera.Position, session.Trek.Camera.Aim, "trek");
    }

    /// <summary>
    /// The camera after a tick: its speed and acceleration, and how fast it turns, from the tick before; the fastest of each since the last
    /// line; and whether it jumped (a cut), which the speeds leave out.
    /// </summary>
    public void Observe(GameSession session, PlayerInput? input)
    {
        _observed++;
        if (input is { } read)
            _input = read;
        if (Shown(session) is not var (eye, aim, _))
        {
            _eye = _aim = null;
            return;
        }
        if (_eye is { } lastEye && _aim is { } lastAim)
        {
            var velocity = (eye - lastEye) * 60;
            var (yaw, pitch) = Angles(eye, aim);
            var (lastYaw, lastPitch) = Angles(lastEye, lastAim);
            var yawRate = Wrap(yaw - lastYaw) * 60;
            var pitchRate = (pitch - lastPitch) * 60;
            // A cut moves the camera further in a tick than it ever glides: it's a jump, not a speed.
            if (velocity.Length() > 600 || MathF.Abs(yawRate) > 3600)
                _jumped = true;
            else
            {
                _acceleration = (velocity - _velocity).Length() * 60;
                _velocity = velocity;
                _yawRate = yawRate;
                _pitchRate = pitchRate;
                _peakSpeed = MathF.Max(_peakSpeed, velocity.Length());
                _peakAcceleration = MathF.Max(_peakAcceleration, _acceleration);
                _peakYawRate = MathF.Max(_peakYawRate, MathF.Abs(yawRate));
            }
        }
        _eye = eye;
        _aim = aim;
    }

    /// <summary>The look's yaw (0 along −Z, as <see cref="GameStart.Facing"/>) and pitch above level, in degrees.</summary>
    private static (float Yaw, float Pitch) Angles(Vector3 eye, Vector3 aim)
    {
        var d = aim - eye;
        var flat = MathF.Sqrt(d.X * d.X + d.Z * d.Z);
        return (MathF.Atan2(-d.X, -d.Z) * 180 / MathF.PI, MathF.Atan2(d.Y, flat) * 180 / MathF.PI);
    }

    private static float Wrap(float degrees) => degrees - 360 * MathF.Round(degrees / 360);

    /// <summary>A line of the tick just stepped, <paramref name="tick"/> of segment <paramref name="segment"/>, and the peaks begin again.</summary>
    public string Write(GameSession session, int segment, long tick)
    {
        var buffer = new ArrayBufferWriter<byte>(2048);
        using (var w = new Utf8JsonWriter(buffer))
        {
            w.WriteStartObject();
            w.WriteNumber("seg", segment);
            w.WriteNumber("t", tick);
            w.WriteString("mode", session.Mode.ToString());
            WriteSettings(w, session);
            WriteInput(w);
            WritePlayer(w, session);
            WriteCamera(w, session);
            if (session.Scene is { } scene)
            {
                w.WriteStartObject("scene");
                w.WriteString("script", scene.Runner.Script.Id.ToString());
                w.WriteNumber("actors", scene.Actors.Count);
                w.WriteEndObject();
            }
            if (session.Drawing is { } drawing)
                WriteBattle(w, drawing);
            else if (session.Scene is null && session.Title is null)
            {
                WriteTrek(w, session.Trek);
                WriteWanderers(w, session.Trek);
            }
            w.WriteEndObject();
        }
        _peakSpeed = _peakAcceleration = _peakYawRate = 0;
        _jumped = false;
        return System.Text.Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    private static void WriteSettings(Utf8JsonWriter w, GameSession session)
    {
        w.WriteStartObject("style");
        w.WriteString("trek", session.Trek.CameraStyle.ToString());
        w.WriteString("dialogue", session.Trek.DialogueCamera.ToString());
        if (session.Drawing is { } drawing)
        {
            w.WriteString("battle", drawing.Battle.CombatCamera.Style.ToString());
            w.WriteString("turns", drawing.Turns.ToString());
        }
        w.WriteEndObject();
    }

    /// <summary>
    /// The player's controls as last read: whether he's turning the camera himself (<see cref="PlayerInput.Orbit"/>, which mouse look holds
    /// on every tick), holding it (Camera Hold), and the stick.
    /// </summary>
    private void WriteInput(Utf8JsonWriter w)
    {
        if (_input is not { } i)
            return;
        w.WriteStartObject("input");
        Vec(w, "stick", i.Stick);
        if (i.Orbit)
        {
            w.WriteBoolean("orbit", true);
            Vec(w, "orbitStick", i.OrbitStick);
        }
        if (i.Held)
            w.WriteBoolean("held", true);
        if (i.Free)
            w.WriteBoolean("free", true);
        if (i.Sneak)
            w.WriteBoolean("sneak", true);
        if (i.Aim != Vector2.Zero)
            Vec(w, "aim", i.Aim);
        w.WriteEndObject();
    }

    private static void WritePlayer(Utf8JsonWriter w, GameSession session)
    {
        var player = session.Trek.Player;
        w.WriteStartObject("player");
        Vec(w, "pos", player.Sphere.Position);
        Vec(w, "vel", player.Sphere.Velocity);
        Vec(w, "heading", player.Heading);
        w.WriteNumber("request", player.Request);
        w.WriteBoolean("grounded", player.Grounded);
        // The ground's surface under him (docs/formats/maps.md's surfaces; -1 over none).
        w.WriteNumber("surface", SpherePhysics.GroundSurface(session.Zone.World, player.Sphere.Position) ?? -1);
        w.WriteEndObject();
    }

    private void WriteCamera(Utf8JsonWriter w, GameSession session)
    {
        if (Shown(session) is not var (eye, aim, source))
            return;
        var (yaw, pitch) = Angles(eye, aim);
        w.WriteStartObject("cam");
        w.WriteString("source", source);
        Vec(w, "eye", eye);
        Vec(w, "aim", aim);
        w.WriteNumber("yaw", Round(yaw));
        w.WriteNumber("pitch", Round(pitch));
        w.WriteNumber("aimDist", Round(Vector3.Distance(eye, aim)));
        Vec(w, "vel", _velocity);
        w.WriteNumber("speed", Round(_velocity.Length()));
        w.WriteNumber("accel", Round(_acceleration));
        w.WriteNumber("yawRate", Round(_yawRate));
        w.WriteNumber("pitchRate", Round(_pitchRate));
        w.WriteStartObject("peak");
        w.WriteNumber("speed", Round(_peakSpeed));
        w.WriteNumber("accel", Round(_peakAcceleration));
        w.WriteNumber("yawRate", Round(_peakYawRate));
        w.WriteEndObject();
        if (_jumped)
            w.WriteBoolean("cut", true);
        // The world the camera stands in: trek's collision, or the arena's, which a battle loads into the same.
        var world = session.Zone.World;
        var player = session.Drawing is null ? session.Trek.Player.Sphere.Position : (Vector3?)null;
        if (player is { } at)
        {
            w.WriteNumber("playerDist", Round(Vector3.Distance(eye, at)));
            // Whether a solid surface stands between the lens and the player's chest, as a line of sight.
            w.WriteBoolean("playerHidden", SpherePhysics.Blocked(world, eye, at, 0.05f, skipSeeThrough: true));
        }
        w.WriteBoolean("aimHidden", SpherePhysics.Blocked(world, eye, aim, 0.05f, skipSeeThrough: true));
        var (count, nearest) = SphereCast.Surroundings(world, eye, WallReach, skipSeeThrough: false);
        w.WriteStartObject("walls");
        w.WriteNumber("within", count);
        if (nearest is { } n)
        {
            w.WriteNumber("nearest", Round(n));
            w.WriteBoolean("touching", n <= ProbeRadius);
        }
        // How far the camera could move each way, level, before it touches a wall: eight ways from its own right, round.
        w.WriteStartArray("room");
        var (right, forward) = Flat(aim - eye);
        for (var k = 0; k < 8; k++)
        {
            var angle = k * MathF.PI / 4;
            var way = right * MathF.Cos(angle) + forward * MathF.Sin(angle);
            var room = SpherePhysics.SweepWalls(world, eye, eye + way * 10, ProbeRadius, maxUp: 0.7f);
            w.WriteNumberValue(Round(room ?? 10));
        }
        w.WriteEndArray();
        w.WriteEndObject();
        // In a battle, what the lens takes as solid (docs/battle-camera-design.md, section 8): the nearest drawn solid surface within
        // DrawnReach, whether the eye is under what's drawn, and whether collision stands between the aim and the eye (the eye beyond it,
        // out of the arena's tub).
        if (session.Battle?.Lens is { } lens)
        {
            long tested = 0;
            w.WriteStartObject("drawn");
            w.WriteNumber("nearest", Round(lens.Nearest(eye, DrawnReach, ref tested)));
            if (lens.Under(eye, ref tested))
                w.WriteBoolean("under", true);
            if (SpherePhysics.Blocked(world, aim, eye, 0.05f, skipSeeThrough: false))
                w.WriteBoolean("beyondCollision", true);
            if (Combat.CameraScene.FieldOf(session.Battle) is var (min, max) && (eye.X < min.X || eye.Z < min.Y || eye.X > max.X || eye.Z > max.Y))
                w.WriteBoolean("offField", true);
            // The share of the picture (a 45° lens at 4:3, rays on a 9 × 7 grid) that drawn solid surfaces nearer than PictureReach take.
            var look = Vector3.Normalize(aim - eye);
            var side = Vector3.Cross(look, Vector3.UnitY);
            side = side.LengthSquared() < 1e-8f ? Vector3.UnitX : Vector3.Normalize(side);
            var upward = Vector3.Cross(side, look);
            var (tan, hits) = (MathF.Tan(22.5f * MathF.PI / 180), 0);
            for (var i = 0; i < 9; i++)
            {
                for (var j = 0; j < 7; j++)
                {
                    var ray = Vector3.Normalize(look + side * ((i - 4) / 4f * tan * 4 / 3) + upward * ((j - 3) / 3f * tan));
                    if (lens.Blocked(eye, eye + ray * PictureReach, ref tested))
                        hits++;
                }
            }
            if (hits > 0)
                w.WriteNumber("nearShare", Round(hits / 63f));
            w.WriteEndObject();
        }
        w.WriteEndObject();
    }

    /// <summary>How far the battle log looks for a drawn surface near the eye.</summary>
    private const float DrawnReach = 2;

    /// <summary>How near the lens a drawn surface takes a share of the picture the battle log counts (<c>nearShare</c>).</summary>
    private const float PictureReach = 3;

    /// <summary>The look's right and forward, level and a unit long.</summary>
    private static (Vector3 Right, Vector3 Forward) Flat(Vector3 look)
    {
        var forward = new Vector3(look.X, 0, look.Z);
        forward = forward.LengthSquared() < 1e-8f ? -Vector3.UnitZ : Vector3.Normalize(forward);
        return (new Vector3(-forward.Z, 0, forward.X), forward);
    }

    private static void WriteTrek(Utf8JsonWriter w, TrekLoop trek)
    {
        w.WriteStartObject("trek");
        w.WriteString("cameraMode", trek.Camera.Mode.ToString());
        w.WriteBoolean("cameraHeld", trek.Camera.Held);
        if (trek.Use.CurrentCamera is { } held)
            w.WriteNumber("cameraObject", held.Index);
        Vec(w, "goalEye", trek.Camera.PositionGoal);
        Vec(w, "goalAim", trek.Camera.AimGoal);
        w.WriteNumber("teleporting", trek.Teleporting ? 1 : 0);
        if (trek.Conversation is not null)
            w.WriteBoolean("talking", true);
        if (trek.CameraStyle == CameraStyle.Enhanced)
        {
            var e = trek.EnhancedCamera;
            w.WriteStartObject("enhanced");
            Vec(w, "pivot", e.Pivot);
            w.WriteNumber("arm", Round(e.Arm));
            w.WriteNumber("room", Round(e.Room));
            w.WriteNumber("yaw", Round(e.Yaw));
            w.WriteNumber("pitch", Round(e.Pitch));
            w.WriteNumber("slopePitch", Round(e.SlopePitch));
            w.WriteNumber("yawOff", Round(e.YawOff));
            w.WriteNumber("urgency", Round(e.Urgency));
            w.WriteNumber("conviction", Round(e.Conviction));
            w.WriteNumber("turnCap", Round(e.TurnCap));
            w.WriteNumber("open", Round(e.Open));
            w.WriteNumber("pan", Round(e.Pan));
            w.WriteNumber("tilt", Round(e.Tilt));
            w.WriteNumber("reach", Round(e.Reach));
            w.WriteNumber("steady", Round(e.Steady));
            w.WriteNumber("pathTurn", Round(e.PathTurn));
            Vec(w, "reachPoint", e.ReachPoint);
            w.WriteBoolean("reachHidden", e.ReachHidden);
            w.WriteNumber("sightLean", Round(e.SightLean));
            Vec(w, "travel", e.Travel);
            w.WriteBoolean("waiting", e.Waiting);
            w.WriteNumber("cuts", e.Cuts);
            var arrival = e.Arrival;
            w.WriteStartObject("arrival");
            w.WriteString("kind", arrival.Kind.ToString());
            w.WriteNumber("off", Round(arrival.Off));
            w.WriteNumber("arm", Round(arrival.Arm));
            w.WriteBoolean("reached", arrival.Reached);
            w.WriteBoolean("close", arrival.Close);
            w.WriteEndObject();
            w.WriteNumber("turnPlan", Round(e.TurnPlan));
            w.WriteNumber("turnPlanned", e.TurnPlanned);
            w.WriteNumber("whisker", Round(e.WhiskerPush));
            w.WriteNumber("wedge", Round(e.WedgePush));
            w.WriteNumber("wedgeSide", e.WedgeSide);
            w.WriteNumber("wedgeCut", Round(e.WedgeCut));
            w.WriteBoolean("wedgeOpen", e.WedgeOpen);
            w.WriteNumber("bareWalls", e.BareWalls);
            w.WriteString("drawnLimit", e.DrawnLimit);
            w.WriteString("fitLimit", e.FitLimit);
            w.WriteNumber("envelope", Round(e.EnvelopeLast));
            var last = e.Last;
            w.WriteStartObject("last");
            w.WriteBoolean("cut", last.Cut);
            w.WriteBoolean("sightCapped", last.SightCapped);
            w.WriteNumber("shortened", Round(last.Shortened));
            w.WriteNumber("whisker", Round(last.Whisker));
            w.WriteNumber("lean", Round(last.Lean));
            w.WriteNumber("off", Round(last.Off));
            w.WriteBoolean("swinging", last.Swinging);
            w.WriteEndObject();
            w.WriteEndObject();
        }
        w.WriteEndObject();
    }

    private static void WriteWanderers(Utf8JsonWriter w, TrekLoop trek)
    {
        var player = trek.Player.Sphere.Position;
        var near = trek.Wanderers.All
            .Select(x => (Wanderer: x, Distance: Vector3.Distance(x.Body.Sphere.Position, player)))
            .Where(x => x.Distance <= NearReach)
            .OrderBy(x => x.Distance)
            .ToList();
        if (near.Count == 0)
            return;
        w.WriteStartArray("wanderers");
        foreach (var (wanderer, distance) in near)
        {
            w.WriteStartObject();
            w.WriteString("entity", wanderer.Party.Entity.ToString());
            w.WriteNumber("object", wanderer.Party.Index);
            Vec(w, "pos", wanderer.Body.Sphere.Position);
            w.WriteNumber("dist", Round(distance));
            if (wanderer.Talks)
                w.WriteBoolean("talks", true);
            if (wanderer.Chasing)
                w.WriteBoolean("chasing", true);
            w.WriteEndObject();
        }
        w.WriteEndArray();
    }

    private static void WriteBattle(Utf8JsonWriter w, BattleDrawing drawing)
    {
        var battle = drawing.Battle;
        w.WriteStartObject("battle");
        if (battle.Current is { } current)
        {
            w.WriteStartObject("turn");
            w.WriteNumber("slot", current.Slot);
            w.WriteString("name", current.Sheet.Name);
            w.WriteBoolean("party", current.Party);
            w.WriteBoolean("controlled", current.Controlled);
            w.WriteEndObject();
        }
        w.WriteBoolean("takesPresses", drawing.TakesPresses);
        w.WriteStartArray("combatants");
        foreach (var c in battle.Combatants)
        {
            if (c.Gone)
                continue;
            w.WriteStartObject();
            w.WriteNumber("slot", c.Slot);
            w.WriteString("name", c.Sheet.Name);
            if (c.Party)
                w.WriteBoolean("party", true);
            if (c.Hostile)
                w.WriteBoolean("hostile", true);
            if (c.Controlled)
                w.WriteBoolean("controlled", true);
            Vec(w, "cell", c.Cell);
            Vec(w, "pos", c.Body.Sphere.Position);
            if (c.Engaged)
                w.WriteBoolean("engaged", true);
            if (c.Fleeing)
                w.WriteBoolean("fleeing", true);
            w.WriteEndObject();
        }
        w.WriteEndArray();
        if (drawing.Enhanced is { } enhanced)
        {
            w.WriteStartObject("enhanced");
            w.WriteString("kind", enhanced.Kind);
            w.WriteString("status", enhanced.Status);
            var goal = enhanced.Goal;
            w.WriteStartObject("goal");
            Vec(w, "aim", goal.Aim);
            w.WriteNumber("yaw", Round(goal.Yaw));
            w.WriteNumber("pitch", Round(goal.Pitch));
            w.WriteNumber("distance", Round(goal.Distance));
            w.WriteEndObject();
            if (enhanced.Target is { } target)
                w.WriteNumber("target", target.Slot);
            w.WriteBoolean("panning", enhanced.Panning);
            w.WriteBoolean("released", enhanced.Released);
            w.WriteBoolean("walking", enhanced.Walking);
            w.WriteBoolean("staging", enhanced.Staging);
            w.WriteBoolean("holding", enhanced.Holding);
            w.WriteNumber("cuts", enhanced.Cuts);
            var intent = enhanced.Intent;
            w.WriteStartArray("subjects");
            foreach (var s in intent.Subjects)
            {
                w.WriteStartArray();
                w.WriteNumberValue(Round(s.At.X));
                w.WriteNumberValue(Round(s.At.Y));
                w.WriteNumberValue(Round(s.At.Z));
                w.WriteNumberValue(Round(s.Radius));
                w.WriteNumberValue(Round(s.Weight));
                w.WriteEndArray();
            }
            w.WriteEndArray();
            w.WriteEndObject();
        }
        if (drawing.Turns == CombatTurns.StartEarly)
        {
            w.WriteString("director", drawing.Director.Status);
            WriteDirector(w, drawing);
            if (drawing.Director.Tuning.Planner != 0)
            {
                WriteDriver(w, drawing.Director.Driver);
                WriteFollow(w, drawing.Director.Follow);
            }
        }
        w.WriteEndObject();
    }

    /// <summary>
    /// Start Early's director, field by field: each body where it's drawn (the run-ahead battle's are <c>combatants[].pos</c>), the beats
    /// held, the walkers and whether each matters, the action led with, whether the player has control or watches, the framing's word and
    /// why it last moved, and the watch's drift.
    /// </summary>
    private static void WriteDirector(Utf8JsonWriter w, BattleDrawing drawing)
    {
        var director = drawing.Director;
        var composer = drawing.Composer;
        w.WriteStartObject("drawn");
        w.WriteNumber("tick", composer.Drawn);
        w.WriteString("has", composer.Live is not null ? "control" : director.Watching ? "watching" : "neither");
        if (director.Lead is { } lead)
        {
            w.WriteNumber("lead", lead.Index);
            if (lead.Current is { } who)
                w.WriteNumber("leadSlot", who.Slot);
        }
        w.WriteString("framed", director.Framed);
        if (director.Camera.Intent.Moved is { } moved)
        {
            w.WriteString("moved", moved.Why);
            w.WriteNumber("movedAgo", moved.Ago);
        }
        w.WriteStartArray("bodies");
        foreach (var b in drawing.Frame.Bodies)
        {
            w.WriteStartObject();
            w.WriteNumber("slot", b.Combatant.Slot);
            Vec(w, "pos", b.Centre);
            Vec(w, "heading", b.Heading);
            w.WriteEndObject();
        }
        w.WriteEndArray();
        w.WriteStartArray("beats");
        foreach (var (f, n) in director.Beats)
        {
            w.WriteStartObject();
            w.WriteNumber("action", f.Beat.Action.Index);
            if (f.Beat.Source is { } source)
                w.WriteNumber("actor", source.Slot);
            w.WriteNumber("target", f.Beat.Subject.Slot);
            w.WriteString("kind", f.Beat.Kind.ToString());
            // Ticks till it strikes, or, 0 or less, since.
            w.WriteNumber("in", n);
            w.WriteEndObject();
        }
        w.WriteEndArray();
        w.WriteStartArray("walkers");
        for (var i = 0; i < director.Walkers.Count; i++)
        {
            w.WriteStartObject();
            Vec(w, "at", director.Walkers[i].At);
            w.WriteBoolean("matters", i < director.WalkersMatter.Count && director.WalkersMatter[i]);
            w.WriteEndObject();
        }
        w.WriteEndArray();
        var camera = director.Camera;
        w.WriteStartObject("watch");
        w.WriteBoolean("on", camera.Watching);
        w.WriteNumber("driftRate", Round(camera.DriftRate * 180 / MathF.PI));
        w.WriteNumber("driftAngle", Round(camera.DriftAngle * 180 / MathF.PI));
        // The move the watch makes (orbit, push or pan), its way round and its rate; null outside the watch.
        if (camera.MoveShown is { } move)
        {
            w.WriteStartObject("move");
            w.WriteString("kind", move.Kind.ToString().ToLowerInvariant());
            w.WriteNumber("sign", move.Sign);
            w.WriteNumber("rate", Round(move.Rate));
            w.WriteBoolean("chosen", director.Stop?.Move is not null);
            w.WriteEndObject();
        }
        w.WriteNumber("plannedYaw", Round(camera.Planned.Yaw));
        // The stop featured (what kind, which bodies, its mark), the next and the ticks till the camera sets off for it, and the travel.
        if (director.Stop is { } stop)
        {
            w.WriteStartObject("stop");
            w.WriteString("kind", stop.Kind);
            w.WriteStartArray("bodies");
            foreach (var name in stop.Names.Distinct())
                w.WriteStringValue(name);
            w.WriteEndArray();
            Vec(w, "mark", stop.Mark);
            w.WriteEndObject();
        }
        if (director.Next is { } next)
        {
            w.WriteStartObject("next");
            w.WriteString("kind", next.Stop.Kind);
            w.WriteStartArray("bodies");
            foreach (var name in next.Stop.Names.Distinct())
                w.WriteStringValue(name);
            w.WriteEndArray();
            Vec(w, "mark", next.Stop.Mark);
            w.WriteNumber("in", next.In);
            w.WriteEndObject();
        }
        w.WriteBoolean("travelling", director.Travelling);
        w.WriteNumber("rise", Round(director.Rise));
        w.WriteEndObject();
        w.WriteEndObject();
    }

    /// <summary>The follow camera (docs/battle-camera-design.md, section 11): whether it has the picture, and its goal, leans and reach.</summary>
    private static void WriteFollow(Utf8JsonWriter w, BattleFollow f)
    {
        w.WriteStartObject("follow");
        w.WriteBoolean("active", f.Active);
        if (f.Active)
        {
            var t = f.Trek;
            w.WriteString("line", f.Line);
            w.WriteBoolean("walking", f.Walking);
            w.WriteNumber("yaw", MathF.Round(t.Yaw, 2));
            w.WriteNumber("yawGoal", MathF.Round(t.YawGoal, 2));
            w.WriteNumber("leanPack", MathF.Round(f.Leaning.Pack, 2));
            w.WriteNumber("leanWalkers", MathF.Round(f.Leaning.Walkers, 2));
            w.WriteNumber("pull", MathF.Round(t.DestinationPull, 3));
            w.WriteNumber("coming", MathF.Round(t.Coming, 3));
            w.WriteNumber("straight", MathF.Round(t.Straightness, 3));
            if (f.PackAt is { } p)
            {
                w.WriteStartArray("packAt");
                w.WriteNumberValue(MathF.Round(p.X, 2));
                w.WriteNumberValue(MathF.Round(p.Z, 2));
                w.WriteEndArray();
            }
            w.WriteNumber("reach", MathF.Round(t.Reach, 2));
            w.WriteNumber("pan", MathF.Round(t.Pan, 2));
        }
        w.WriteEndObject();
    }

    /// <summary>
    /// The chain's driver (docs/battle-camera-design.md, section 10), whenever Planner is on: whether it has the picture, the take shown
    /// (of how many, its move, travelling or in it, its moments, its cost by term), the goal and the pose shown, a plan being made and its
    /// work, and every event since the last line written, which the driver holds till read.
    /// </summary>
    private static void WriteDriver(Utf8JsonWriter w, CameraDriver d)
    {
        w.WriteStartObject("driver");
        w.WriteBoolean("active", d.Active);
        if (d.Active)
        {
            w.WriteString("line", d.Line);
            if (d.Plan is { } plan)
            {
                w.WriteNumber("takes", plan.Takes.Count);
                w.WriteNumber("take", d.Where.Take + 1);
                w.WriteBoolean("travelling", d.Where.Travelling);
                w.WriteBoolean("landing", d.Landing);
                w.WriteNumber("lagYaw", Round(d.Lag.Yaw));
                w.WriteNumber("lagAim", Round(d.Lag.Aim));
                if (d.Where.Take >= 0 && d.Where.Take < plan.Takes.Count)
                {
                    var take = plan.Takes[d.Where.Take];
                    w.WriteString("move", take.Take.Move.ToString());
                    w.WriteNumber("first", take.First + 1);
                    w.WriteNumber("last", take.Last + 1);
                    w.WriteNumber("cost", Round(take.Judgement.Cost));
                    w.WriteStartObject("terms");
                    // A term may come more than once (a subject unseen at each tick judged): summed by name, so a name is written once.
                    foreach (var term in take.Judgement.Terms.GroupBy(x => x.Name))
                        w.WriteNumber(term.Key, Round(term.Sum(x => x.Cost)));
                    w.WriteEndObject();
                }
            }
            DriverShot(w, "goal", d.Goal);
            DriverShot(w, "shown", d.Shown);
            if (d.Making is { } making)
            {
                w.WriteStartObject("making");
                w.WriteString("why", making.Why.ToString());
                w.WriteNumber("began", making.Began);
                w.WriteEndObject();
            }
        }
        w.WriteNumber("plans", d.Plans);
        w.WriteNumber("cuts", d.Cuts);
        w.WriteStartArray("events");
        // The driver's log is asked for on the battle's first line, which its intro puts before any sequence: what it noted since.
        foreach (var e in (d.Log ??= new CameraDriverLog()).TakeEvents())
            w.WriteStringValue(e);
        w.WriteEndArray();
        w.WriteEndObject();
    }

    private static void DriverShot(Utf8JsonWriter w, string name, Shot s)
    {
        w.WriteStartObject(name);
        Vec(w, "aim", s.Aim);
        w.WriteNumber("yaw", Round(s.Yaw * 180 / MathF.PI));
        w.WriteNumber("pitch", Round(s.Pitch * 180 / MathF.PI));
        w.WriteNumber("distance", Round(s.Distance));
        w.WriteEndObject();
    }

    private static float Round(float value) => MathF.Round(value, 3);

    private static void Vec(Utf8JsonWriter w, string name, Vector3 v)
    {
        w.WriteStartArray(name);
        w.WriteNumberValue(Round(v.X));
        w.WriteNumberValue(Round(v.Y));
        w.WriteNumberValue(Round(v.Z));
        w.WriteEndArray();
    }

    private static void Vec(Utf8JsonWriter w, string name, Vector2 v)
    {
        w.WriteStartArray(name);
        w.WriteNumberValue(Round(v.X));
        w.WriteNumberValue(Round(v.Y));
        w.WriteEndArray();
    }
}
