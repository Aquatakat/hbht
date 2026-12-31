using HBHT.Plugins.Records;

namespace HBHT.Plugins.Forms;

/// <content>A battle's screen and its held menus.</content>
public static partial class MenuBeginnings
{
    private static IReadOnlyList<MenuBeginning> Battles =>
    [
        new("fight", MenuKind.Battle, "A battle: the party along the foot, and the enemies along the top", "Names over bars that glide, the log in a box of its own, and the radar in a corner.", """
            {
              "hud": { "parent": "screen", "width": "100%", "height": "100%" },
              "enemies": { "parent": "hud", "at": [0.5, 0], "y": 12, "stack": "Row", "rows": { "bind": "enemies", "as": "enemy" } },
              "enemy": { "parent": "enemies", "width": 58, "margin": { "left": 3, "right": 3 }, "stack": "Column", "gap": 1, "visible": { "bind": "enemy.fighting" } },
              "enemy_name": { "parent": "enemy", "width": "fill", "text": "{enemy.name}", "ellipsis": true, "look": "aidyn:menulook/popup_message", "ink": { "color": { "bind": "enemy.mark", "stops": [["Nothing", [225, 225, 225, 255]], ["CanAttack", [120, 220, 120, 255]], ["CanCast", [225, 120, 120, 255]], ["Attacked", [0, 255, 0, 255]], ["Cast", [255, 60, 60, 255]]] } } },
              "enemy_bar": { "parent": "enemy", "order": 1, "width": "fill", "height": 4, "fill": [0, 0, 0, 200] },
              "enemy_health": { "parent": "enemy_bar", "width": { "bind": "enemy.health", "stops": [[0, "0%"], [1, "100%"]] }, "height": "100%", "glide": 20, "ease": "Out", "fill": [200, 60, 50, 255] },
              "party": { "parent": "hud", "order": 1, "at": [0.5, 1], "y": -10, "stack": "Row", "gap": 6, "rows": { "bind": "party", "as": "ally" } },
              "ally": { "parent": "party", "width": 58, "stack": "Column", "gap": 1, "opacity": { "bind": "ally.down", "stops": [[0, 1], [1, 0.4]] } },
              "ally_name": { "parent": "ally", "width": "fill", "text": "{ally.name}", "ellipsis": true, "look": "aidyn:menulook/popup_message", "ink": { "color": { "bind": "ally.turn", "stops": [[0, [225, 225, 225, 255]], [1, [255, 210, 90, 255]]] } } },
              "ally_bar": { "parent": "ally", "order": 1, "width": "fill", "height": 4, "fill": [0, 0, 0, 200] },
              "ally_health": { "parent": "ally_bar", "width": { "bind": "ally.health", "stops": [[0, "0%"], [1, "100%"]] }, "height": "100%", "glide": 20, "ease": "Out", "fill": { "bind": "ally.health", "stops": [[0, [220, 40, 40, 255]], [1, [70, 190, 80, 255]]] } },
              "ally_points": { "parent": "ally", "order": 2, "text": "{ally.health.now} / {ally.health.most}", "look": "aidyn:menulook/popup_message" },
              "log": { "parent": "hud", "order": 2, "at": [0, 1], "x": 14, "y": -56, "width": 190, "padding": { "left": 6, "top": 4, "right": 6, "bottom": 4 }, "look": "aidyn:menulook/popup_box" },
              "line": { "parent": "log", "width": "fill", "text": "{line}", "wrap": true, "look": "aidyn:menulook/popup_message" },
              "radar": { "parent": "hud", "order": 3, "at": [1, 1], "x": -14, "y": -56, "width": 60, "height": 60, "visible": { "bind": "radar" } },
              "bodies": { "parent": "radar", "width": "100%", "height": "100%", "rows": { "bind": "bodies", "as": "body" } },
              "body": { "parent": "bodies", "at": [0.5, 0.5], "width": 3, "height": 3, "orbit": { "angle": { "bind": "body.bearing" }, "radius": { "bind": "body.distance", "stops": [[0, 0], [40, 28]] } }, "fill": { "bind": "body.side", "stops": [["Middle", [255, 210, 90, 255]], ["Party", [70, 190, 80, 255]], ["Others", [220, 40, 40, 255]]] } }
            }
            """),
    ];

    private static IReadOnlyList<MenuBeginning> BattleMenus =>
    [
        new("held", MenuKind.BattleMenu, "A battle's held menu: a box with the list in it", "What there is to choose in a list that scrolls, each in the colour of what it is.", """
            {
              "box": { "parent": "screen", "at": [0.5, 0.5], "padding": { "left": 8, "top": 6, "right": 8, "bottom": 6 }, "look": "aidyn:menulook/popup_box" },
              "rows": { "parent": "box", "width": 150, "maxHeight": 110, "stack": "Column", "gap": 3, "rows": { "bind": "rows", "as": "row" }, "scroll": { "ticks": 6, "carriesCursor": true }, "ease": "Out" },
              "row": { "parent": "rows", "width": "fill", "stack": "Row", "gap": 4, "align": [0, 0.5], "press": "accept" },
              "picture": { "parent": "row", "width": 16, "height": 16, "image": { "bind": "row.picture" } },
              "name": { "parent": "row", "order": 1, "width": "fill", "text": "{row.text}", "ellipsis": true, "look": "aidyn:menulook/popup_answer", "ink": { "color": { "bind": "row.kind", "stops": [["Skill", [90, 170, 255, 255]], ["Spell", [255, 130, 130, 255]], ["Potion", [110, 220, 110, 255]], ["ItemSpell", [230, 220, 90, 255]]] } } }
            }
            """),
    ];
}
