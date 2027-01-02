using System.Reflection;
using HBHT.Core.Lua;
using HBHT.Plugins.Forms;

namespace HBHT.Cli.Mod;

// The commands, and what help says of them.
internal sealed partial class ModTool
{
    internal static IReadOnlyList<ModVerb> Verbs { get; } =
    [
        // Looking.
        new("find", "<words> [--type item,entity] [--text] [--most 20]", "records by name, text or ID, the likeliest first",
            """
            Looks in records' names, labels and summaries, and for an asset, which has no name, in what uses it. With --text, or where nothing has the words there, it looks in every text the
            records hold: what's said in conversations, descriptions, signs, and the names of ops and effects. Without --type it's every type but mapobject, which near lists by place.
              mod find herb --type item
              mod find "female commoner" --type entity,actor
              mod find mirari --type script --text
              mod find shop.open --type script
            """, (t, a) => t.FindRecords(a)),
        new("links", "<id> [--type shop] [--most 20]", "what names a record, and what it names; for a flag, what sets and reads it",
            """
            Who sells something is the shops that name it, and who uses a model is the entities that name its actor.
              mod links aidyn:item/0x0106 --type shop
              mod links aidyn:flag/978
            """, (t, a) => t.Links(a)),
        new("show", "<id> [path] [--find words] [--all] [--plain]", "a record or a part of one as JSON, with what its links name beside them",
            """
            A long one is told in words, a line for each of its parts, unless --all asks for it whole; --find keeps the parts that have the words. --plain leaves out the names, which are JSON
            comments. Map objects are records here too: aidyn:mapobject/0/I08/12.
              mod show aidyn:entity/0x022F
              mod show aidyn:chunk/0/I08 objects --find npc
              mod show aidyn:script/0x0372 nodes[12]
            """, (t, a) => t.Show(a)),
        new("fields", "<type or id> [path] [kind] [--long]", "what may go in a record, or a part of one, and what each field means",
            """
            By a type it's what a record of it may have, and by an ID it says what's there now too. Where there are several kinds, as of ops and map objects, it lists those that can go there, and
            with one's name it's that kind's fields. --long gives the whole descriptions, not their first sentences.
              mod fields item weapon
              mod fields chunk objects npc
              mod fields script nodes.effect flag.set
              mod fields trigger do
            """, (t, a) => t.Fields(a)),
        new("changes", "[id]", "everything the mod says, field by field, against what's beneath it", "", (t, a) => t.Changes(a)),
        new("check", "", "what's wrong with the mod, or with no --mod where there are several, with each, with its file, line and field",
            $"Ends with {Fine} where nothing is and {HasProblems} where something is, as every command that changes the mod does; {Refused} is a command that was refused, which changed nothing, and {Broke} one that went wrong by a mistake of HBHT's own. What it says is worth a look, such as choices that run out in a conversation, isn't a problem. The mod's sounds are heard through for theirs, about a second for each song. Where another mod that's installed has a menu of its own in the place of one that this changes, or the other way round, it says that too.", (t, a) => t.Check()),
        new("list", "", "the mods that are installed, in the order they load, and which are off", "", (t, a) => t.List()),

        // What's installed.
        new("install", "<file.hbhp or .zip> [--replace]", "installs a mod from a file, and turns it on", "--replace puts it in place of the one that's installed, whatever its version, and deletes that one's folder.", (t, a) => t.Install(a)),
        new("uninstall", "<id>", "deletes an installed mod's folder, and turns off the mods that need it", "", (t, a) => t.Uninstall(a)),
        new("on", "<id>", "turns a mod on, with those it needs", "", (t, a) => t.Turn(a, on: true)),
        new("off", "<id>", "turns a mod off, with those that need it, so that the game plays without it",
            "Its files stay as they are, and it can still be changed and tried here: a mod that's being worked on, and what it needs, are loaded whether they're on or off.", (t, a) => t.Turn(a, on: false)),
        new("order", "<id> <places>", "has a mod load so many places later, or earlier with a number below 0",
            "Of two mods that change the same thing, the one that loads later has its way. A mod always loads after those it needs.", (t, a) => t.Order(a)),
        new("package", "[file]", "makes the mod into one file to give away, such as my_mod-1.0.0.hbhp",
            """
            It's a zip, with the mod's records, Lua and assets, and any .txt or .md, such as a licence. It says what it leaves out of what else is in the folder. Without a file it goes in the folder this is run
            in. A mod with problems isn't packaged, as the game wouldn't start with it.
              mod package --mod my_mod
              mod package C:/out/my_mod.hbhp --mod my_mod
            """, (t, a) => t.Package(a)),

        new("model", "<actor, entity, scene or shot> <file.glb>", "writes one of the game's models out, to make an animation for it in Blender, or a shot, to move its camera there",
            """
            Its parts are there by the names the game has them by, transform 3 and so on, each at the joint it turns about, with the animations the model has, all under an empty called by its ID, which says
            what model it is when the animation is brought back: leave those names as they are. bring takes the animation alone. It's the game's own model, for this computer, and never goes in a mod.
            A composed shot is written with everything in its place, its cast as they go through it and its camera as it goes now, a key a tick: set Blender to 60 frames a second before opening it. bring
            takes the camera's move alone, and the shot goes by it. Who's in the party is as talk has it, by --join or --game.
              mod model aidyn:actor/0x2A58 guard.glb
              mod model aidyn:entity/0x0206 guard.glb
              mod model my_mod:shot/farewell farewell.glb
            """, (t, a) => t.Model(a)),

        new("song", "<sequence> <file.xm>", "writes a piece of the game's music out as an XM module, to change its notes in a tracker such as OpenMPT",
            """
            It has the notes, the samples they play, and how each instrument fades. Change it, save it as an XM, and bring takes it back as music of the game's own kind. Leave the samples' names as they are,
            aidyn:sample/0x05A7 and so on: a sample that's still the game's is named by your mod and not put in it. What couldn't be written is said. It's the game's own music and samples, for this computer:
            never put the .xm in a mod. A new piece is best begun from one that has the samples you want.
              mod song aidyn:sequence/0x061C jundar.xm
            """, (t, a) => t.Song(a)),

        // Changing.
        new("new", "<id> <name> [--needs other,mods] [--version 1.0.0]", "makes a mod",
            "The ID is the namespace of every record it will have, such as sample in sample:entity/maren, and can't be changed. --needs names other mods whose records it's to change or name.", (t, a) => t.New(a), Edits: true),
        new("about", "[--name n] [--version v] [--author a] [--description d] [--needs a,b]", "the mod's name, version, author, description and what it needs, or changes them", "--needs is all it needs, aidyn aside; --needs none is nothing. Players see the author and the description on the game's Mods page.", (t, a) => t.About(a), Edits: true),
        new("write", "[file or -] [--to records/quest.json]", "takes records and patches as JSON, as a mod's files have them, from a file (in UTF-8) or standard input",
            """
            One object or a list: { "id": "sample:flag/met", … } is a record whole, new or in place of what it was, and { "patch": "aidyn:chunk/0/I08", "objects": […] } changes only what it
            names. Nobody has to write the smallest patch, or say again what the mod says already: it's worked out, and goes where the mod has the record, or a new one in --to. All of it is one
            change. A record with "$from": "aidyn:entity/0x022F" starts as a copy of that, and says only what's different. Comments are left out: for those, write the mod's files yourself and run check.
            """, (t, a) => t.Write(a), Edits: true),
        new("make", "<id> [name, or what a journal entry says] [--from id] [field=value …]", "makes a record, with only what it can't be without or as a copy",
            """
              mod make sample:flag/asked "Maren asked for her bow"
              mod make sample:journal/asked "Maren wants her bow back."
              mod make sample:item/marens_bow "Maren's Bow" --from aidyn:item/0x0718 price=900 weapon.range=200
            """, (t, a) => t.Make(a), Edits: true),
        new("set", "<id> <field=value …>", "sets fields, by their paths",
            """
            A value goes as a form takes it: a number, an ID, true, a word of those fields lists, 17,-20.7,77 for a place, #RRGGBB for a colour, and JSON for a list or an object. A text is as it
            is. What's in quotes for the shell isn't in quotes here. An empty value clears the field.
              mod set aidyn:spell/0x0303 stamina=7
              mod set aidyn:mapobject/0/I08/sample:maren radius=4 position=17,-20.7,77
              mod set sample:script/maren nodes[3].text="Well met." nodes[3].links=4
            """, (t, a) => t.Set(a), Edits: true),
        new("add", "<id> <list> [kind, ID or JSON] [field=value …] [--after key]", "adds to a list, and says what the new one is called",
            """
            An element that's found by a number or a name gets one, unless index= gives it. In someone else's record that's a name of the mod's, sample:post. --after puts it after another, and
            --after first at the beginning, where order means something.
              mod add sample:script/maren nodes Line speaker=sample:entity/maren text="Well met." links=4
              mod add aidyn:chunk/0/I08 objects npc index=maren entity=sample:entity/maren position=17,-20.7,77
              mod add sample:trigger/bounty do '{ "op": "flag.set", "flag": "sample:flag/hunted" }'
            """, (t, a) => t.Add(a), Edits: true),
        new("remove", "<id> [path]", "takes out a record of the mod's, an element of a list, or what's in a field", "", (t, a) => t.Remove(a), Edits: true),
        new("move", "<id> <path> <places>", "moves an element down its list, or up with a number below 0", "", (t, a) => t.Move(a), Edits: true),
        new("rename", "<id> [path] <name>", "gives a record of the mod's another ID, or an element of one another number or name, with everything in the mod that names it",
            """
            With no path it's the record, asset, map object or Lua file itself. The name is a new key, or a whole ID of the same type in the mod's namespace. The mod's records and Lua that name it are
            changed too, and so is what goes by its name, as a moving model's actor and animations do. It says what still has the old ID: other mods, saved games, comments, and Lua that puts IDs
            together from parts. None of those is changed.
              mod rename sample:flag/asked bow_asked_for
            A menu's element has a new name for all that names it, and it says where the menu's Lua or its ops still have the old one.
              mod rename sample:script/maren nodes[3] 12
              mod rename sample:menu/board elements.title heading
            """, (t, a) => t.Rename(a), Edits: true),
        new("revert", "<id> [path]", "makes someone else's record, or a part of it, what it is without the mod", "", (t, a) => t.Revert(a), Edits: true),
        new("lua", "<path> [file or -] [--remove]", "writes a Lua file of the mod's, by its path in lua/, from a file or standard input", LuaInHelp, (t, a) => t.Lua(a), Edits: true),
        new("bring", "<file> [id] [--animation name] [--shot id] [--camera name]", "brings a picture (.png), a sound or music (.ogg, .wav or a tracker's .xm), a font (.ttf or .otf), a model, an animation or a camera's move (.glb, or .gltf with its files beside it) into the mod",
            """
            It's copied into the mod's assets folder, and named for its file unless the ID says otherwise: hat.png is my_mod:image/hat, which a record's icon or portrait then names, and hut.glb is
            my_mod:scene/hut. A picture is an image, for the menus, unless the ID says it's a texture. With one of the game's IDs it takes that one's place wherever the game has it. Bringing it in
            again takes the new file. What can't be drawn is refused with the reason. remove takes one of the mod's out, and revert gives back one of the game's.
            A sound or music is an OGG Vorbis or a WAV, and comes with a record, my_mod:sequence/horn, for a script's sound.play, a chunk's music or anything else that has a sound to name. How loud the file is is
            measured, so that it's as loud as the game's own: recording.volume is for louder or softer. A loop that the file says itself is taken. Brought in again, what you changed of the record is kept.
            Music that's notes is an .xm, a tracker's module, and plays through the game's own player by the samples in it. song writes one of the game's out to begin from. A Bxx at its end says where it goes back to.
            A font is a TTF or an OTF, and comes with a record, my_mod:font/runes for runes.ttf, at a size that fits the menus. The game writes in it where aidyn:game/0's mainFont or slimFont names it.
            A file that began as mod model's is an animation: that alone is taken from it, as my_mod:animation/fall, for a state of an actor to name. The one that's new is taken, or where there are
            several the one that --animation names.
            A model that moves, on an armature or in parts, comes with its animations and an actor of them, my_mod:actor/beetle, for an entity's body to name. What its animations are for is told by their names
            (Idle, Walk, Run, Talk, Attack, Hit, Die …), and it says what it made of them. Bring it in again with its ID, my_mod:scene/beetle, and the actor is brought up to it, with what you changed of it kept.
            With the ID of one of the game's own actors, or of someone who has it, that model takes the old one's place: aidyn:actor/0x29E3 or aidyn:entity/0x0243 is Brenna. Everyone with that actor looks so wherever the
            game has them, in the world, in scenes, in battles and in the menus. The mod's own actor of the model, my_mod:actor/brenna, is what's changed after that, and the game's says only replacedBy. Bring the model in
            again with the same ID, and what you changed is kept; revert aidyn:actor/0x29E3 gives the old one back. It says what the game has them do that your model has no animation for.
            A file that began as a shot's, or that has a camera and nothing to draw, is a camera's move: my_mod:cameramove/crane, a sample a tick of where the camera is, how it's turned and its lens. The shot it
            was written out of goes by it, or the one --shot names. Of several cameras, --camera says which. Bringing a newer file in under the same name changes the move and leaves the rest.
              mod bring crane.glb --shot my_mod:shot/farewell
              mod bring art/bow.png my_mod:image/bow_icon
              mod bring hut.glb
              mod bring fall.glb
              mod bring beetle.glb
              mod bring brenna.glb aidyn:actor/0x29E3
              mod bring grass.png aidyn:texture/0x0CDB
              mod bring horn.wav
              mod bring runes.ttf
              mod bring theme.ogg aidyn:sequence/0x0632
              mod bring jundar.xm aidyn:sequence/0x061C
            """, (t, a) => t.Bring(a), Edits: true),
        new("run", "[file or -] [--all]", "does many of these, a line each, as one change: all of them, or none if one's refused",
            """
            Each line is a command that changes the mod without its mod: set …, add …, make …. Values with spaces go in "…", with \" and \n in it, or '…'; JSON goes as it is, over lines if need be;
            # begins a comment. Opening the game's data takes a second or two each time, so thirty edits at once cost little more than one. It says only
            what you can't know, such as the number an element was given; --all says what each line did.
              make sample:flag/asked "Maren asked"
              add sample:script/maren nodes Line index=10 text="I'll find it." effect={ "op": "flag.set", "flag": "sample:flag/asked" } links=40
            """, (t, a) => t.RunScript(a), Edits: true),

        // The map.
        new("near", "<place> [--within 25] [--type npc] [--most 40]", "what's around a place, nearest first",
            """
            A place is a chunk and where in it, I08 17,77 (the Overworld's) or aidyn:chunk/8/C05 20,-3,31, or a map object's ID. The first is across and the last is along, as a position has
            them; the middle one, the height, is the ground's where it's left out.
              mod near I08 17,77
              mod near aidyn:mapobject/0/I08/sample:maren --type npc,encounter
            """, (t, a) => t.Near(a)),
        new("ground", "<place>", "the ground's height there, whether someone can stand there, and the position to write",
            "Asked of the game's own collision, as it sets a body down. With a height in the place, it's the floor nearest that, as in a house; without, what's hit from above.", (t, a) => t.Ground(a)),
        new("place", "<entity, item, scene… or light> <place> [--says script] [--fights] [--in containerkind] [--after node]", "puts something on the map whole, with what it can't do without",
            """
            An entity is an npc with a home node, who has what they say already unless --says gives it, or with --fights an encounter with a flag for having been beaten. An item or a loot table is in a chest
            with its look and the flag that it's been opened, or --in another kind of container. A flag is a tripwire that sets it, a script a spot that starts it, a sequence a sound; light, savePoint,
            referencePoint, wanderNode and opening are words. An opening lets people through the walls and unseen barriers inside its size (width, height, depth), and hides them unless its hides is false.
            With no height it's on the ground, or on top of a solid model that's there. A scene of a mod's own is solid (its blocks is true) if it has opaque faces.
            A wanderNode --after another, or after someone, is where they go next, and then on to where they went before: a round is made a node at a time.
              mod place sample:entity/maren I08 17,77
              mod place sample:item/marens_bow K08 76,48
              mod place wanderNode I08 22,80 --after aidyn:mapobject/0/I08/sample:maren
            """, (t, a) => t.Place(a), Edits: true),
        new("put", "<map object> [place] [--turn degrees]", "moves something on the map, with what goes with it, or turns it",
            """
            An npc's own home node and a chest's look go along. One of the mod's can go into another chunk, which changes its ID, and whatever the mod has that names it follows; the base game's stays in its own.
            --turn turns it that much further round, counterclockwise as seen from above: a scene, a chest by its look, or an npc or an encounter, who gets a facing by it if they had none.
              mod put aidyn:mapobject/0/I08/sample:maren I08 22,74
              mod put aidyn:mapobject/0/I08/sample:maren --turn 90
            """, (t, a) => t.Put(a), Edits: true),
        new("shot", "<script> <line> --from <place> --at <entity or place> [--shared all or new]", "sets where a cut-scene's camera is at a line, and what it's aimed at",
            """
            The places are in the chunk that it's staged in, with their heights, as picture --line says them: 17,-18.6,72. The marks are made, numbered and moved for you. Aimed at someone who's there, by an
            entity or a place in the party, the shot goes with them if they're moved; two with a comma between are aimed at between them. A line whose camera glides there still does, and one that goes round
            something begins from there. Where another line uses the mark too it's refused, and says who: --shared all moves it for all of them, and --shared new gives this line one of its own.
              mod shot my_mod:script/coronation vows --from 17,-18.6,72.4 --at my_mod:entity/brenna
              mod shot my_mod:script/coronation vows --from 17,-18.6,72.4 --at 15,-20,80 --shared new
            """, (t, a) => t.Shot(a), Edits: true),
        new("mark", "<script> <mark or entity> <place> [--line key] [--shared all or new]", "puts a mark of a cut-scene somewhere, there already or not, or whoever stands at a line",
            """
            The mark is by the number that the script has for it, and the place in the chunk that it's staged in: 17,77 is on the ground there. An entity at a --line is moved by what put them there, their
            coming in or their last walk. --shared is shot's; a mark's --line says which line --shared new gives one of its own. A scene that's staged in several chunks has marks in each: K08 17,77 is in
            K08's stage.
              mod mark my_mod:script/coronation 2004 17.6,-18.9,75.4
              mod mark my_mod:script/coronation my_mod:entity/brenna 18,77 --line vows
            """, (t, a) => t.Mark(a), Edits: true),
        new("walk", "<place> <place> [--corners]", "whether the player can walk from one place to another, how far it is and by what way",
            "Both are in one map set, and neither goes through a door: mod walk I08 17,77 J08 10,50, or mod walk I08 17,77 27,87 in one chunk. It tries the ways he could run, so it takes some seconds over a few chunks, and longer to find there's none. --corners says where the way turns: whoever goes round wander nodes walks straight from one to the next, so that's where they need one.", (t, a) => t.WalkWay(a)),

        // Trying.
        new("talk", "<script, npc or entity> [--choose 1,2] [--join entities] [--about entity] [--set flags] [--clear flags] [--have items] [--game save] [--keep save]", "plays a conversation as text, over a new game or a save, and says what it did",
            $"""
            It goes on by itself to a choice, which --choose answers by number, in turn, and stops at one that has no answer. --set, --clear and --have start it with flags set or cleared and
            with items, and --join with others in the party, in that order, who have its companions' places. A script that others run is about whom --about says, or else whom one of them runs it about. It ends with {HasProblems} where its Lua failed or it stopped on a mistake of its own. --keep writes the game as it left it, and --game starts from one, so that a quest can be played on from talk to talk with the same file for both.
              mod talk sample:script/maren --choose 1
              mod talk sample:script/maren --have sample:item/marens_bow --set sample:flag/met_maren,sample:flag/asked
              mod talk sample:script/maren_joins --join aidyn:entity/0x0243,aidyn:entity/0x024C --choose 2,1
            """, (t, a) => t.Talk(a)),
        new("fire", "<trigger or event> [--about id] [--side Enemies] [--round 1] [--outcome Won] [--hits 0] [--damage 5] [--spell id] [--typed name] [--anyway] [--join entities] [--set flags] [--clear flags] [--have items] [--game save] [--keep save]",
            "fires an event for one trigger by itself, and says what it did, what its Lua asked for and where it went wrong",
            """
            Over a new game or a save, as talk is. What isn't said of the event is filled in by what the trigger checks for, and said. One inside a battle has a battle begun for it, with the party against
            whoever it's about. An event's name tries each of the mod's triggers on it. It ends with 2 where a handler failed.
              mod fire sample:trigger/bounty --set sample:flag/returned
              mod fire combatant.died --about aidyn:entity/0x026D --round 3 --set sample:flag/returned
            """, (t, a) => t.Fire(a)),
        new("play", "[place] [--open menu] [--new] [--join entities] [--set flags] [--clear flags] [--have items] [--game save] [--picture file.png]", "starts the game with the mod, where you say",
            $"""
            The player stands at the place, or beside someone and facing them, in a new game whose opening is over, or a save's. It has the mod, what it needs and nothing else that's installed,
            and what's saved in it is gone once it's closed. Its window is for the author to play in: the command goes on until that's closed, and says what the game warns of meanwhile, and ends with {HasProblems} if the game crashed. With
            --picture it's a picture of how the game looks there instead, with no window. --new is a new game from its opening. --open has a menu of the mod's own, one whose kind is Custom, come up at once.
              mod play aidyn:mapobject/0/I08/sample:maren --set sample:flag/returned
              mod play I08 17,77 --picture camp.png
              mod play --open my_mod:menu/board --set my_mod:flag/rats
            """, (t, a) => t.Play(a)),
        new("picture", "<id or place> <file.png> [--tab preview] [--field effects[0]] [--line 12] [--outside] [--holding hbht:grip/bow] [--situation long-line] [--style smallest] [--row 12] [--then night] [--then-row 3] [--ticks 7] [--set flag.my_mod:met=true] [--pad] [--collision] [--size 1600x900] [--window]", "a picture of a record as the editor shows it, of a place on the map, or of a cut-scene at a line",
            """
            The editor draws it, out of sight, in some seconds. --tab is preview, fields, json, used-by or atlas, and --field goes to a field there, folded out. --size is the editor's window's, of which the page is the most part, and --window
            has all of it in.
              mod picture sample:item/marens_bow bow.png
              mod picture "I08 17,77" camp.png
            --collision draws over a map what's solid: the chunk's own by its surface, and solid models in purple, nearly black where a face is seen from behind, as it doesn't block from there.
              mod picture "I08 17,77" solid.png --collision
            With --line, a cut-scene is played to that line on its stage, and the picture is what the player sees there, through its camera; with --outside, the stage from outside, with the marks the script uses and what for, what the camera
            sees and where everyone goes. It says too where the camera and everyone are, in the chunk's own coordinates as show has a map object's, and what's wrong there. A line is by its node's index, as show has it.
              mod picture aidyn:script/0x039B gwernia.png --line 17
              mod picture my_mod:script/coronation stage.png --line vows --outside
            With --holding, a picture of an actor is of their hand with an item in it, or the first there is that's held some way: hbht:grip/hilt, haft, dagger, bow, shield, handle or closed, or a mod's own. It's how to see a model's fingers.
              mod picture my_mod:actor/brenna hand.png --holding hbht:grip/bow
            A picture of a menu, or of a menu look or a menu style on a menu that has it, is of the menu alone, in the shape of --size, with something made up in it. --situation says what: choices, short-line, long-line, choices-alone, most-choices,
            no-portrait, long-name or sign for a conversation's; day, night, dusk, portraits-down, minimap, minimap-small, cave, party-of-one, party-of-four, hurt or dead for the trek HUD's, whose time and camera stand still;
            message, long-message, question, long-question, most-answers, damage, most-damage, made, must-take, menu-question, warning, save-question or amount for a popup's; some-seen, none-seen, one or many for the Theatre's;
            system, party, world, sliding, opening, opening-system, closing, closing-world, shop, battle, battle-waiting or journal for the pause menu's, each at a tick that shows it; found, some-found, none-found, last-day, indoors, beside or arriving for the World tab's;
            some-entries, many-entries, none-new, one-entry or no-entries for the journal's; page, page-choices, many-choices, shadowed, narrow or help-page for a book's; turn, enemys-turn, aim-attack,
            aim-spell, one-fleeing, many-enemies, guest, party-down, no-line or opening for a battle's; spells, items, one or many for a battle's held menu's;
            trek, battle, title, update, short-pause, page or beside for the System tab's; main, audio, video, enhancements, enhancements-below, controls, controller, waiting, changed, mods, main-boxed, audio-boxed, video-boxed, enhancements-boxed, controls-boxed, waiting-boxed or mods-boxed for the options'; load,
            first, only, long-name, none, save, new, asking, title, title-long-name, title-none or many for the saves'; name, empty, full, spaces, title or title-empty for the name entry's; logo, coming or menu for the title's; up or leaving for the short pause's;
            inventory, stats, skills, spells, long-list, nothing, alone, paused-battle or no-mouse for the Party tab's; loot, buying, selling, long-list or nothing for loot's and shops'; skills, spells or long-list for training's;
            stats, skills, spells, no-level or four-levels for what a battle came to; sword, armor, spell or text-alone for the details'; potions, pieces, actions, members or which-stat for a skill's popup's; words for the help's; opened, rows, many-rows or no-rows for a mod's own, by what it declares; untold or tracks for a part's, which is it by itself, and
            with its tracks on their way. --field elements.line has that element outlined.
            --style says which of the player's menu styles it's in, of the menu's own and those that change its looks: the first unless it's said.
            --ticks has it held still so many ticks after it came up, of which there are 60 a second, or after it goes on to --then, another situation, or to the row --then-row, for what moves on its way.
            --row has the cursor of its list on that row, counted from 1, and a list that scrolls is where that takes it.
            --set has some of what it shows be otherwise: the values it's told, setting.my_mod:hints for a player's switch and flag.my_mod:met for a flag that it goes by, with commas between.
            Where its text shows buttons, such as {button.use}, they're the keyboard's and the mouse's, or with --pad a controller's.
              mod picture my_mod:menu/talk talk.png --situation most-choices
              mod picture aidyn:menu/conversation small.png --style smallest
              mod picture aidyn:menu/trek_hud night.png --situation night
              mod picture my_mod:menu/tracker tracker.png --set flag.my_mod:met=true,setting.my_mod:hints=false
              mod picture aidyn:menu/pause rising.png --situation opening --ticks 30
              mod picture aidyn:menu/theatre films.png --situation many --row 12
              mod picture aidyn:menu/theatre on-its-way.png --situation many --row 1 --then-row 12 --ticks 4
            """, (t, a) => t.Picture(a)),
        new("pictures", "<words> <file.png> [--type actor] [--from 0]", "many models, images or textures side by side with their numbers, found by what has them",
            $"""
            For choosing one: nearly all the game's have only a number. It finds as find does, by who or what has them and where they are, and draws the first {MostPictures}; --from goes on from there.
            --type is scene, actor, image or texture, and several with commas between; without it, all but textures. With a --type the words can be left out. The first time some are drawn takes longer.
              mod pictures goblin goblins.png
              mod pictures container chests.png --type scene
              mod pictures actors.png --type actor --from {MostPictures}
            """, (t, a) => t.Sheet(a)),
        new("help", "[command]", "how to go about it, or all about one command", "", (t, a) => t.Help(a)),
    ];

