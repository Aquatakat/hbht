# Checks for the user

What only the user can settle: by playing the original in the emulator, by listening, or in full-game testing. Each item says what to do and what to look for, and links to the doc that holds the port's reading. When one is settled, the finding goes in that doc and the item comes off this list.

A check far into the story needn't be played to: Claude writes a save at the place, flags and party it needs into the Controller Pak beside 1.0's ROM, and says which slot holds it ([reference rig](reference-rig.md#setting-up-a-check)). The saves written before Nov 13, 2026 were lost with ares's pak; a check that names one needs it rewritten from the story pak.

## Open

- **A menu's cursor with the mouse left lying over it (Dec 4, 2026):** in a battle, hold a spell list open with the mouse resting over one of its rows and move the cursor with the stick or the keys: it should stay where they put it, where it used to go back to the row under the mouse (your "reset to Weakness"). Moving the mouse should still take the cursor to the row under it, and a click choose it; the same in the pause menu and a conversation's choices ([ui](systems/ui.md#input)).

- **The skill actions that came onto the skill records (Nov 15, 2026), in the port after `hbht import`:** in trek's Party tab, A on the Healer lists Lay On Hands, Heal With Herbs and Restore under "Healer Tasks", each heals or restores and says so as before, and Restore lists the six stats; A on the Alchemist lists the potions, on the Mechanic the armor (or says there are no components). In a battle, C-down lists the Healer's two rows with the red cross (Heal With Herbs only with a herb) and Perform with the lute; healing an ally and performing (the notes over the head, "continues to perform" on later turns, a Stamina point each round) play as before. Each should play as it did before the change ([characters](systems/characters.md#skill-actions)).

- **The triggers that took over from code (Nov 15, 2026), in the port after `hbht import`:** lose the Goblin Ambush and come to in Oriana's hut, facing her, healed, her cut-scenes following; camp where a camp scene waits (and somewhere none does, for the Campsite); and in Options' Rename type `!bingo` twice (100,000 gold, then the rejected sound, the name kept), `!slashing` (the accepted sound) and `Keepbusy` (a message naming `Imadoofus`). Each should play as before, or as 1.0 does ([events](systems/events.md)).
