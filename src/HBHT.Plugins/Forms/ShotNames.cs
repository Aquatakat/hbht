using System.Text.Json.Nodes;

namespace HBHT.Plugins.Forms;

/// <summary>What a composed shot's cast are called in it, which the camera aims at them by.</summary>
public static class ShotNames
{
    /// <summary>Has the camera's aims at someone go on being at them once they're called something else.</summary>
    public static void Follow(JsonObject shot, string was, string now)
    {
        foreach (var key in (shot["camera"]?["path"] as JsonArray ?? []).OfType<JsonObject>())
        {
            if (key["aimAt"] is JsonValue who && who.TryGetValue(out string? text) && text == was)
                key["aimAt"] = now;
        }
    }
}