    /// <summary>What help says of a mod's Lua: everything a handler can call.</summary>
    private static string LuaInHelp => $"""
        With --remove it takes the file out instead. A path has letters, digits, _ and - in it, with / between folders, and .lua is put on where it's left out. The files are in the mod's folder to read. Afterwards it says what's wrong, as check does: what doesn't compile, a name or an ID there isn't, a record
        that the op doesn't list in its reads or writes. fire tries one.

        A handler is a function with one argument, what it's called for: {string.Join(", ", LuaFacts.Names.Select(n => $"e.{n}"))}, each where it's so (mod fields trigger on says what each event
        is about). What it can call, IDs being texts, 'sample:flag/met':

        {string.Join('\n', LuaApi.All.Where(f => LuaApi.Tables.Contains(f.Table)).Select(f => $"  {f.Signature}{(f.Gives is null ? "" : $" gives {f.Gives}")}\n      {f.Does}"))}

        And Lua 5.2's own: {string.Join(", ", LuaApi.In("").Select(f => f.Name))}; {string.Join("; ", LuaApi.AllTables.Except(LuaApi.Tables).Select(t => $"{t}: {string.Join(", ", LuaApi.In(t).Select(f => f.Name))}"))}.

        A menu's own Lua, which a menu's lua names, is another sort: it draws while the menu's up, keeps what it has, and can't touch the game. Its functions are opened(), tick(), pressed(what) and pointed(what), those that the menu's lua says it has.
        Beside Lua's own it can call only:

        {string.Join('\n', LuaKnown.Menus.In("menu").Select(f => $"  {f.Signature}{(f.Gives is null ? "" : $" gives {f.Gives}")}\n      {f.Does}"))}
        """;

