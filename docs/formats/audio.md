# Audio: Borg11 samples and Borg12 sequences (roadmap 1D)

The original has its own music and sound-effect format, not the N64 SDK's. It uses libultra's synthesizer to mix voices, but not its sequence player or sound banks (`alSeqp*` and `alBnk*` aren't linked), and none of the samples are ADPCM. Every sound in the game, from the menu's cursor tick to the battle music, is a **Borg12**: rows of events over up to 16 tracks, close to a tracker module, which play **Borg11** samples of raw PCM. The debug build names the sequencer `./src/dcm.cpp` and the Borg12 loader `./src/n64BorgDCMModule.cpp`, so the original calls a Borg12 a DCM module. `Borg11Sample` and `Borg12Sequence` (`HBHT.Rom.Audio`) read them. The sequencer, voice manager and mixer, and how the port plays all this, are in [audio](../systems/audio.md#the-driver).

`hbht-cli audio <rom>` writes every sample as WAV and renders every sequence to WAV with the port's player, with a `sequences.csv`; `--plays <n>` loops a sequence `n` times.

## Loops

Music loops back to its start, never to a point within it. A Borg12 has a loop position, but it's 0 in all 476, and there's no jump or pattern-order event. Whether a sequence loops is up to whatever plays it: the music players ask for a loop, and sound effects don't ([the driver](../systems/audio.md#the-driver) says how it loops).

What does loop mid-sample is an **instrument**: about half of them loop a stretch of their sample for as long as the note plays, and the rest play once.

## Borg11: a sample

A 0x10-byte header of four big-endian u32s, then the PCM, mono.

| Offset | Field |
| --- | --- |
| 0x00 | Flags: 0x18 for 16-bit (76 samples), 0x14 for 8-bit (73). 0x10 is always set. The driver tests only 0x04. |
| 0x04 | The PCM's length in bytes. |
| 0x08 | Its length in samples. A voice that plays once ends when it reaches this. |
| 0x0C | The PCM's offset, always 0x10. The fixup (`Borg11Sample.Parse`, `0x8009D580`) makes it a pointer. |

- **Both widths are signed.** 16-bit samples are big-endian. `dmaProc` (`0x8009001C`) widens 8-bit ones to 16 bits with `b << 8`, through a modified copy of libultra's 16-bit loader (`alRaw8Pull`, `0x800C4A34`), so the port keeps every sample as 16-bit.
- **There's no rate, base note, tuning or loop.** A sequence's events give the rate to play a sample at, in Hz, and its instruments give the loops. A few samples sit well off zero, kick drums among them.
- 440 to 75,947 samples long. No Borg12 plays 0x05BC, 0x0624, 0x0656 or 0x38E0.

## Borg12: a sequence

The file starts with a u32 offset of its sample list and a zero u32. The game hands the sequencer the file from offset 8, so the sequencer's header is the next six u32s, all big-endian:

| Offset | Field |
| --- | --- |
| 0x00 | The sample list's offset: a u32 Borg11 index per instrument, after the stream and 8-aligned. The fixup (`Borg12Sequence.Parse`, `0x8009D230`) loads each and points its instrument at it. |
| 0x04 | Zero. |
| 0x08 | Tracks, 1 to 16 in the data (the code reads a byte, and allows 32). |
| 0x0C | Instruments, 1 to 13. |
| 0x10 | The event stream's length in bytes. |
| 0x14 | The loop position in the stream. 0 in every Borg12. |
| 0x18 | The instrument table's offset, always 0x20. |
| 0x1C | The event stream's offset, always 0x20 + 16 × instruments. |

**An instrument** is 16 bytes: a sample pointer (0 in the ROM), the loop's start and end in samples, then a loop count in the last byte. 0xFF loops for ever (the driver reads it as −1) and 0 plays once. No other count occurs. 22 instruments that play once still carry a start and end, which nothing reads. The loop's end is the sample after the loop's last. Instrument 0 of 0x0566 (1,382) loops to 45,288 in a sample of 28,648, so the original plays past the sample's end ([the driver](../systems/audio.md#the-driver) says what the port plays there).

### The event stream

The stream is rows, read one at a time. A row has an event for each track, in track order, all in one stream: there's no per-track pointer. A track that's waiting reads nothing that row.

An event is a flag byte and the operands its bits ask for, in this order:

| Bit | Operand | What it does |
| --- | --- | --- |
| 0x80 | none | A wait instead of an event: the track reads nothing for the next `(b & 0x7F) + 1` rows. Never used. |
| 0x40 | u16, **little-endian** | The track's pitch (below). Without a note, it changes the playing note's pitch. |
| 0x20 | u8 `v` | The track's volume, `floor(sqrt(v))`, so 0 to 15. Without a note, it changes the playing note's. |
| 0x10 | u8 | The track's pan, 0 left to 255 right. Without a note, it changes the playing note's. |
| 0x08 | u8 | The track's instrument. |
| 0x04 | u8 | Where in the sample this event's note starts, `byte << 8` samples. Never used. |
| 0x01 | u8 `e`, then maybe one more | Effects: 0x80 cuts the track's note, 0x40 takes a tempo byte, 0x20 skips a byte. Only tempo occurs, 204 times. |
| 0x02 | none | Starts a note, after the rest: cuts the track's note and plays its instrument with its pitch, volume and pan. |

An event of 0 does nothing, and most events are. A track's first event always sets its pitch, volume, pan and instrument (0x78, often with 0x02 or 0x01 too), which matters because the original never clears a track's state between the sequences a player slot plays.

**Pitch** is the rate in Hz to play the sample at; the voice plays at `pitch / 44,095` samples per output sample, at most 1.99996. The u16's top two bits choose a base and a shift: `(base[w >> 14] + ((w & 0x3FFF) << (w >> 14))) & 0xFFFF`, with bases 0, 0x4000, 0xC000 and 0x1C000 (`0x800D5284`), a float-like encoding that's finer at low pitches. The track keeps only 16 bits, so the pitches that would be above 65,535 Hz (35 sequences have them) wrap round to low ones, a note meant at 84,292 Hz playing at 18,756, over two octaves down. A pitch event wraps on a note it starts or, without one, on the note playing, a glide. The wraps are the sounds as the original plays them, and the port plays them so: among them the opening cinematic's shots (0x060B to 0x061A), the Jundar interiors' music (0x061C), the Overworld's daytime ambient sounds 0x055B and 0x055D, two bodies' hit keys (0x06D6, 0x06E5), and the casts of Immolation, Sense Aura, Weakness, Wraith Touch, Dispel Naming and Photosynthesis, a low rumble under each.

**Tempo** sets how many sequencer milliseconds pass between rows. A sequence starts with a row every 20 (tracker tempo 125). A tempo byte `x` makes it every `2500 / x`, in integers (`125000 / (x × 25 × 2) − 1` calls between rows). The data's tempos run 89 to 196, mostly 118 to 134. The longest sequence is 0x0632, the Expansion Pak's title music, at 4 minutes 6 seconds.

### Made from tracker modules

The sequences are tracker modules in all but name, FastTracker II's (XM) or a close relative's, played out and written down a tick at a time. No name or tool in the ROM says so, but the data does:

- **Pitch.** 28,175 of the 29,518 notes are a whole number of semitones from 8,363 Hz, the rate trackers play a sample at for middle C.
- **Time.** A row is a tracker's tick: `2500 / x` ms is a tick at tempo `x`. In the 65 sequences with 30 notes or more, 99% of notes start on a grid of 6, 8, 10 or 12 rows, which is a tracker's row at its speed (12 may be a speed of 6 with notes on every other row). Most of the longer pieces are a whole number of patterns of 64 such rows: 0x05FD is 15 and 0x05B9 is 16.
- **The rest is effects worked out.** Volume and pan events between the notes are what envelopes, fades and slides come to on each tick, and the instruments they came from can be worked back to the last bit:
  - A tick's volume byte is `min(255, note volume × envelope >> 4)`, both 0 to 64, with the envelope a line between whole points, `y0 + k × (y1 − y0) / (x1 − x0)`, the division towards zero.
  - A note let go fades from the tick after by twice its instrument's fade-out in 65,536ths, as FastTracker II's does. Of 0x061C's five instruments four have notes that are let go, and each by itself gives a fade-out of 128.
  - A pan that sweeps is a pan envelope around the note's, `pan + (envelope − 32) × (128 − |pan − 128|) / 32`.
  - A pitch that wavers is an instrument's own vibrato, `floor(depth × sin(2π × tick × rate / 256))` 64ths of a semitone (0x05DE's is depth 16 at rate 64).
- **Parts that never play.** Some tracks have pitches and a volume in the rows and never start a note, as if their instrument had been lost: four of 0x061C's ten, with tunes in them, at volume 60 and pan 0.

A third of the volume changes (170,800 of 511,769) are all that change the 0 to 15 the player keeps.

**What a wrapped note was meant to be** is still in the data, as the wrap is the player's and not the stream's. All 368 of them are whole semitones before it. In 0x061C a line goes G5, G6, A6, C7, B6 (by the tracker's names) and its C7 plays as an F1; in 0x05B8 an E7 among A6s plays as a D5. So in the music it reads as a bug. 67 of the 368 are over 88,190 Hz, past the voice's own limit of 1.99996, so they'd be flat even without the wrap.

## In the base plugin

- **A sequence** is `aidyn:sequence/0xHHHH` in `records/sequences/0xHHHH.json`, read as it's first played: its tracks, its loop position and its instruments, each naming its sample with its loop. Its event stream is the asset `sequence/0xHHHH.dcm`, as the ROM has it: byte for byte in the original's encoding, so this doc is its specification, and read only when the runtime plays the sequence. It's kept as it is, as a tracker's module, the nearest open format, doesn't hold every one of them whole ([music from a tracker](../systems/audio.md#music-from-a-tracker)); rendering the 476 to audio would lose looping, the sequence's own volume and pan and its voice limits, and take gigabytes; and the 2.67 million events as JSON would be tens of megabytes read at every start, for data nobody edits by hand. A modder replaces a sequence's samples or loops by patching its record and its music by replacing its `.dcm`, which is made from a tracker's module ([music from a tracker](../systems/audio.md#music-from-a-tracker)). Recorded audio from mods is a sequence record too, with an OGG or a WAV in place of the events ([a mod's own sounds](../systems/audio.md#a-mods-own-sounds)).
- **What plays them** is on other records: the sounds engine code names in `aidyn:sounds/0`, the music on the map sets and their chunks, the footsteps by body kind on theirs (`aidyn:footsteps/n`), the audio keys on the entities, and weapons' and spells' sounds on theirs ([audio](../systems/audio.md#where-it-lives)).
- **A sample** is the asset `sample/0xHHHH.wav`, mono 16-bit, with 8-bit samples widened as the original's driver widens them (`b << 8`, above). It has no record. A WAV needs a rate, so each says the pitch its sample is most often played at, which is only for listening to it elsewhere: the player ignores it.
