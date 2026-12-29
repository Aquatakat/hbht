using System.Text.Json.Nodes;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Records;

namespace HBHT.Plugins.Editing;

/// <summary>
/// The actor of a model of a mod's own, made of its animations (docs/formats/animation.md#a-mods-actors): a state for each that's played for something, and the ways between them that the game's own people have. Standing leads to
/// everything at once; a walk or a run goes round for as long as it's asked for, and gives way at once to anything else; and what's done once is done to its end, then stands again.
/// </summary>
internal static class ActorMaking
{
    /// <summary>The state's key for a clip: 0 for standing, where an actor begins, and a name for the rest, so that they're the same ones when the model is brought in again.</summary>
    private static JsonNode KeyOf(RecordId actor, ModelClip clip) => IsIdle(clip) ? 0 : $"{actor.Namespace}:{clip.Key}";

    private static bool IsIdle(ModelClip clip) => clip.For.Contains(Requests.Id(ModelWords.Idle));

    /// <summary>What's put off by nothing but its own end: an attack, a blow taken, a death.</summary>
    private static bool IsWhole(ModelClip clip) => !clip.Repeats && clip.For is [{ Namespace: RecordId.BaseNamespace } first, ..] && (Requests.Number(first) is ModelWords.Cast or (>= ModelWords.Hit and <= ModelWords.Helped) or (>= ModelWords.FirstAttack and <= ModelWords.LastAttack));

    /// <summary>The record, with nothing in it but what the clips say.</summary>
    /// <param name="animationOf">What each clip was brought in as.</param>
    public static JsonObject Make(RecordId actor, RecordId scene, IReadOnlyList<ModelClip> clips, Func<ModelClip, RecordId> animationOf) => new()
    {
        ["id"] = actor.ToString(), ["scene"] = scene.ToString(), ["rootTransform"] = SceneJoints.Root, ["initialState"] = 0,
        ["states"] = new JsonArray([.. clips.Where(c => c.For.Count > 0).OrderByDescending(IsIdle).Select(c => (JsonNode)new JsonObject { ["index"] = KeyOf(actor, c), ["animation"] = animationOf(c).ToString(), ["branches"] = Branches(actor, c, clips) })]),
    };

    private static JsonArray Branches(RecordId actor, ModelClip clip, IReadOnlyList<ModelClip> clips)
    {
        var branches = new JsonArray();
        if (!IsWhole(clip))
        {
            foreach (var (request, to) in clips.SelectMany(c => c.For.Select(r => (Request: r, To: c))).OrderBy(r => r.Request.Namespace != RecordId.BaseNamespace).ThenBy(r => Requests.Number(r.Request)))
            {
                if (IsIdle(to) && !clip.Repeats)
                    continue;
                // What stands goes on standing by itself, and what goes on goes on by a way back to itself.
                if (to == clip && !(clip.Repeats && !IsIdle(clip)))
                    continue;
                branches.Add(Branch(request, to != clip, to));
            }
        }
        if (!IsIdle(clip))
            branches.Add(Branch(null, false, clips.First(IsIdle)));
        return branches;

        JsonNode Branch(RecordId? request, bool interrupts, ModelClip to)
        {
            var branch = new JsonObject { ["chance"] = 100, ["interrupts"] = interrupts, ["state"] = KeyOf(actor, to) };
            if (request is { } r)
                branch.Insert(0, "request", r.ToString());
            return branch;
        }
    }

    /// <summary>A tick of an animation as the share of it that a record says.</summary>
    internal static float Share(int tick, int length) => AnimationShare.Of(tick, length);

    /// <summary>
    /// What of a model is found by measuring it, as an actor's record says it: where its feet come down, and for one that's in place of another, how tall it is and when its blows land. The model's file keeps it, so that what its
    /// author changes in the record is told from what was only measured before.
    /// </summary>
    public static JsonObject Measured(IReadOnlyList<ModelClip> clips, float height)
    {
        var (steps, strikes) = (new JsonObject(), new JsonObject());
        foreach (var clip in clips)
        {
            foreach (var request in clip.For.Where(r => r.Namespace == RecordId.BaseNamespace))
            {
                if (clip.Steps is { } falls && Requests.Number(request) is ModelWords.Walk or ModelWords.Run or ModelWords.Sneak)
                    steps[request.ToString()] = new JsonArray([.. falls.Select(f => (JsonNode)f)]);
                if (clip.Lands is { } lands && Requests.Number(request) is >= ModelWords.FirstAttack and <= ModelWords.LastAttack and not (EntityBody.ShotRequest or EntityBody.ThrowRequest))
                    strikes[request.ToString()] = lands;
            }
        }
        var inPlace = new JsonObject { ["height"] = MathF.Round(height, 2) };
        if (strikes.Count > 0)
        {
            // What most of them have is said once.
            var usual = strikes.GroupBy(s => (float)s.Value!).OrderByDescending(g => g.Count()).First().Key;
            inPlace["strike"] = usual;
            foreach (var same in strikes.Where(s => (float)s.Value! == usual).Select(s => s.Key).ToList())
                strikes.Remove(same);
            if (strikes.Count > 0)
                inPlace["strikes"] = strikes;
        }
        var measured = new JsonObject { ["inPlace"] = inPlace };
        if (steps.Count > 0)
            measured["steps"] = steps;
        return JsonNode.Parse(measured.ToJsonString())!.AsObject();
    }