    private void Help(ModArgs args)
    {
        if (args.Next() is { } name)
        {
            var verb = Find(name);
            _out.WriteLine($"mod {verb.Name} {verb.Takes}".TrimEnd());
            _out.WriteLine($"  {verb.Does}");
            if (verb.More.Length > 0)
                _out.WriteLine($"\n{verb.More}");
            if (verb.Edits)
                _out.WriteLine("\nIt saves at once. --dry says what it would do and saves nothing.");
            return;
        }
        _out.WriteLine(Guide());
        _out.WriteLine("## The commands\n");
        foreach (var verb in Verbs)
            _out.WriteLine($"  {$"{verb.Name} {verb.Takes}".TrimEnd()}\n      {verb.Does}");
        _out.WriteLine("\nAnywhere: --mod <id> (or -m) says which mod, --data <folder> where the plugins are, and --json gives a line of JSON for each row of find, links, near, ground, walk, changes and check.");
        _out.WriteLine("mod help <command> says more of one.");
        _out.WriteLine($"\nThis is {Environment.ProcessPath}, and the plugins folder is {Path.GetFullPath(_plugins)}.");
    }

    /// <summary>docs/modding-by-command.md, which the tool carries with it.</summary>
    internal static string Guide()
    {
        using var reader = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("guide.md") ?? throw new InvalidDataException("The guide isn't in the program."));
        return reader.ReadToEnd();
    }
}
