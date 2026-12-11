# Risk of Copyright

**The game is now the Godot 4.7.2 C# port in `godot/`.** That is where all current work happens and what ships to
itch.io. The s&box project (`Code/`, `Assets/`) is the original and is left alone.

**Detailed notes for every system (files, numbers, tests, the user's asks) are in `godot/NOTES.md`.** Look a system up
there (search for its class or file name) before changing it. With every change, update its line in NOTES.md; only
change this file for a new rule or a new entry in the index below.

## Working rules
- Writing style: no em-dashes, keep it short. Commits reference the playtest issue (#27) or the feature's issue;
  chat-only tasks need no issue.
- Merging: once a change passes CI on its `claude/**` branch, merge it to `main` (which publishes to itch) without
  asking (user's standing instruction). CI screenshots are off unless the user asks (run the workflow by hand with
  `screenshots` ticked).
- Ask before downloading packages. One agent per set of files.
- Never store an API key in the repo or chat; the itch key lives only in the `BUTLER_API_KEY` repo secret.
- Every GitHub issue you create starts with `cc @RockyShark69 @rockyxthexshark-cmd` and is assigned to both (user's ask:
  they don't see issues otherwise).

## Build and test
- Code in `godot/Code` (Core, Game, Player, Weapons, Creatures, Gore, Dock, Net, Test). Levels `godot/levels/*.json`,
  built by `Level.cs`. Main scene `scenes/water_level.tscn`. Build with `dotnet build` in `godot/`.
- Engine (user's PC): `C:/Users/smitt/Projects/godot/Godot_v4.7.2-stable_mono_win64/Godot_v4.7.2-stable_mono_win64_console.exe`.
- Tests: `<godot> --headless --path godot res://scenes/water_level.tscn -- --autotest <flag>`. Each system's flag is in
  NOTES.md; tests marked "needs a window" can't run headless. `--shots <dir>` saves screenshots.
- Checks that must hold use `Check( ok, what )` (`AutoTest.cs`, prints `[autotest] FAIL`; CI fails on it).
- Under `--autotest` wave spawning is paused unless `--waves`; tests spawn what they need. Keep `--waveflow` unassisted.
- Tests that place things wait for the navmesh (`WaitForNav`) and pick open sand with `OpenLane`, never a fixed spot.
  Path searches go through `Nav.Path`.
- CI: `.github/workflows/itch.yml` builds, exports, runs the headless tests and, on `main`, `butler push`es Windows and
  Linux. `bash Tools/godot/release.sh` does it by hand.

## Code rules
- Creatures derive from `Creature`; ones built of shootable limbs from `PartCreature`. Derive and override, don't copy.
- Every mob bursts into gore on death (`MobBurst`, run by `Creature` unless it has `OwnGore`); a new mob gets it for free.
- Place anything on the sea floor with `SeaTerrain.HeightAt(x, z)`; swimmers stay in with `Sculpt.InBounds`.
- Balance (user's ask: nothing one-shots all game): skill blows go through `SkillFx.HitPart`, skill effects scale with
  `PlayerWeapon.UpgradeScale`. Boss pacing is `BossPace`; boss health online is `BossPlayerScale`.
- Online: player and weapon code reads `controller.In`, never Godot's `Input`; the host runs every creature, joiners
  get puppets; hits go through `NetCreatures.Intercept`/`InterceptHealth`; never use `HashCode` for anything shared;
  peer ids in snapshots go through `NetCreatures.WritePeer`/`ReadPeer`. Details under "Online co-op" in NOTES.md.
- Shaders: hold 3D shaders in a static `Shader` field or `ShaderPrep.Shared( Code )`; a new look needs
  `--spawnlag --warmup --record` rerun in a window (cold-cache freezes otherwise).
- Hot paths: no per-frame allocations (LINQ `ToList`, new StyleBoxes, group queries); see "Performance" in NOTES.md.
- Sounds: `python3 Tools/godot/make_sounds.py [names]` (numpy only; each recipe seeded by its name). New sounds need
  no .import file (CI imports).
- HUD: use `UiStyle` helpers and theme colours, sizes through `UiStyle.S()`, labels via `LabelSet`.
- Art: simple, lightly cartoonish cel-shaded shapes in flat colours, nothing photoreal. The player is a robot (robot
  arms and hands, never gloves). Enemies use the classic alien eyes; neon green is for enemies, weak spots and pickups.
- `SmoothKit` lofts and skinned tubes wind clockwise from outside (Godot's front faces).

## Index (sections in godot/NOTES.md)
- Areas: shore terrain (`SeaTerrain`, `AlienReef`), teleporter and wreck site (`ShipWreck`, `LootRoom`, relics), the
  Abyss (`Abyss`, `AbyssProps`, `AbyssMood`), Atlantis (`Atlantis`). Clutter pass, world feels alive (`SeaStir`,
  `AreaLife`), sea mines.
- Bosses: MC-51 (wave 5), Lighthouse Hermit (10), King Raymond IV (15), Davey (20), Lantern Mother (25), Leviathan
  (30), Mermaid Queen (35), Poseidon (40), the Kraken event; the boss pool (`DrawBosses`) and the Deep Diver; boss pacing,
  health and deaths (`BossBurst`); spare ideas.
- Mobs: crab, hermit crab, spider, Bloober, Squilien, Rocky Shark, fish swarms, puffer, bag jelly, cleaner wrasse, angler, sting
  ray, Cave Warden, pistol shrimp, the Champ, mermaids, Atlantean mobs; scenery mobs (garden eels, mimic octopus);
  flanking.
- Robots (`RobotClass`): Rocket (id rambot), Vac, Trident, Hook (4 Barrel Harpoon, Whiplash), Pinball, Eel, Chef, Kraken (Siphon Gun), Captain (Chain Shot Cannon, Anchor Flail, Drop Anchor);
  third person move poses; robot hats; skill trees; Gore Vac; Bubble Cannon; pickups and perks; robot oil.
- Systems: online co-op and downed/revive, controller support, main menu, UI themes, gibs, sounds, radio, emotes,
  performance and shader warmup, playtest batches, model viewer and model review board.
- Tools: Blender scripts write to `godot/assets` (`Tools/blender/*.py`); desktop shortcut
  (`Tools/godot/make_desktop_shortcut.bat`); backlog in GitHub Issues on the "Risk of Copyright Backlog" board
  (Workshop, Todo, In Progress, Done; reworks get a "Rework: ..." issue with the `rework` label).

## The original s&box project (left alone)
Wave-survival FPS in s&box (`jadjoker.risk_of_copyright`): `Code/`, `Assets/`, Blender scripts in `Tools/blender/`
(`creature_helpers.py`, 1 Blender unit = 1 s&box unit). If it is ever touched: check `sbox-cli --call editor_status`
and wait until `IsPlaying` is false before saving code (the user may be playing in the editor).
