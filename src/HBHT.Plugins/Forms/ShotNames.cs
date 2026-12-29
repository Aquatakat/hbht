using System.Text.Json.Nodes;

namespace HBHT.Plugins.Forms;

/// <summary>What a composed shot's cast are called in it, which the camera aims at them by and effects are on them by.</summary>
public static class ShotNames
{
    /// <summary>Has the camera's aims at someone, who looks at them, and what's on them or goes to them, go on being so once they're called something else.</summary>
    public static void Follow(JsonObject shot, string was, string now)
    {
        foreach (var key in (shot["camera"]?["path"] as JsonArray ?? []).OfType<JsonObject>())
        {
            if (key["aimAt"] is JsonValue who && who.TryGetValue(out string? text) && text == was)
                key["aimAt"] = now;
        }
        foreach (var look in (shot["cast"] as JsonArray ?? []).OfType<JsonObject>().SelectMany(m => m["looks"] as JsonArray ?? []).OfType<JsonObject>())
        {
            if (look["at"] is JsonValue who && who.TryGetValue(out string? text) && text == was)
                look["at"] = now;
        }
        foreach (var effect in (shot["effects"] as JsonArray ?? []).OfType<JsonObject>())
        {
            foreach (var field in new[] { "on", "toward" })
            {
                if (effect[field] is JsonValue who && who.TryGetValue(out string? text) && text == was)
                    effect[field] = now;
            }
        }
    }
}
