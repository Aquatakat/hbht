---
name: release-notes
description: Write the user-facing changelog for an HBHT release from the commits since the previous one. Use when the user asks for release notes, a changelog or a summary for the GitHub releases page.
argument-hint: "[release number]"
---

# Release notes

Write a changelog for players and modders to `out/release-notes-beta-<N>.md`. The user edits it and puts it on the GitHub release themself, so don't publish it.

Read [examples/beta-5.md](examples/beta-5.md) first. It's the user's own edit of a draft, so match its length, tone and level of detail.

## Gather

1. `git fetch --tags`, then find the range. The release workflow makes the tag `v<N>` when it finishes:
   - If `v<N>` exists, the range is `v<N-1>..v<N>`.
   - If it's still building, or hasn't been run, N is one more than the highest tag, and the range is that tag to `origin/main`.
2. Dump the whole messages to a file and read all of it, in parts of about 28,000 characters so none is cut off. What a player would notice is often in the middle of a message, not its first sentence.

   ```bash
   git log --no-merges --reverse --format='%h %cs %B' v4..v5 | grep -vi '^co-authored-by' | grep -v '^$' > out/commits.txt
   ```

3. Compare with the previous release, not the previous commit. Leave out a bug that was both made and fixed within the range, and describe something changed twice by how it ended up. Check with `git show v<N-1>:<path>` or `git grep <text> v<N-1>` when a message doesn't say.
4. Check anything the notes claim against the system's doc or the code. `docs/modding.md` ("Not ready yet") says what mods can't do, and `docs/systems/editor.md` what the editor can.

## What goes in

- What a player sees, hears or does differently, and what a modder can now do or has to change.
- Internals only by their effect: "Behind-the-scenes changes were made to support custom boss fights in mods using Lua" is as deep as it goes. No class names, addresses or importer numbers. A name a modder types, such as `world.regate`, is fine.
- What isn't ready, said plainly where a reader might assume otherwise.

Leave out:

- Refactoring, tests, docs, the landing page, the playthrough bot and debug keys. The packages don't include the `hbht` command-line tool either.
- Having to import the ROM again. The import page remembers the ROM, and it takes seconds.
- How a feature works inside, or which parts of it have been tested. Tell the user in the reply about anything untested.
- Small curiosities, and a list of every renamed field. One sentence on the format changing is enough while it's still unsettled.

## Shape

- A summary paragraph first, with no heading: the biggest change for players, then for modders.
- Then second-level headings by subject, only those the release needs, player sections before modding ones. Sentence case.
- Paragraphs under them, a few short sentences each. Use a list only where it's plainly easier to read than prose, such as steps. A section can be one or two sentences.
- No horizontal rules: the updater takes `---` as the line its own text starts after.
- One line per paragraph or bullet, not wrapped. The updater shows plain text (`Release.Changes` in `src/HBHT.Plugins/Updates/Release.cs`): it drops links' addresses, backticks and bold, and knows only headings, paragraphs and top-level bullets. So no tables, images, nested lists or code blocks, and a sentence has to make sense without its link.
- Link files in the repository by the release's tag, `https://github.com/Aquatakat/hbht/blob/v<N>/docs/modding.md`, and check that they exist at the commit being released.

## Writing

Plain and specific, as one person telling another what changed. Every sentence says something a reader could check.

- Say what a thing does, with "is", "has" and "can". Don't say that it matters, or praise it.
- No "-ing" phrase tacked on to explain a sentence's importance, no "not just X, but Y", no threes for rhythm, no closing summary.
- Few or no em dashes. No "enhance", "crucial", "seamless", "robust" and the like. "Enhanced" is fine as the name of a setting.
- Call settings and menus what the game calls them.
- No notes to the user, placeholders or hedging in the file. Those go in the reply.

## Hand over

Say where the file is, which range it covers, anything left out that the user might want in, and any claim that couldn't be checked. Remind them that the updater needs a `---` after the download instructions, just above this text, or it starts at the first heading and drops the summary, and that the text replaces the workflow's list of commits.