    /// <summary>Puts what was measured of a model in its actor, but for what its author has changed since it was last measured.</summary>
    /// <param name="record">The actor, which is changed.</param>
    /// <param name="before">What was measured the last time, or null for the first.</param>
    /// <param name="isInPlace">Whether it's in place of another's actor, which only then has anything to say of a body.</param>
    public static void Put(JsonObject record, JsonObject measured, JsonObject? before, bool isInPlace)
    {
        Say(record, "steps", measured["steps"], before?["steps"], before is null);
        if (record["inPlace"] is not JsonObject its)
        {
            if (isInPlace)
                record["inPlace"] = measured["inPlace"]!.DeepClone();
            return;
        }
        foreach (var field in new[] { "height", "strike", "strikes" })
            Say(its, field, measured["inPlace"]![field], before?["inPlace"]?[field], before is null);

        static void Say(JsonObject on, string field, JsonNode? now, JsonNode? was, bool isFirst)
        {
            var isAuthors = isFirst ? on[field] is not null : !JsonNode.DeepEquals(JsonNode.Parse(on[field]?.ToJsonString() ?? "null"), was);
            if (isAuthors)
                return;
            if (now is null)
                on.Remove(field);
            else
                on[field] = now.DeepClone();
        }
    }

    /// <summary>
    /// Puts the poses of a model's fingers in its actor, for each way of holding that the record says none for. What its author has put there of their own stays, and one whose pose has gone from the model goes.
    /// </summary>
    /// <param name="grips">Each way of holding, with what its pose was brought in as.</param>
    public static void PutGrips(JsonObject record, IReadOnlyList<(RecordId Grip, RecordId Animation)> grips, IReadOnlySet<string> gone)
    {
        var all = record["grips"] as JsonArray ?? [];
        foreach (var lost in all.Where(g => gone.Contains(g!["animation"]?.ToString() ?? "")).ToList())
            all.Remove(lost);
        foreach (var (grip, animation) in grips.Where(g => !all.Any(a => a!["grip"]?.ToString() == g.Grip.ToString())))
            all.Add(new JsonObject { ["grip"] = grip.ToString(), ["animation"] = animation.ToString() });
        if (all.Count == 0)
            record.Remove("grips");
        else if (all.Parent is null)
            record["grips"] = all;
    }

    /// <summary>
    /// An actor made before, for the model as it's been brought in again: with states for the animations it hasn't had, and without those whose animation is gone. What its author changed of the others stays.
    /// </summary>
    public static JsonObject Merge(JsonObject was, JsonObject made, IReadOnlySet<string> gone)
    {
        var merged = (JsonObject)was.DeepClone();
        if (merged["states"] is not JsonArray states)
            return made;
        static string Key(JsonNode? key) => key?.ToJsonString() ?? "0";
        var lost = states.Where(s => gone.Contains((string?)s!["animation"] ?? "")).Select(s => Key(s!["index"])).ToHashSet();
        foreach (var state in states.Where(s => lost.Contains(Key(s!["index"]))).ToList())
            states.Remove(state);
        var has = states.Select(s => Key(s!["index"])).ToHashSet();
        var added = made["states"]!.AsArray().Where(s => !has.Contains(Key(s!["index"]))).Select(s => (JsonObject)s!.DeepClone()).ToList();
        var news = added.Select(s => Key(s["index"])).ToHashSet();
        foreach (var state in states.Select(s => s!.AsObject()))
        {
            if (state["branches"] is not JsonArray branches)
                continue;
            foreach (var dead in branches.Where(b => lost.Contains(Key(b!["state"])) && !news.Contains(Key(b["state"]))).ToList())
                branches.Remove(dead);
            // The ways into what's new are those it would have had, ahead of its others.
            var would = made["states"]!.AsArray().FirstOrDefault(s => Key(s!["index"]) == Key(state["index"]))?["branches"] as JsonArray ?? [];
            var asked = branches.Select(b => Key(b!["request"]) + Key(b["state"])).ToHashSet();
            var at = 0;
            foreach (var way in would.Where(b => news.Contains(Key(b!["state"])) && !asked.Contains(Key(b["request"]) + Key(b["state"]))))
            {
                foreach (var old in branches.Where(b => b!["request"] is not null && Key(b["request"]) == Key(way!["request"])).ToList())
                    branches.Remove(old);
                branches.Insert(at++, way!.DeepClone());
            }
        }
        foreach (var state in added.OrderByDescending(s => Key(s["index"]) == "0"))
            states.Insert(Key(state["index"]) == "0" ? 0 : states.Count, state);
        return merged;
    }
}
