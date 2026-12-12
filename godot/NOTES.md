# Godot port: system notes

The detailed notes for each system: files, tuning numbers, tests and the user's asks behind them. CLAUDE.md has the
short rules and the index; look a system up here (search for its file or class name) before changing it, and add a
line here with every change.

- Code in `godot/Code` (Core, Game, Player, Weapons, Creatures, Gore, Dock, Test). Levels are `godot/levels/*.json`,
  converted from the s&box scenes; `Level.cs` builds them at load. Main scene: `scenes/water_level.tscn`.
- Engine: `C:/Users/smitt/Projects/godot/Godot_v4.7.2-stable_mono_win64/Godot_v4.7.2-stable_mono_win64_console.exe`.
  Build with `dotnet build` in `godot/`. The navigation map merges edges at `merge_rasterizer_cell_scale` 0.1 (project.godot): at 1.0, crowded edges (the 2.16x wreck) failed to join and split the navmesh. After each bake `Nav.Mend` drops degenerate, duplicate and sliver polygons on edges three or more polygons claim (logged as `[nav] ... crowded edges`; `Nav.BadEdges`, printed in ship space by the `--teleport` stair probe). Path searches go through `Nav.Path` (`SearchPolygons` 60000), tests too: `MapGetPath` keeps Godot's 4096 cap and gave up partway along the wreck's saloon.
- Tests: `<godot> --headless --path godot res://scenes/water_level.tscn -- --autotest <flag>`. Flags: `--creatures`,
  `--boss`, `--robot`, `--float`, `--devmenu`, `--stations`, `--playtest1`, `--dive-edge`, `--devclick` and `--pause` (both need a window), and
  `--waves --waveflow` (the real start of a run: dive in, enemies must come), `--sea` (the sea floor dressing). `--hitframes` (on `test_range.tscn`)
  and `--flash` need a window, so no `--headless`. `--shots <dir>` saves screenshots.
- Tests that place the player or a creature wait for the navmesh (`WaitForNav`) and pick open sand with `OpenLane`
  (stations, rocks and solid plants stand about the basin), never a fixed spot.
- Under `--autotest` the wave director's spawning is paused unless `--waves` is passed, so tests spawn what they
  need. A test that sets up state the real game doesn't can hide bugs: keep `--waveflow` unassisted.
- Checks that must hold use `Check( ok, what )` in `AutoTest.cs`, which prints `[autotest] FAIL`. The release
  script fails on it.
- Creatures derive from `Creature` (`godot/Code/Creatures/Creature.cs`: health, death, the Killed event, the
  `Creature.Everyone` list, spawn and setup). Ones built from shootable limbs (crab, spider, boss) derive from
  `PartCreature`, which owns the part tree, hit capsules, tint flash, cutting limbs off and loose pieces. A new
  creature should not copy that code: derive and override.
- Art direction: simple, lightly cartoonish cel-shaded shapes in flat colours, not overly cartoonish, nothing
  photoreal. The player is a robot: first person arms and hands are robot parts (`robot_arm` and `robot_hand` in
  `Tools/blender/fps_rifle.py`, shared by the shotgun and axe scripts), never gloves.
- The robot model pass (#27): the third person robot (`Tools/blender/player_char.py`, writes
  `godot/assets/models/characters/survivor/survivor.fbx`; same 16 bones, joint positions and slots frame, body,
  accent, metal, glow) and the first person arms are built from `Tools/blender/robot_kit.py` (exec'd by
  `fps_rifle.py`): lofted superellipse armour shells (`shell`, `loft`), superellipsoids (`blob`), rounded discs
  (`puck`), panel lines (`band`), finger links (`capsule`). Every joint is a ball centred on its pivot that the
  shells either side dome round, so bends never open a gap; the shells are rigid on their bone, and only the ribbed
  waist and neck bellows blend between two bones (`BLEND`, `skin_parts`). Hands are loose fists (palm, armoured
  back, knuckle bar, two-link fingers, thumb) where the old mitten was; POV forearms are a slim shell lapped by a
  wider gauntlet. First person arms keep to the plate, joint and trim slots (the third person gun hides those). 12/12 (user's
  ask: every robot had the same grey hands): `WeaponSkins.PaintArms` paints them in the robot's own paint (plates its body colour,
  joints its frame, trim its accent; `PlayerRig.PaintColours`), so each robot's hands match it.
  Rebuild everything: `blender -b --factory-startup --python Tools/blender/player_char.py`, then `fps_rifle.py`
  for each `RIFLE_VARIANT` (classic, blaster, carbine, marksman, with `RIFLE_OUT`), `fps_shotgun.py`
  (`SHOTGUN_OUT`) and `fps_axe.py` (`AXE_OUT`) into `godot/assets/models/weapons/<name>`; delete the .vmdl files
  they also write. Test: `--robotshots` (a window: the robot from four sides in four paints, close-ups, two
  emote poses, and each gun of Ram-Bot and Hook-Bot in first person).
- The weapon pass (#27, user's ask: every weapon to the robot pass's level). Blender guns (`fps_rifle.py`,
  `fps_shotgun.py`, `fps_axe.py`): `bevel_box` uses four segment bevels with hardened normals (flat faces shade flat,
  edges catch the light) and `tube`/`x_cyl` are lofted turned parts with rounded rims (no smooth shading across hard
  ends); each design got panel detail (rail teeth, pins, selector, gas block, mag ribs on the carbine; bolt shroud,
  barrel band, brake on the marksman; seams, bolts, status light, vents, glowing coils on the blaster; rivets,
  swivels, grip panels on the shotgun; cheek panels, pick collar, grip ridges on the axe). Code-built guns
  (`GunKit.cs`): `Block` (rounded box), `Barrel`/`Strut` (rimmed cylinders, cached meshes), `Band`, `Bolts`,
  `Vents`, `Cap`, `Dial` (gauge), `Lamp` (status light), `Pipe`, and the shared `Grip` (raked grip with finger
  ridges, flared base, trigger and guard, where the rig's right hand closes). Raw Box/Cylinder meshes are gone from
  the gun models; each gun got its own detail (clamp bands, bolts, a gauge or lamp facing the player, vents,
  conduits). The old `Box`/`AlongX`/`Rod` stay for `PickerStage` and the player rigs. Test: `--robotshots --allguns`
  (a window: every robot's guns in first person, at rest and a closer look; `--only id,id` for some robots).
- The bold gun redesign (#27, user's ask "go bolder": each code-built gun clearly new in first person). `GunKit.Hull`
  lofts rounded-square sections (X, half width, half height, centre height) eased along +X for bulging bodies and
  flared mouths. Arc Lance: eel body, dorsal fin, tesla coils, forked tip. Capacitor Mine: battery with +/- terminals. Fish
  Fryer: vat with a fish basket and a flame nozzle. The Meat Tenderiser keeps the giant one-handed mallet (#55). Lantern
  Lure: anglerfish with googly eyes on top. Harpoon: shark-fin sight, lashings, brass porthole on its back. Octopus
  Gun: a kraken cannon (user's ask: no octopus face), iron ship's cannon with a cascabel knob, a glass jar with a
  glowing tentacle tip, a glowing drum, two tentacles spiralling round it. Anchor Flail: chain winch with a ship's
  wheel ("Chain Drum", not "Drum", which the Octopus pose looks up). The camera sees guns from behind, so faces and
  features sit up and back. Muzzles and pose node names are unchanged.
- The rifle has four designs (Blaster, the default; Carbine; Marksman; Classic): `RIFLE_VARIANT=<name>
  RIFLE_OUT=godot/assets/models/weapons/rifle_<name>` with `fps_rifle.py`, listed in
  `godot/Code/Weapons/RifleModels.cs`, picked in the dev menu (Player, Appearance, Rifle) and saved with the
  settings. Tests take `--rifle <Name>`; `--rifles` (needs a window) tries them all.
- The Kraken event boss (issue #30) is being built in stages: `godot/Code/Creatures/Kraken.cs`, model from
  `Tools/blender/kraken.py` (one glb per part, one mesh per material, painted by mesh name). Stage 1 is in: it
  burrows up, its glass dome soaks shots and shatters, the brain is the weak point, tentacles shoot off, it sinks
  when dead. Stage 2 is in (`KrakenWhirlpool.cs`): a ring of lights at `Kraken.FightRadius`, a 5 second warning
  outside it, then a whirlpool carries the player back in. Spawn it from the dev menu (Enemies, Spawn an enemy,
  Kraken). Stage 3 is in (`KrakenSlam.cs`): it sucks players in for a second, rears up to three tentacles and
  slams them along strike lines that lock just before the hit. Tests: `--kraken` (needs a window for shots),
  `--whirlpool` and `--slam`; they freeze enemies so the Kraken only attacks when the test calls `ForceSlam`.
  Playtest round 1 is in: drawn at `Kraken.Size` (2) times the model, slower, mouth underneath, dry mud-crack
  skin (`python Tools/blender/mudcrack_texture.py`), and `KrakenLife.cs` (springy head and tentacle segments, kept
  above the sea bed). Sizes in the Kraken code are in the model's units unless they say metres: multiply by Size.
  Playtest rounds 2 and 3 are in (`KrakenBurst.cs`): the mouth is its own part shown only during the suck, the
  dome is about 30 panes that crack, pop off and blow out as rigid bodies, and on death it swells and bursts
  into `chunk0..15` plus its tentacles. In `kraken.py`, bake every object's transform before joining (a torus
  left with an offset once threw whole material groups to the origin).
  Playtest round 4 is in: `KrakenGore.cs` (spurting bullet holes, hide tearing off at health steps, craters) and
  a far bigger death burst (46 chunks, teeth, jointed guts, lumps, pieces that burst again, goo rain, a beat
  of slow motion). `kraken.py` writes chunk0..N and the game loads them until one is missing.
  Stage 4 is in (`KrakenSpit.cs`): it bites players at its mouth and spits three globs of ink; both irradiate
  (`PlayerAfflictions.Irradiate`: green glow, slow stamina, and damage over time when poisoned). Test: `--bite`.
  Stage 5 is in (`WaveDirector.RollKraken`, `KrakenSpot`): 10% on wave 7, then odds that climb with the rounds
  since it last came (0, 5, 15, 25, 45, 75, 100%), never on an MC61 wave, coming up near the map centre clear of
  the buy stations. Dev menu (World, waves): Kraken next wave, Wave 7; (Enemies, Wave spawning): Kraken waves.
- Boss shove (`Creatures/BossShove.cs`, user's ask 12/4: melee robots stood in a boss hitting it forever): any boss with a player within `CloseRange` 5.5 m of its body for `CloseFor` 4 s (12/6, user's ask: easier to proc and more pronounced; was 4.5 m and 6 s; time away counts back down at `AwayDrain` half speed) winds up 0.9 s (`boss_shove_warn`, louder, a ring spreading out to the reach and a quick one inside it, the screen of a robot in reach rumbles), then blasts (`boss_shove`, louder, a fast ring and a sand shockwave, a big shake and FOV kick): every player within 8 m takes 20 and is thrown 22 m/s out and 8 up, lifted off the sand with `DeepDiver.Knock` and any speed into the boss cancelled first (ground friction used to eat it: 2.5 m, now about 11 m); then rests 7 s. Host side, stepped by `WaveDirector`; joiners are thrown through their velocity, and the host sends the wind-up and blast (`Net.SendBossShove`) so their puppet boss plays the same sounds and rings (look only). `--nettest` checks both show on the joiner (`BossShove.Force`). Off under `--autotest` except `--bossshove` (MC-51, robot held 2 m off).
- Boss pacing (user's ask): every boss rests `BossPace` (4 to 5.5 s, `Creatures/BossPace.cs`) between the end of one attack and the start of the next: MC-51's `AttackGap`, the Kraken's `AttackGapMin`/`Max`, King R. Rockefeller's `kingWait` (the flick too), the Hermit's and the Queen's `Done` (no quicker enraged or ascended), the Lantern Mother's `Done` (0.75 of it Unveiled, her design), Davey and Poseidon at each move's end, the Leviathan's `Act.Wait` between its two moves and its withdraw. Leviathan acid is 8.4 a second and running out of time inside costs `FailedEscapeDamage` (10.5) more.
  Boss damage, playtest 11/30: close attacks (rams, sand ambushes, slams, bites, stabs, swipes, zaps, dives) +20%, shock and
  sound waves (rings, the clap, the whale song, riptide) +10%, projectiles +15%, damage over time (acid, sinking, beams,
  the lamp trail) +5%. MC-51's (the seahorse's) beam since: `BeamDamagePerSecond` 32, 3.2 a 0.1 s tick (user's ask: 1
  less a tick, was 42). The Lighthouse Hermit rests `ExtraRest` (0.8 s) more than `BossPace`.
- The boss pool (user's ask: bosses drawn at random): `WaveDirector.DrawBosses` (the host or offline, at the start of each run) fills
  `BossPicks`: fixed up to 20 (user's ask): MC-51 (shown to players as "Morris the Magnificent": banner, boss bar, model viewer,
  dev menu; code and logs still say MC61/MC-51) on 5, the Lighthouse Hermit on 10, King R. Rockefeller IV (code: KingRaymond) on 15 and 20
  the Deep Diver (`DiverWave`, user's ask: Davey is out of runs for now, his code, test and dev menu spawn stay; the Diver no longer in the
  pool); the Abyss's (25, 30) the Lantern Mother and the Leviathan in either order. Atlantis keeps the Queen (35) and Poseidon (40). `BossKind` reads the draw, else `FixedBossKind` (the old order); a pool boss
  off its own wave has its health scaled by MC-51's growth between the two waves (`PoolHealth`, `HomeWave`). `RandomBosses` is off under
  autotest unless `--randombosses`; the dev menu (World, Waves) toggles it, shows the draw, and its boss wave buttons set the boss first
  (`SetBoss`). Joiners get the boss with the wave (`NetWorld` Pack slot 10).
- The Deep Diver (wave 20 boss in Davey's place, user's design after a giant diving suit; our own look): `Creatures/DeepDiver.cs` (brain, moves, hits, net),
  `DeepDiverLook.cs` (built in code at a man's proportions, about 17 m tall; smoothed pass (user's ask: less cluttered): calm
  canvas and brass shaders, two soft folds per sleeve; attachments cut (user's ask): no lead weights, harness, patches, knife,
  brails, weeds, wing nuts or sea growths, only the jars, hoses, tank, lamp and net remain; model pass 12/4 (user's ask: polished,
  professional, same design; `DiverKit.cs` shapes, `DeepDiverModel.cs`): one baggy lofted sleeve per limb that bunches into soft folds,
  bevelled bands for every ring and cuff (no faceted cylinders), lofted lead boots (sole with bolts, brass toe cap, strap, buckle), a
  sloped corselet yoke with a bevelled rim, collar gasket and rivets, stitched knee pads, the pre-cut plates as stitched canvas patches, a
  domed tank with a valve wheel, hoses swept in one ribbed piece, two-jointed glove fingers; before and after: `--diver --portrait`
  (needs a window). a baggy canvas suit (`CanvasCode` shader), tarnished brass (`BrassCode`), lead boots that step by two-bone reach, a brass
  corselet, a helmet with one great porthole of smoked glass that hides the face; no face is ever shown (user's ask 12/4: a human is in there), shattered it shows only a featureless glow far inside (`Port Glow`), two air hoses to a tank on its back, a specimen net on a pole,
  a belt of glowing jars), `DeepDiverFx.cs` (`SpecimenJar`). It wades in and rests `BossPace` between Boot Stomp (hurts under the boot, sand
  `ShockRing`s), Net Sweep (the hoop scoops a player, `Scripted`, and slams them), Specimen Jar (lobbed at a ring on the sand; a player
  caught is held in a jar until they mash jump `JarMashes`, a teammate shoots it open (`JarIndex`, `JarHealth`) or `JarTime` runs out; the
  air runs out at `JarDps`) and Porthole Flash (charges, then whites out the view of anyone looking within `FlashCone`, `BlindedAt`; no words on the HUD). `HoseShare` of its health into an air hose (parts 3, 4) cuts it (staggered); both cut shatter the glass and the open porthole (eye part
  0) takes `EyeMultiplier` (2.2x) from then. Enraged at half: quicker, two jars, a third ring. Health `DiverHealth` 32000 on wave 15
  (raised for the phased fight: the `--diver --fight` bot, a rifle at 55%, takes about 3.7 min, phases about 82/54/86 s).
  Phased fight (`DeepDiverBrain.cs`, user's ask 12/3: the best boss so far, intelligent, interactive, adaptive to lost limbs, never on
  rails): phase 1 The Collector to `Phase2At` 70%; a break (`Act.Break`, `BreakTime`, hits x`BreakMultiplier`): the tank splits, bubble
  geysers (`DiverGeyser`, every `GeyserEvery` near a player, they launch you 20 m up) and an air line from a buoy plugs into a green
  coupling on its back (`DeepDiverAirLine.cs`, part 11 `CouplingIndex`); phase 2 Leaking to `Phase3At` 40%: shoot the coupling
  (`CouplingShare`) and the line whips away, the suit vents (`Frantic`: shorter rests) and it suffocates (`Act.Suffocate`,
  x`SuffocateMultiplier`), then the line comes back; a second break tears off the lead weights and the line, shatters the glass; phase 3
  Drowning Man: it chokes every ~30 s, leaps, grabs; `LastBreathAt` 10% one last grab. `Air` (0 to 1, shown on the chest panel) leaks from
  cut hoses, the cracked panel (part 12 `PanelIndex`, `PanelShare`), the split tank. New moves (`DeepDiverMoves.cs`): Trawl (net dragged
  through the sand, the whole pole is a wall: jump), Short Circuit (lines on the sand, then arcs: jump), Specimen Release (crab adds,
  `AddCap`, only when players do well), Leap (marked, chained 1 to 3 by pressure, shorter on hurt legs), Grab (lifted to its eye; mash
  `GrabMashes` or teammates shoot the hand `GrabFreeShare`; HUD MASH; squeezes land every `SqueezeEvery` 0.6 s, not every
  frame: the hurt sound every frame was a loud buzz), Ground Pound (fists, rings), Barge (no net arm, or a charge at a far player).
  Playtest pass 12/3 (`DeepDiverStrike.cs`; "make him a threat, attacks miss, more variety, hard to follow"): rests `PhaseRest` x`BossPace`
  (0.4/0.33/0.27), staggers `StaggerTime` 2.4 s; past `ChaseAt` 18 m it breaks into a fast stride (`Striding`, `StrideSpeed` 8 m/s, more
  each phase; longer, quicker, heavier steps); the charge steers after its target (`BargeTurn`); leaps (phase 1 only past 16 m) and charges close the gap from phase 1; close moves step in
  during the wind-up (`Close`), jars and leaps lead a running player. New: Swipe (a quick backhand across the front, `SwipeReach`) and
  Anchor (a hook on a chain thrown at a far player along their run, `AnchorHook`; hooked, reeled to its feet `AnchorReel`,
  then a Swipe). HUD (`HudOverlays.DiverBar`): phase number and name in the title, notches at 70%/40%, its air bar from phase 2. No objective line
  or phase banner any more (user's ask 12/3: no boss instruction text; `Objective`, `PhaseAt` are unused by the HUD).
  Second pass: the last breath hooks a far player with the Anchor instead of grabbing at air; breaks and choking wait for a reel to
  end; the anchor is brass with a glow and a bubble trail (dark iron was lost in the murk); a joiner's copy gets its walk speed from
  how it moves (`PuppetMoving`), so its legs keep up with the stride. Bot numbers (strafing at 6 m/s): about 74% of
  attacks land (was 62%, jars 0 of 7).
  The brain: no fixed order; each move is scored (`Want`: range to its target, phase, limbs, what players do, recency) and drawn by
  weight; targets by threat (who hurts it lately), distance, isolation, mercy on the nearly dead; `Pressure` (damage rate against
  `TargetFight` 200 s, downs, players' health) sets rests, combos, adds, windows and geysers; it covers a weak spot shot hard while it
  rests (`GuardIndex`, x`GuardBlock`). Limbs: no net arm, no net/trawl (barge); no left hand, no jars/grabs (pound); right boot gone, it
  stomps with the left (`StompFoot`). Online: phase, air, line, guard, hop, grab victim and geysers ride the snapshot (`WriteMore`).
  Dev menu: to phase 2/3, cut the air line, crack the panel; the model viewer has both breaks. Tests: `--diver --phases` (every piece
  above, shots need a window), `--diver --fight` (`--speed`, `--dps`; checks length, each phase over 25 s, at least 7 moves, none over a
  third, prints attacks landed and how often it attacks); `--diver --moves --only break2,trawl,short,release,pound,choke,break3,leap,grab,barge` films them.
  Motion (`DeepDiverMotion.cs`): body springs plus two-bone IK for legs (knees forward), arms and the net pole; Stomp lifts the knee and
  slams, Net winds over the shoulder and sweeps the hoop low along the sand, Jar shows the held jar before the whip. `--diver --moves`
  films each move from the side (`--only stomp,net,...`, shots need a window).
  On the ship stage (12/9, user's ask: it dropped into a room near the player, stood on the sand under the hull and
  poked up through the decks): its wave knocks out the breach's plug (`ShipWreck.OpenBreach`, run from its `Setup` so
  joiners' breaches open too: the unseen wall and the silt there are `BreachPlug`, a slam, a sand ring, a banner, an
  async `Nav.Rebake`), it comes down on the sand `ArenaOut` 30 m off the breach (`ShipWreck.ArenaSpot`) and
  `ShipWreck.KeepOut` holds it `ShipMargin` 7 m off the hull. The ship stage's navmesh covers that sand
  (`ShipWreck.StageBounds`). The sand slopes down to deck B's low edge over `BreachRamp` 7 m (the heeled deck ended a
  metre under the sand), and the breach cabin has no bed (it blocked the way out). Test: `--divership`.
  Arrival (`DeepDiverArrive.cs`): a ring and growing shadow mark the spot, it drops from `DropHeight` and slams down (shake, sand
  `ShockRing`, `LandDamage` within `LandReach`), rises and roars. Limbs (`DeepDiverLimbs.cs`): shares of its health into a forearm,
  upper arm, boot or shin tear that piece off (`ForearmShare` etc.); it loses the net or the jar hand, limps or kneels; stumps keep spurting.
  Blood is red (`BloodRed`, it is a man inside): finer drops (`GooJet.Size` 0.4, bursts halved), no shell chips.
  Damage (`DeepDiverGore.cs`, user's ask): the suit wears as it is hurt (`wear` uniform: soot on brass, blood soaking the canvas); each
  hit carves a real wound into the suit's own mesh (`Gore/WoundCarve.cs`, user's ask: no flat discs): a ragged hole you can see into, with
  flesh walls, a blood pool filling it, rivulets running down the body and drips from their tips, a red cloud in the water, a goo jet.
  Shots into one spot grow one crater (up to `HoleMost`, brass `BrassMost`) instead of stacking; brass hits also spark and dent, the
  glass cracks. Joiners see them too (a puppet's `ReceiveShot` replays the host's shot). Test: `--diver` (checks wounds, merging, legs,
  arm, brass, a miss carves nothing), `--diver --wounds` films them fresh, bled and riddled (needs a window); `--nettest` checks a
  joiner's puppet is wounded; at `Stages` (80/60/40/20% health) a pre-cut canvas plate (`BuildPrecut`, seam drawn on) falls off
  and leaves a simple dented hole that bleeds (chest, shoulder, thigh, elbow); bolts pop off; the
  helmet lamp shorts and keeps arcing, a shoulder tears; a side port bursts and the tank splits (underwater versions, user's ask, no
  fire: `DeepDiverVents.cs`, `DiverVent` Short arcs, Air jet, Hot red-hot split; `DiverAirBurst` for blasts; `DiverSlag` hot slag
  on the sand, hurts on the host) as it walks; the belt jars smash, a thigh tears, and it bleeds a trail. Death (`DeepDiverDeath.cs`,
  beats `DeathRear`..`DeathBurst` 5.4 s): rears, clutches, staggers back, drops to its knees, swells as seams split and spurt, the tank
  blows (`DiverAirBurst`), then bursts: flash, air bursts, a sand `ShockRing` (no damage), the helmet blown high, the suit in sinking
  pieces, `BossBurst.Explode`, slag and a silt column left. A beat that throws is skipped, never retried (playtest: a shin shot off
  and since freed as a gib threw in the kneel beat every frame, and it shook on the sand and never burst); `--phases` kills it 30 s
  after a leg comes off, `--fight` checks it bursts, and `--netsoak --only deep` checks a joiner's copy goes too. Chest panel (`BuildPanel`): depth and air gauges and an air tube that
  show its `Air` (the depth needle spins once the panel is cracked). Test: `--diver --damage`.
  Sounds `diver_flash`, `diver_hiss` (`make_sounds.py`). Dev menu: Enemies (spawn; its moves; cut both hoses), World, Waves (Deep Diver
  wave). Test: `--diver` (also the pool's draws; shots need a window).
- Boss health online (user's ask): `WaveDirector.Spawn` multiplies every boss (`IsBossKind`, the Kraken's dome too) by
  `BossPlayerScale(players)`: 1x alone, 1.8x for 2, 2.6x for 3, 3.4x for 4 (`BossHealthPerExtraPlayer` 0.8).
- Mob deaths (user's ask 12/3: every mob, now and later, bursts into gore like the first ones, the Rocky Shark, Squilien and eels):
  `Gore/MobBurst.cs`, two goo bursts, a spray along the shot and one down, a squelch, the mob's own gibs, a shake and visor goo
  within `SplatterRange`, the overkill on a point blank kill; scaled by size (1 is about a crab). `Creature` runs it after
  `OnDied` (`GoreBurst( BurstCentre, BurstSize )`) for any mob that didn't and has no `OwnGore`, so a new mob gets it for free.
  `OwnGore` (their own full burst): crab, hermit, spider, Bloober, Squilien, Rocky Shark, angler, sting ray, mermaid, garden eel,
  mimic, missiles and the bosses. The shrimps, Charioteer, philosopher, turtle, Cave Warden, seahorse, wrasse, puffer and fish
  swarms call `GoreBurst` themselves. Test: `--gibs` kills every mob kind and checks each one bursts.
- Boss deaths (user's ask: every boss bursts like the Kraken): `Gore/BossBurst.cs`. `BossBurst.Swell` swells and shudders a
  boss's look for `SwellSeconds` with goo squirting from its seams, then calls back; `BossBurst.Explode` is the burst (lumps,
  gut ropes, pieces that burst again, goo blast, mist, streaks and a pool, goo rain, shake, visor splatter, slow motion off
  in tests). Used by MC-51, King Raymond, Davey, the Lantern Mother and the Leviathan (its head bursts, the carcass stays);
  the Kraken, Lighthouse Hermit, Mermaid Queen and Poseidon have their own bursts.
- Playtest 11/11 (issue #41): the suit malfunction round (`WaveDirector.SuitMalfunctionEvery`, every 4 rounds, you
  float), the Kraken scales 1.5x per visit (health and dome; the dome starts at 1950, 1.3x the old 1500, user's ask), upgrades cap at 25 (user's ask 12/3: weapons reach the old +400% cap over 25 buys, each worth a little less, +24% down to +8%, `PlayerWeapon.LevelBonusAt`; prices climb 500 a buy for damage, 300 for health; health +15 a purchase, `HealthPerPurchase`, and keeps healing past it; the skill trees' health skills +25 a point, `SkillFx.PlatingPer`),
  slide is a comic head-first dive (lean, fall, bounce, propellers after the landing; `PlayerRig`, `FoldedSlide` is the old pose) with the gun held on the real aim, dock waves and gulls (`DockHouse.DockAmbience`),
  the gun's own bus (`Sfx.GunBus`) filtered underwater. Test: `--round11` (needs a window).
- Controller support (issue #33): `Core/Controls.cs` adds a pad binding to every action at start, tracks the device last
  used (a pad, or keys and mouse) and switches between them, names buttons for the prompts (`Controls.Label`, Xbox or
  PlayStation style) and rumbles (`Controls.Rumble`, also driven by `CameraJuice.Shake`). Right-stick look is in
  `PlayerController._Process`. Aim assist is `Player/AimAssist.cs` (pad only: slows the stick near an enemy and pulls toward it; pause menu slider). Reworked: whole enemies with bubbles sized to them, a sticky target, tracking while you or it move, a pull, a snap onto the sights; the stick has a round dead zone and a turn boost. Gyro aiming (`Controls.GyroRate`: Godot's joypad motion sensors, drift learned while the pad is still; pause menu: Gyro aiming Off/On/While aiming, Gyro sensitivity, Calibrate gyro). A Steam Controller's trackpad and gyro arrive as mouse moves and clicks: with a pad plugged in those don't switch the game to keys and mouse (it was showing "E" and turning aim assist off), and mouse-style look gets the assist too. The dev menu works by pad (focus outline, bumpers change tab, right stick scrolls, B closes, right trigger places an enemy). Tests: `--pad` and `--padmenus` (inject pad events; headless works). Steam Deck pass: a doubled pad (Steam's virtual pad plus the real one, so every press came twice: Start opened and shut the pause menu) is filtered by `Controls.IsMirror`, called first in every `_Input`/`_UnhandledInput` and fed every event through `Root.WindowInput`; the pause toggle is also debounced 200 ms. Pads and the display are logged (`[controls]`, `[display]`). Aim assist toned down (setting key `aim_assist_v2`, default 0.5, no pull from only walking) and guns that steer their shots (`PlayerWeapon.SteersShots`: pinball, Gore Vac, bubbles) get `HomingWeaponShare` 0.35 of it. Under gamescope or on a small screen the game is fullscreen (`GameSettings.Gamescope`/`Handheld`); a window bigger than the screen is shrunk (`FitWindow`); losing focus offline opens the pause menu, regaining it recaptures the mouse. The pause settings list scrolls (`MenuScroll`, `FitMenu` on resize). Test `--resize` (windowed) checks the HUD and menu at five window sizes. Second Deck pass: the stick is not bound to `ui_*` (Godot moved the focus on every stick event, so one push skipped several buttons); `Controls.StickMenus` steps the focus once a push, repeating while held (`TestStick` for tests). Pad menus capture the mouse (`Controls.MenuMouse`) and ignore mouse events (`PadMouse`), so the Deck trackpad can't flash the cursor; device switching runs in `Controls.Observe` off `Root.WindowInput` and logs each switch with its cause. Grounding fix: the ground move adds a tick of gravity, as the floor was missed every other physics tick (half the ticks ran air rules, so stopping and speeding up only worked half the time). On a pad, ground walking (no `GroundOverride`) moves the velocity straight toward the stick's at `PadAcceleration` 55 and brakes at `PadBrake` 36 (stops in about 0.22 s, 0.6 m); the move stick has a 0.12 dead zone and is full at 0.88 (`PadStick`). `--pad` checks start, stop, half tilt and no air ticks on flat ground. Graphics: `GameSettings.FullGraphics` (pause menu; Light is the Handheld default) drops SSAO and SSIL, coarser volumetric fog, smaller shadow atlases, 3D at 80% with FSR (`ApplyGraphics`, also run when a level adds its environment). `Clock.WatchHitches` logs frames over 70 ms as `[hitch]` (GC, shaders built, enemies) to godot.log; GC latency mode is SustainedLowLatency.
- The dock radio (issue #42): `Core/Radio.cs` (autoloaded through `Clock`) shuffles the songs in `godot/assets/music`
  (drop more .mp3 or .ogg files in and they join; playtest 12/3: the three old songs are gone, the user's own
  `dock_song.mp3` is the only one and repeats when it ends; replaced by the user's new version 12/4), on its own `Music` bus with the pause menu's Music volume slider (0 to 50%, `GameSettings.MusicMax`; 12/4, the old 100% was too loud, so the old 50% is now the top; default 35%); the
  dock builds the radio model (`Tools/blender/dock_props.py`, `DOCK_ONLY=radio`) on the hut table and starts it. Test: `--radio`.
  The dock's floating barrels (`dock_props.py` barrel): the iron lids stand 8 mm proud of the staves (12/11: flush, they z-fought and flickered; the glb was patched in place, the script matches). The alien drums' end rims stand 2 cm proud of the ends for the same reason.
  Boss song (12/7, the user's track, new version 12/8 `assets/boss_music/boss_song.mp3`, kept out of `assets/music` so it never shuffles in):
  while any boss with a health bar lives (`HudOverlays.BossUp`, the same bosses as the bars, looked at 4 times a second)
  the radio fades out (`Radio.RadioOut` 1 s) and pauses in place, and the boss song fades in (`BossIn` 1.5 s) on a loop.
  When the boss dies it fades out (`BossOut` 3 s), then the radio fades back in from where it was (`RadioIn` 2.5 s). Dying
  cuts both; a respawn mid fight brings the boss song back. Each boss phase past the first plays it `PhaseSpeedUp` 10%
  faster and so higher (12/7, user's pick: phase 2 1.1x, the Deep Diver's phase 3 1.2x; `HudOverlays.BossPhase` reads
  King Raymond, the Leviathan, Poseidon and the Diver), blended over `PitchBlend` 1.5 s, back to 1x for the next fight.
  Test: `--bossmusic`.
  Wreck site song (12/9, the user's track `assets/area_music/pirate_baning.mp3`): in area 2 the radio loops it in place
  of the dock song (`Radio.WatchArea` swaps on arrival and back on leaving); boss fights swap in the boss song as above.
  Test: `--teleport` checks it plays on arrival.
- A dead player has no gun, HUD or input: `PlayerSurvivor.LocalDead` gates them, and `PlayerRig.DeathCamera` (through
  `PlayerController.CameraOverride`) watches the ragdoll. Test for board items #31 to #40: `--board1` (needs a window).
- Rocky Shark (issue #29): a stone-plated serpent in `Code/Creatures/RockyShark.cs`, model from
  `Tools/blender/rocky_shark.py` (parts in `godot/assets/models/creatures/rockyshark`). It swims like the Bloober
  serpent with a livelier tail; the green radiation holes and eyes are weak points, the rock plates turn most shots,
  a section shot off drops the tail behind it, and a bite can irradiate. Spawns from wave 2 (18% of the mix); dev menu
  Enemies, Spawn an enemy, Rocky Shark. Test: `--shark`. Knocked into the sand (playtest 12/6: anchored sharks glitched into
  the floor) it lands `LandLift` up and, every 8th frame, `OutOfFloor` puts it back on top (tested in `--krakenbot`).
- The sea floor is terrain (issue #35): `Code/Game/SeaTerrain.cs` builds a 224 m height map (the old arena was 76 m) with
  hills, valleys and shelves, a flat basin in the middle (radius `FlatRadius` 30 m: stations, dive crater, Kraken ring)
  and a cliff rim at the edge. `SeaTerrain.Fit` removes the old floor and walls, sets the level's props on the ground,
  moves the cliffs to the rim and spreads copies of the sea life over the hills, and moves the spawn points out to
  44-58 m. Place anything new with `SeaTerrain.HeightAt(x, z)`. Test: `--terrain` (shots need a window);
  `--flat-floor` loads the old flat arena for comparison. Slides survive a moment of air over a crest.
  `AlienReef.cs` adds a coral reef ring round the basin (radius 23-33 m) and patches inside it, recolours about 45% of the
  kelp and coral alien (neon green, black, purple, violet), and 230 glowing floating alien plants (`AlienFloaters`). The
  sea surface has a dark blue hole off the end of the diving board (`water.gdshader` hole uniforms,
  `DockHouse.BlueHoleRadius`), ringed by a low reef after the Great Blue Hole of Belize (`DockHouse.BuildReefRing`, show only).
  Water pass (user's ask 12/3: better, more real wave physics, and why the stilts' outlines showed through): the swell is four
  sharp-crested trains (`wave()`: exp of a sine, crests peaked and troughs flat, deep water speed sqrt(g k)), mirrored on the CPU
  in `WaterWaves.Height` (floaters ride it; up to about 11 inches, under the deck); shading adds short chop trains, see-through
  shallows (the screen behind, bent by the waves and lost in a few feet), light through crests, whitecaps and contact froth. Deeper than 4 m under it the surface is not drawn (its flat square showed as a
  square in the sky from the sea floor and the far areas, 12/3); the sky's surface window stands in.
  The outlines: the water reads the depth texture, so it was drawn in the transparent pass without writing depth, and the outline
  pass (`stylize_compute`) saw the stilts under it; `depth_draw_always` fixes it. The blocky squares in the foam and glow (there
  before too) were `hash21` running out of float precision far from the origin; it wraps the cell index (mod 289) first.
  Sky (user's ask): `Dock/NightSky.cs` swaps the level's murk-only sky for `night_sky.gdshader` (two star layers, a galaxy band
  with dust lanes, a teal aurora low on one side, a ringed gas giant at `planet_dir`, `planet_radius` 0.06 (12/11: half the old size, user's ask), a moon at the level's light). Underwater it
  draws the level's murk gradient (same maths as the procedural sky) with what lies past the fog (`under()`, user's ask): the
  surface overhead as a rippled Snell's window (about 49 degrees round straight up) with the moon in it and a bright rim, light
  rays fanning down, a hazy far range and a darker near range of ridges and spires on the horizon, a dark deep with faint specks.
  `FogSkyAffect` is `UnderFog` 0.55 underwater (was the level's 1, which hid the sky) and `AirFog` 0.1 above, so the haze stops
  painting over it. No TIME in it, so the reflection map only rebuilds on a change. Test: `--water` (checks the swell
  stays under the deck and moves; `--shots` in a window films the sky from the sea floor, then the dock at the level's light
  and at noon).
  `SeaTerrain.Fit` removes the arena's invisible crate and barricade boxes (they were invisible walls). Converted props keep their s&box name in `Level.Kind(node)` (Godot renames duplicates).
- The teleporter and the wreck site (issue #35): after wave 10 `Teleporter.cs` zaps in near the landing spot on clear
  ground (`FindSpot`), and wave 11 waits (`WaveDirector.TeleportAfterWave`, `WaitingForTeleport`) until the player uses
  it. `AreaTwo.Go` rebuilds the ground in place as area 2 (`SeaTerrain.Area`): a flat plain with the sunken liner
  (`ShipWreck.cs`, after the Titanic: heeled 23 degrees (`Roll`; 27 before 12/8, user's ask: more upright, everything on it follows `Frame`), three decks joined by ramps, cabins, a dining saloon, a kitchen,
  broken windows and a breach; boxes merged into a few meshes with box colliders), rebakes the navmesh and starts
  wave 11. Teleporting fades to black behind `LoadingScreen` (a drawn postcard of the dock, the destination, a tip).
  Invisible walls (playtest #27): props `AreaTwo.Go` moves take their colliders along (cleared props free theirs); a grown
  rim cliff keeps its collider's old size (growing it too, remade or scaled, broke the wreck's navmesh: the ship's rooms
  became unreachable). `--teleport` checks no prop collider is left off its prop (`CheckSolidsOnProps`). A game over there reloads the level. Dev menu: World, Waves, Clear wave 10. Test: `--teleport` (shots
  need a window). Sand under the ship (12/8, user's ask: it came up into the hold): `ShipWreck.SandCap` keeps the ground under
  wherever a vertical line meets the hull (the low side leans out over the sand), except the breach ramp; `--teleport`
  checks no floor has sand above it. The mound in the hold was the liner crash's dive craters (built in area 1, left
  on the wreck site): `DiveCrater.ClearAll` (group `dive_crater`) clears them on every area change.
  Floors at the curved bow and stern (12/10, user's report: a spot you fell through onto the sand): each plank is the hull's width at its middle, so `Decks.Edges` lays a strip turned with the hull's line along each side on every floor (bottom, orlop, B, A, main), 1 cm under the planks, short of deck B's stair holes; `--teleport` traces down by the hull on decks B, A and main at both ends (173 holes before).
- Playtest batch (wreck site and combat): `VegetationColliders.cs` makes kelp (a stem cylinder), coral, boulders, reef and
  cliffs solid from their own meshes after placement (before the navmesh); cliffs and reef rocks are solid all the way
  through (`Wedges`: each skin piece joined to the rock's middle; they used to be hollow shells with gaps on top that
  players and enemies fell into) and tagged `RockMeta`. Swimmers don't collide with rocks: `Sculpt.InBounds` keeps them
  `EdgeClear` (32 m) inside the map edge, short of the rim cliffs, and lifts one that is inside a rock out over its top
  (`Sculpt.OutOfRock`). Test: `--rocks`; `SeaTerrain.Fit` moves most of the basin's
  plants out over the hills; star ferns sit near the sand. Severed pieces (`Gib`) float up under water. `EnemyBars.cs`
  draws the red health bars and the stacking damage numbers. The trident shooter (slot 3, `TridentModel.cs`,
  `TridentBolt.cs`) is the Blaster's rig with its gun stripped and a built-in-code gun on the gun bone; its station and
  the three level stations stand by the arrival pad in area 2 (`AreaTwo.PlaceStations`). A pull starts the charge and letting go fires; damage rises with the hold from `ChargeMinDamage` (75) to
  `Damage` (250) at a full 1 s charge (`PlayerWeapon.ChargeTime`, `ShotDamage`), which is also faster and magical. Every trident goes through the first enemy it hits, then heat seeks the next closest `TridentBolt.SeekNext` (2, plus one per Trident Pierce point) within `SeekRange` (20 m, +2 m per Trident Reach point) at `SeekSpeed` (0.45 of Speed; only enemies stop it while seeking) and goes through them, each taking `PierceFalloff` (12%, user's ask) less than the one before. It steers at the nearest of the target's hit shapes (`AimAt`; aiming at the middle sent it circling open water beside a Rocky Shark). Test: `--tridentseek`. Its sounds (`trident_pierce`,
  `trident_flesh`, `trident_charge`, `bubble_pop`) come from `Tools/godot/make_sounds.py`; trail bubbles pop (`TridentBolt.Pop`). `ShipWreck.Kudzu` grows alien
  vines over the hull, deck and deckhouse.
  Invisible walls on the hills (issue #66, 12/6 playtest): the wedges filled the space under cliff overhangs, up to 3.5 m
  out from the rock. Now the player meets the rock's own triangles (`VegetationColliders.Surface`, a concave shape hit
  from both sides) and the wedges are a `Core` body on `Layers.RockCore` that only the inside-a-rock checks see
  (`Sculpt.InBounds`, `--rocks`). Test: `--wallprobe` walks a player capsule over the hills and fails on anything that
  stops it more than 0.5 m from what is drawn.
- Robot classes (`Player/RobotClass.cs`): each robot has its own weapons and mouse 4 move; both swing the axe.
  Every robot walks and sprints `PlayerMovement.SlowerBy` (0.2 m/s) slower than the old 320/470 units (12/4, user's ask).
  Ram-Bot and Vac-Bot have 175 health (user's ask). Ram-Bot: rifle and shotgun, the charged surge (`Jetpack`). Vac-Bot: the Gore Vac (slot 1) and the Bubble Cannon
  (slot 2), and the reverse-thrust blink (`Jetpack.TryBlink`, `RobotClass.Blink`: a tap bursts you the way you move
  for `BlinkCost` power, burning `BlinkGunk` from the tank for `BlinkGunkBoost` more distance and a goo trail; it
  never rams). Picked on the dock at the start of a run (`Game/ClassPicker.cs`, pauses the game; the pause menu's
  "Change robot" until the dive), in the dev menu (Player, Robot class), saved as
  `game/robot_class`; `--class <name>` forces one (tests default to Ram-Bot). `RobotClass.Pick` swaps the kit
  (`WeaponInventory.Replace`, damage upgrades kept). No area builds a trident or Gore Vac station any more:
  weapons come with the robot (`RobotClass.Sells` and `BuyStation.Refresh` still hide one if it turns up).
  Trident-Bot (230 health, user's ask, `Paint` "Trident": teal, #CB4154 shoulders, a plain yellow frame and black metal (the camo
  was dropped, user's choice); in third person the spear's thrust and the surge stab the weapon out along the aim (`PlayerRig.AlongAim`); its surge thrusts the weapon in hand, spear or shooter, forward with a violet glow on its head, `TridentSurge.cs`, `PlayerWeapon.SurgePose`): the trident shooter (slot 1) and the spear
  (slot 2, `PlayerWeapon.Spear`, `SpearModel.cs`): a one-handed thrust (`SpearGrip` bends the right wrist so the fist closes round the shaft; `ThrustCurve`: cock, lunge, overshoot, camera
  jolt) at twice the axe's reach, and the energy shield in the left hand (`ShieldArm`, a `SkeletonModifier3D` that
  bends the left arm to the shield, its forearm through a leather `Strap`; carried edge on at the side, raised to the left of the view with right click to take `BlockShare` (40%, user's ask; Shield Bulwark +5% a point to 65%) of each hit. Healing in
  third person brings bristlenose plecos with hearts (`HealPlecos.cs`). Vac-Bot's `Paint` is "Vac": green and purple
  camo (`PlayerRig.Camo`, wrapped noise blotches; every robot paint slot, the "smooth" finish and the suit patterns read UVs that `PaintUv.Pinned` projects once in the rest pose, per triangle, with tangents, because object-space triplanar on the skinned robot slid over the limbs as they bent; test: `--krakenbot` checks no robot surface is left triplanar) and yellow shoulders. With the
  shield up `ShieldArm` shrinks the left arm away and hides the strap, so no hand shows in first person. Test: `--tridentbot`.
  The Bubble Cannon (`Weapons/BubbleCannon.cs`, model `BubbleCannonModel` on the Blaster rig; the globe's "Loaded"
  bubble regrows after a shot and swells while charging): left click blows a `BubbleShot` (grows out of the bell,
  stretches and wobbles, gentle homing via `GoreBall.NearestToLine`, drifts up, bounces off the world `Bounces` times).
  A tap blows a bubble on release; holding past `PlayerWeapon.TapWindow` charges instead (the Gore Vac's huge shot works the same), and letting go full (`ChargeTime`) throws a Mega Bubble: big and slow, it rolls through and wraps up to `MegaCatches`
  light enemies, splashes heavy ones for triple. A `Pullable` enemy is caught in a `BubbleTrap`: `Creature.Bubbled`
  turns its brain off (`Creature.Frozen` gates every creature's Think), it floats up (`RiseHeight`, `MegaRise`),
  struggles (film bulges, it twists), bubbles push apart. A bubble fired into a trapped enemy inflates it (`Inflate`:
  higher, longer). It pops after `HoldTime` (3 s, user's ask), on a hit of `PopOnHit`+ (bleed ticks don't count), on right click
  (`PopAll`), or in a chain from a pop near it (`ChainDelay`, each link `ChainBonus` harder); the pop splashes within
  `PopRadius` and throws film shards and a fading ring (`BubbleFilm.Shards`, the film shader's `fade` instance
  uniform); the enemy drops and takes `LandDamage` scaled by the height, shoving what is near. In-flight bubble
  splashes spare bubbled enemies. Sounds: `bubble_blow`, `bubble_charge`, `bubble_trap`, `bubble_bounce`,
  `bubble_burst` (`make_sounds.py`). The HUD shows "N BUBBLED". Bubbled crabs and spiders move freely (hits and
  `Pull` skip the navmesh snap), so the Gore Vac can reel a bubble in.
  Test: `--classes` (with `--shots`: the picker, a bubbled crab, a Mega Bubble, a pop, the gun).
- Robot picker (user's ask 12/3, "a turntable ... in the charging tanks ... robots dancing"): `Game/PickerStage.cs`, a
  SubViewport world of its own drawn full screen (the level's 3D is off while it's up, `Root.Disable3D`). A wooden
  room like the dock house inside (plank floor and walls, beams, three warm lamps; user's ask 12/4: wood, calmer). Ten
  glass charging tanks (`GlassRadius` 0.95 m) on a dark wood turntable (`Radius` 4.4 m), one robot each (survivor.fbx painted by `PlayerRig.PaintRobot`); the
  front one wakes (eyes up, readout full) and dances, the rest hang asleep, bubbles and charge rings sweeping up.
  Dances are bone turns from rest (`PickerTank.Pose`, legs by two-bone IK so the feet stay down), one per robot at
  116 bpm: Ram groove, Vac the robot, Trident disco point, Hook sprinkler, Eel body wave,
  Chef stir, Pinball flippers, Kraken tentacles. Few words (user's ask): name, tagline, chips (weapons, move), a dot
  per robot (`Pick1`..`Pick10`), arrows, Play, Back. Left/right, stick, wheel and arrows turn it; 1 to 0 turn to a
  robot, the same key again picks. Test: `--pickershots` (every dance sampled for 16 s stays 3 cm inside the glass and
  under the lid, `PickerTank.Clearance`; CI headless; in a window with `--shots` every robot and
  dance strips, `--dances id,id`).
- The Gore Vac (slot 4, slot 1 for Vac-Bot, `Weapons/GoreVac.cs` as a `PlayerWeapon` partial with `Vacuum` set, model `GoreVacModel.cs` on
  the Blaster's rig like the trident) is all pushes and pulls. Controls (user's choice): right click sucks, left click
  shoots (hold it to charge the huge shot), reload blows. The suction reaches `VacRange` (25 m, user's ask; the pull weakens
  to half by `FalloffReach`) and shows as a `SuctionCone`: a spiral-shader water cone from the nozzle with silt specks
  whirling in (the old flying white blobs were dropped as broken-looking). It takes gibs (`GoreSystem.Gibs`) and goo
  puddles (`GoreSystem.Slurp`) into the tank (Ammo, 0 to 100; ammo stations do not fill it); drags enemies by
  `Creature.Pull` at `PullStrength / Weight` (Weight is max health; crab and spider override Pull to move their nav
  agent; bosses are not `Pullable`), held `HoldOff` from the nozzle; sucks a light weak one apart; tears off limbs at
  half health or less (`PartCreature.Limbs`); tears up starfish, shells and urchins (`SeaDressing.LooseGroup`) as dry
  gibs; tears the nearest sea mine within `MineReach` off its chain (`SeaMine.TearLoose`) and loads it. Caught gibs
  (`SuckIn`) ease off the floor, swirl in with the vortex, speed up, stop colliding and shrink (`Gib.Suck`) over the
  last `ShrinkReach`, then `Gulp` (pitch climbing with a streak, tank slosh, HUD pop). It takes many pieces to fill:
  `GibGunkMin`/`Max`, `PuddleGunk`, `EnemyGunk` (fractions carry over). Shots (`GoreBall`) are made easy to
  land: aim assist picks an enemy just beside the crosshair (`NearestToLine`), they fly fast and nearly straight, home
  gently, and go off near an enemy (`Proximity`); every burst is a mini explosion (`AlienBlast`, goo, damage, a shove).
  The huge shot (needs 100 gunk, `BigBallMin`; it takes a flat 100, so Big Belly's 200 tank gives two, and with the Black Hole bought the whole tank, 100 to `BigBallMax` 200, so one, user's ask; `PlayerWeapon.BigShotCost`) throws bomblets (`SkillFx.Bomblets`: 2, then 3, 4, 5 with Clusterfunk; Gourmet and Bigger Booms per point are `SkillFx.Gourmet` 10/15/20/25/30% and `Booms` 10/20/25/30/35%); a loaded mine goes first as a full blast. Shots kick the player back
  (`LastKick`); a full tank slows you by `FullTankSlow` and sways the view. Lumps a burst throws are `Gib.Recycled`
  (worth 1 gunk), so there is no free ammo loop. It is Vac-Bot's only (no station sells it). Dev menu: Cheats, Give Gore Vac.
  Test: `--gorevac` (spawning paused, the level's mines cleared; with `--shots` for pictures).
- The Abyss, area 3 (waves 21 to 30, user's design): after wave 20 on the wreck site the teleporter leads to
  `AbyssArea.Go` (areas in order through `Areas.Next`; `SeaTerrain.Area` is `Shore`, `Wreck`, `Caves`, `Globe`). A dark
  cavern (`Abyss.cs`, all its distances times `Abyss.Scale` 1.15, user's ask: 15% bigger, the statue and props kept): a flat hub (`HubRadius` 30 m) with the statue, a cave maze in three rings (`Rings`, `Sectors`; a
  random spanning tree of openings plus loops, fixed seed) of rock walls built from rough boulders (`RockBuilder`, convex
  colliders on World and Plant, `RockMeta`, so shots stop, the navmesh goes round and swimmers are lifted over), four
  straight main tunnels kept clear (`MainTunnels`, `TunnelHalfWidth`) with rock arches, eight cave mouths at the edge
  where the spawn points go (`Mouths`, `SpawnSpots`), a rock roof (`RoofAt`, solid after the navmesh, `AddRoofCollider`)
  with stalactites and a skylight. Swimmers stay under `SwimCeiling` (`Abyss.KeepIn` via `Sculpt.InBounds`).
  Maze walls are `WallRise` 2.5x their old height (playtest #27: players got over them), capped 2 m over the roof.
  `AbyssStatue.cs`: our own robed figure with raised arms on a stepped base (after the user's photo of a sunken
  statue, not a copy) wearing Poseidon's head (`Poseidon.StatueHead`, user's choice; eyes faintly lit), a coral crust shader, a spotlight and beam down the skylight, fish circling.
  `AbyssMood.cs`: the darkness (ambient, murk, sun, no caustics, the backdrop hidden; `Leave` restores the shore's light; `Darken(level, depth)` mixes shore 0 to Abyss 1, and the wreck site and Atlantis are `WreckDepth` 0.5, user's ask: deeper each stage) and a
  `HipLantern` on every player (warm light at the right hip, the lantern model on the rig, `PlayerRigLantern.cs`).
  The ally spider has a white headlamp at its glow ball (`SeaSpider.Headlamp`); `Areas.BringAllies` brings it through
  teleporters. `AbyssProps.cs`: glowing moss clumps and lamps down the main tunnels (thicker toward the hub), stalagmites,
  treasure chests (`TreasureChest`, `ChestWallClear` 2 m off the walls since playtest 12/2: walk up, it opens, 400 points and an ammo box; `MimicShare` are mimic octopuses,
  `MimicOctopus.Disguise.Chest`; chests and chest mimics keep `AbyssProps.ChestGap` (20 m) apart, user's ask), diver skeletons in brass helmets, bone piles, anchors, rowboats; glow bulbs drift in
  the corridors. No Kraken waves in the caves. Dev menu: World, Waves, Teleport to the Abyss. Test: `--abyss` (with
  `--shots`, a photo tour and a map view).
  Solid as drawn (user's ask: nothing to get inside): each boulder's collider is the hull of every point it is drawn with,
  stalagmites and stalactites have their own hulls (stalactites on the roof body, not `RockMeta`), skeletons boxes, the
  statue figure hulls of its pieces (`FigureSolid`); the base steps are wound clockwise and drawn down into the sand (`--statue`: pictures of it from round the hub). After the bake `Nav.KeepConnected` drops navmesh not joined to the
  floor (patches on wall tops and in pockets). `AbyssSolidTest.cs` (in `--abyss`): wall holes, walking into walls and
  props (eye clear of the drawn rock), the statue, navmesh in rock, enemies chasing through the maze.
- The Abyss's keys (`Game/AbyssKeys.cs`, user's design: nothing drew players out of the hub): `AbyssKeys.Count` 8 (5 until the 12/6 playtest, issue #68: five in the far ring, three in the middle) golden
  keys (`KeyPickup`) over stone plinths, 3 in the outer ring and 2 in the middle one, off the walls, props and main
  tunnels, spread out (fixed seed 5151, so every machine lays the same), each with a faint beam to the roof. Walk within
  `Reach` 1.8 m to take one: a flash, a bell, a spark arcs to the statue and one of five lamps on its base lights. The
  way on to Atlantis is the hole under the statue, in place of the teleporter (user's pick): after wave 30, with every
  key found, `Teleporter` spawns in its `Hole` form at `AbyssStatue.HoleAt`, the statue grinds `SlideDistance` 12 m
  aside over `SlideTime` 4.5 s (`AbyssStatue.SlideAside`), and walking onto the hole takes everyone through (the use
  prompt works on its rim too). The HUD shows `Keys n/5` beside the wave line, and after wave 30 "Find the keys to
  open the statue". Online: the host keeps `AbyssKeys.Mask` (sent in the wave state); a joiner asks with
  `Net.RequestKey`. Sea mines keep 6 m off the keys. Test: `--abysskeys` (with `--shots`, the key, its beam, the lamps,
  the slide and the hole); `--atlantis` takes every key first.
- The Abyss's bosses (user's picks): the Lantern Mother on wave 25 (in place of the Blind Warden, user's ask) and the Leviathan on wave 30
  (`WaveDirector.LanternWave`, `LeviathanWave`, `BossKind`; health `LanternHealth` 40000, `LeviathanHealth` 60000 (52000 in the boss health pass, #64, then more with its second phase, playtest #27); every boss got +10%, then about +25% rounded to the nearest 1000, user's asks).
  The Lantern Mother (`Creatures/LanternMother.cs` brain and moves, `LanternMotherLook.cs` build and motion, `LanternMotherFx.cs` the
  `MotherHook`): a giant angler queen built like the angler at `Size` (3.6) times its units (the angler's `SkinShader` recoloured, with
  `wake` lighting her veins), pale veil fins, glowing needle teeth, the classic alien eyes, and her lure on a long stalk, the weak spot all
  fight (part 4). She comes in over the hub (`HubEntry`), circles the nearest player (`SwimSpeed` 5.4, 8% up in playtest 12/2; `Orbit`, kept in the hub by `Keep`) and rests
  `BossPace` between six moves (`Force`; dev menu): Lights Out (the moss lamps go out one after another through `LampLevel`, which
  `AreaLife.Flicker` multiplies in; she slips behind a player and lunges; `RelightShare` of her health shot into the lure relights them and
  she breaks off), Hypnotic Lure (players looking within `LureCone` of the lure are drawn to her mouth and their view pulled onto it,
  `LocalCharmed` tints the HUD edges green; `LureBreakShare` into the lure breaks it; reaching her is a bite), Gaping Lunge (a glowing
  strip marks the path, locking `LockBefore`; the mouth, part 6, takes triple while she lunges; she bites and throws whoever she runs down;
  playtest 12/2 dropped the swallow into her throat, a repeat of the Leviathan's stomach), Snuffing Breath (playtest 12/2: she swells for
  `BreathWindUp`, then blows a black current in a `BreathCone` cone to `BreathRange`: a shove, and `HipLantern.BlowOut` puts each player's
  lantern out for `LanternOutTime`; the skylight's beam and the statue light, `AbyssStatue.Light` and `Beam`, go out for `SkylightOutTime`
  6 s, `SkylightOut`), a snap at anyone within `SnapRange` of her mouth between moves (`Act.Snap`, `SnapCooldown`; not a paced move), Brood Call (young anglers through `WaveDirector.SpawnAt`, at most `MaxBrood`; the lure
  hangs low and takes `BroodLureMultiplier`), Hook Volley (`HookCount` `MotherHook`s in a fan; a hook reels a player to her mouth for a
  bite; shooting a hook, part 9, snaps its line, so does `HookBreakShare` of her health). At half health she is Unveiled (veils torn off,
  a second lure, part 10, shorter rests, longer dark). Phase 3 (user's ask 12/8, `LanternMotherSun.cs`): at `SunAt` (25%)
  the Drowned Sun (her lure swells into a sun, the Abyss stays dark and the skylight out for the rest of the fight, shots
  no longer relight it; rests 0.65 of `BossPace`; boss bar "THE DROWNED SUN", `Phase` 3 for the boss song), and four new
  moves join her bag: Will-o'-Wisps (`MotherWisp`, 8 false lures home in on players and burst, parts 40+, shot they pop,
  kept under the roof and out of the rock), Abyssal Gulp (inhales players in front to her mouth, mouth triple, then a
  cone of bone shards that cover stops), Spore Fall (`SporeDrop`, rings round each player, only where nothing is overhead,
  then spores burst), Dark Hunt (she goes dark and strikes from behind 3 times; her lure flashes first;
  `LanternFlicker` makes the robot's `HipLantern` gutter when she's near). At `LastLightAt` (10%, user's ask 12/8, was 6%) the Last Light: she
  curls round her charging lure; `LastLightShare` shot into it stuns her (`StunTime`, `StunMultiplier`), else it blasts
  everyone who can see it (hide behind rock); again after `LastLightAgain`. Animation pass: her fins spread or wrap,
  she banks into turns and pitches per move (`LanternMotherLook.cs`), and every move has effects (`LanternMotherFlair.cs`).
  Her swell scales evenly now (Jolt refused the uneven scale on her hit bodies). Dead, every lamp comes back on at once and she bursts (`BossBurst`). Sounds
  `mother_*`. Joiners get her move, the dark and the unveil in the snapshot; their hooks are harmless copies. She hovers at least `Belly` (her model's depth under her
  middle, measured at setup) over the floor (playtest 12/2: her belly went into the sand). Test: `--lanternmother` (phase 3 too); `--netsoak` with `--area caves` runs her on a joiner.
  The Cave Warden (`Creatures/CaveWarden.cs`, the Blind Warden made an Abyss mob at half size then 5% up, feelers half as long, user's asks; `EnemyKind.Warden`,
  `WaveDirector.WardenChance` 10% of Abyss waves, at most `MaxWardens` 2, health `WardenBaseHealth` + `WardenHealthPerWave`): the old
  boss's model drawn at `Size` 0.525 under a "Rig" node, with two glowing alien eyes now (part 7) instead of the sealed ones; no hearing.
  It stalks the nearest player along the navmesh (`PathStep`, both ends snapped onto it; it slides along walls; if it gets no nearer for `StuckTime`
  with no player within 18 m it is moved `UnstuckHop` on along its path, `KeepComing`, playtest 12/2: two never found the player), braces and charges one it sees between `ChargeMin` and `ChargeMax`
  (into rock it crashes and is dazed for `DazeTime` 1.4 s, gills open, triple damage), claps a stunning `ShockRing` at a player in front, flicks
  `WardenRubble` at one behind, and Shell Up: `HeavyShare` of its health taken inside `HeavyWindow` makes it tuck in behind its claws for
  `ShellUpTime`, shots from in front taking `ShellUpMultiplier` (the brain in its back, part 8, still lands). It dies into pieces, no
  boss burst. Dev menu: Enemies, Spawn an enemy, Cave Warden; Enemies, Warden moves. Tests: `--warden`, `--wardenplace` (placing it).
  The Leviathan
  (`Creatures/Leviathan.cs`): its body is `Segments` following its head's trail. It aims from above the roof (a mark that
  follows, then locks `LockBefore`) and rams down through the skylight (a shock ring, `FallingStalactite`s on the same
  seed on every machine, a glowing crack and a light in the roof each ram), rests `RestTime` (2.2 s, user's ask) with eyes and blowholes open, then does
  two of the coil sweep (half buried round the hub at `SweepRadius`, its back under 1 m so you can jump it), the whale
  song (`SongWave` cone: shove, Slow and Ink curses), the swallow (pulled to the mouth, held `Scripted` in a stomach room at
  `StomachAt` far under the map; its wall and ulcers are weak spots and `StomachEscapeShare` (9%, user's ask) of its health shot off, or
  `StomachTime`, spits you out) and the brood (barnacles burst into puffers and an angler, `WaveDirector.SpawnAt`), then
  withdraws and rams again. Second phase "The Deep Rages" at `Phase2At` (half health, a notch on the bar, name + "THE DEEP RAGES";
  user's ask, playtest #27; `Phase` synced): it roars, cracks the roof and drops stalactites (`Enrage`), then aims, dives and
  rests faster (`AimTime` 2.3, `DiveTime` 1.15, `RestTime` 1.7), sweeps faster, does three moves after each ram (the brood always
  among them), each ram sends two shock rings 0.6 s apart (`SecondRing`), waits are 0.7 as long, and between moves it marks and
  drops a stalactite on every player every `RockfallEvery` 1.8 s (`Rockfall`; the host only, so a joiner sees the mark late:
  known gap). Its look is the first one again (user's ask: the alien pass with eight almond eyes, lure whiskers and green veins read goofy): small glowing blue eyes under bone brows, a knobbly snout, the whale jaw, blue lights down its flanks that flare with a pulse running head to tail before an attack (`SkinShader` `charge`, `seg`). Dead, it slumps across the hub (`LeviathanCarcass`, kept in `Abyss.Root`); a segment heading for the statue turns along its rim and never lands within 7.5 m (CI once caught it curling through). On boss wave 30 the
  `AreaLife` skylight pass is skipped. Sounds `warden_*`, `mother_*`, `leviathan_*`, `stomach_gurgle` (`make_sounds.py`). Dev menu:
  Enemies (spawn both bosses; their moves), World, Waves (Lantern Mother wave, Leviathan wave). Tests: `--lanternmother`, `--leviathan`
  (shots need a window).
- Spare boss ideas (from the wave 30 list, not built; the user may swap one in; the Lantern Mother was built for wave 25): the Stalagmaw (the cave is the creature: a mouth in the hub floor, stalactite tongues, rock spit, cave-ins; eyes open in
  the tunnel walls), the Statue Wakes (the hub statue: stomp rings, boulder throws, a regrowing coral crust over glowing
  veins, a stone trident sweep, eye beams), the Eel King (five moray heads from the cave mouths, each with its own health;
  the body bursts out when four are down).
- Atlantis, area 4 (waves 31 to 40): after wave 30 in the Abyss the teleporter comes again (`WaveDirector.NextTeleportWave`,
  `ThirdTeleportAfterWave`) and `AtlantisArea.Go` (it also clears the Abyss and puts the light back, `AbyssMood.Leave`) rebuilds the site as Plato's ring city under a giant glass globe
  (`Atlantis.cs`: island temple of Poseidon with a gold statue of Poseidon, dry canals a storey down (`CanalFloorY`, a lower floor
  dressed with rocks, coral, kelp and ruins; `SeaTerrain` sinks the ground under them), bridges, 8
  avenues, 116 marble/obsidian/crystal buildings, a turning green crystal heart, the globe on a black and gold base).
  Walk-in halls and quarters (issue #76, user's pick 12/6 from #71, `Game/AtlantisHalls.cs`): 12 hollow halls (`Halls`,
  three a quarter) stand in the district rows in place of plots (`UnderHall`): bathhouse, library of scrolls,
  observatory, market hall, treasury, forge, throne room, armoury, barracks, hall of statues, temple of the tides, map
  room, each furnished (`Furnish`) and lit inside in its quarter's colour plus a warm light. A door to the street with
  the name over it (Label3D); a ramp up to the roof through a hatch (no rails, stepped on from its side); a walled roof
  (gold parapet) to fight from. The four on the outer row are deep (9.1 m) with a balcony floor (`BalconyAt` 4.2 m, a
  railed ramp up to a landing, `DeepRoof` 8.5); the rest one floor (`ShallowRoof` 5.8). Furniture keeps clear of the
  ramps' feet (the forge's furnace and the barracks' bunks on the right wall). Colliders match what is seen (racks
  per shaft, round pedestals and posts: no invisible walls). Quarters (`Quarters`, `QuarterOf`, cut by the 0/90/180/270
  avenues): Tide (teal, 0-90 degrees), Coral (90-180), Crown (purple, 180-270, the Kraken plaza's side) and
  Sun (gold, 270-360); each has its roofs, street light, lamps on its middle avenue, banners and the halls' windows in its
  colour, and signposts (Y-billboard Label3D) on its middle avenue at 56.5 and 34 m listing its halls; at the arrival,
  "< SUN QUARTER" and "CROWN QUARTER >". `--atlantis` walks to every hall's floor, balcony and roof (`HallPlaces`) and
  with `--shots` takes `HallViews` (throne, library, bath, armoury: outside, inside, the throne room's roof).
  Buildings use `MeshKit` (shared with `ShipWreck`). Stations stand behind the arrival pad, spawns on the ring street
  at 65 m, the Kraken comes up in the west plaza (`Atlantis.KrakenCentre`). Test: `--atlantis` (shots need a window).
  The whole hull (issue #72, user's picks 12/6: too little inside, hard to find your way; tilt kept): under deck B an
  orlop (`FloorHold`) holds the engine room (stern to `EngineEnd`: the engine on the low side, flywheel, two boilers
  with lit furnace doors, orange work lamps) and the cargo hold (`EngineEnd` to `HoldEnd`, through a bulkhead doorway
  where #73's hold doors go: crates, barrels, a motor car, teal lamps, the middle kept clear for the way on). The way
  down is a stair from deck B's stern room (`SternStairTop`..`SternStairBottom`, high side, railed). The bow has crew
  bunks and the chain locker on deck B and the crew's mess on deck A; a wheelhouse (`Bridge`) stands on the main deck
  ahead of the deckhouse. Each section has its own light colour (crew blue, engines orange, hold teal) and `Signs`
  (Label3D) at the turns. `--teleport` walks to every room in `ShipWreck.Rooms` (13 now) and holds the wave 12 suit
  malfunction off while standing in each; with `--shots`, pictures of the new rooms.
  Bigger and taller (12/6, user's ask: even more massive, more floors filled with stuff; #72): `Scale` 2.5 (from 2.16;
  the plain, `SeaTerrain.PlainHalf`, grows with it, the site stays `WreckHalfSize`). The deckhouse is three storeys
  (`Storeys`, `StoreyFloor(k)`, `HouseWalls`; `House`): the lounge (sofas, rugs, a grand piano, a bar, palms), the gym
  (rowing machines, bikes, a mechanical horse, weights, a punching bag) and library (shelves of books, reading tables,
  a globe), officers' cabins either side of a hallway and the smoking room (card tables, leather chairs, a fireplace,
  paintings); stairs inside on the high side; lifeboats in davits on the roof between the funnels. A second orlop at
  the bow (`ForeHold`, `ForeHoldStart`..`ForeHoldEnd`, down `BowStairTop`..`BowStairBottom` from the crew's quarters):
  a drained, tiled swimming pool with sand in it and a diving board, and the baggage room (steamer trunks, cases).
  Captain's keys are 6 now (the smoking room and the pool in place of the kitchen). `--teleport` walks 20 rooms.
  The captain's keys (issue #73, `Game/ShipKeys.cs`): `ShipKeys.Count` 5 keys at `ShipKeys.Spots` (bridge, crew mess, a cabin
  not a loot room, kitchen, engine room) on strongboxes, laid by `AbyssKeys.PlaceShip` after the bake (the same keys,
  mask, net sync and HUD as the Abyss's; `AbyssKeys.OnShip`, `InPlay`, `Count` per area). The hold's doors (`BuildDoors`,
  a solid StaticBody on World, so the navmesh still runs through) stay shut with a lamp per key on the bulkhead; the last
  key opens them (`OpenDoors`). After wave 20 the way on comes only with every key, at `ShipKeys.HoldCentre`, leaning
  with the ship (`ShipWreck.Turn`, set in `Teleporter.Spawn`). HUD: "Captain's keys n/5", then "Find the captain's
  keys to open the hold". Dev menu: World, Waves, Find every captain's key. Test: `--shipkeys`.
  Playtest 12/10 (two keys not found: the bridge and the smoking room, both up the stern grand stair to the main deck):
  the HUD names the rooms left once three or fewer keys are (`ShipKeys.LeftNote`); the main deck's opening over that stair
  is the stair's own width (`StairHalf`; it was 0.4 m wider each side, a slot you fell through beside the stair's top).
  `--shipkeys` also walks the robot to every key from the arrival with its own movement (`Test/BotInput.cs`, the test
  holds the buttons; it keeps one route, as planning again every second flipped between two ways round the stair's top). That takes about 5.5 min, so CI gives `--shipkeys` 600 s (other tests 300).
  Fights in the ship (issue #74, user's pick: both): on the wreck site walkers (`WaveDirector.ShipWalkers`: zombies, crabs,
  hermit crabs, spiders, pistol shrimp) can come out in the ship's rooms (`ShipWreck.SpawnRooms`, on the navmesh, the hold
  only once open, not the cabins with loot doors): `ShipSpawnChance` 0.2 while everyone is outside, `ShipSpawnInsideChance`
  0.6 while anyone is in (`ShipWreck.Inside`), at least `ShipSpawnAway` 14 m from every player, picked among the
  `ShipSpawnNearest` 5 rooms nearest the players (the ship is long: hallway to saloon is about 200 m on foot by the grand
  staircase). An ammo station (`BuyStation.CreateShipAmmoStation`, 250, brass) stands in the dining saloon against the high
  side (`ShipWreck.AmmoLocal`), leaning with the ship; it is not in the "buy_station" group, so it stays with the ship when
  the level's stations move. Test: `--shipfights`.
  In the ship stage nothing spawns until a room is on the navmesh (it bakes just after the stage starts): before, an early
  spawn fell back to the sea outside the ship. `--crew`, `--shipfights` and `--shipkeys` wait for it (`WaitForShipNav`); all three were flaky in CI. `--crew` gives the cook and steward 6 goes at their throws (a table can block one from where it rose).
  `Nav.Path` into or out of the ship goes by `ShipWreck.Breach` in two searches: one search from the sand to a room ran past
  `SearchPolygons` ("not find the most reachable polygons") and the walker headed straight at the hull.
  The ship's light (12/6, user's ask: the wreck darker, the ship too dark inside and all one colour): `ShipMood` splits
  the ship into 16 zones (`ShipMood.Zones`, ship space boxes), each with an interior reflection probe giving its own
  ambient colour, a fog volume taking out most of the sea's murk (`MurkCut`), a thin haze in its colour and a soft fill
  light. Second pass: colours muted (`ShipMood.Saturation` 0.55), ambient and fill lower, the deck B hallway a pale
  dim bulb (it glowed orange). Ship lamps light the haze at `LampHalo`.
  Ship textures (12/6, user's pick: scanned): CC0 ambientCG sets in `assets/textures/ship` (SOURCE.txt), colour, normal
  and roughness, via `ShipTextures.Scanned` (object space triplanar, a material's colour tints it). The pool is drained:
  `tile_silt` floor, silt mounds, a dull light (its aqua read as water). AutoTest `--look <name>` shoots in another
  screen look; the ship shots wait 1.2 s per view. `hull_black` went 0.07 to 0.13 (the rooms' walls were black).
  `AbyssMood.WreckDepth` 0.5 to 0.65. The view model's key and rim lights no longer light the volumetric fog
  (`LightVolumetricFogEnergy` 0): they made a big glow in front of the camera everywhere in the murk.
  The wreck is built at `ShipWreck.Scale` (1.2, then 1.8x that, 2.16, user's ask: room for loot rooms) through its frame; the sand heaped against it
  grows with it (`Grown`). The wreck site is wider for it (`SeaTerrain.HalfSize` is per area: `WreckHalfSize` 165 m there, `BaseHalfSize` 112
  elsewhere), the plain (`PlainCentre`, `PlainHalf`) grew with the ship, and `AreaTwo.Go` moves the rim cliffs out (grown, `RimStretch`) and spreads
  the sea life past the basin over the new hills (`Spread`); sea mines reach `HalfSize - 24`. CI's screenshots include `--teleport` (the ship views); they are off unless asked (user's choice): run the workflow by hand with `screenshots` ticked.
  Loot rooms (`Game/LootRoom.cs`, user's ask: a reason to go inside): four deck B cabins (`LootRoom.Picks`, two rare with brass bands, a gold
  plate and gold light) get a shut door, built after the navmesh bake so the cabins stay on it. A player near opens it (every machine);
  the host spawns guards inside (crabs, hermit crabs in rare rooms; 2, 3 rare, +1 a player past the first) through
  `WaveDirector.SpawnGuard` (health by the wave, not in the round). The chest stays locked while any enemy is in the cabin (a ship space
  box, so puppets count), then each player claims it once on their own machine: common `CommonPoints` 600, every gun filled, full
  health; rare `RarePoints` 300 and a relic rolled for that player, floating over the chest. HUD: the prompt panel
  (`LootRoom.HudPrompt`) and the relics held in their own row (`GameHud`, drawn with the pickup icons: over the pickups and the skill token line, icons only, no names (user's ask 12/10; Hermit's Shell gets a ring while its shell is up), so nothing in the corner sits on them; user's ask 12/10; the old text list sat on the pickups;
  icons `relic_<id>.png` with the pickups, `Relics.Icon`, made by `python Tools/godot/make_relic_icons.py`; `--lootrooms` checks every relic has one and two are drawn (`GameHud.RelicIconsShown`); `--hudshots` holds two relics, pickups and a token for the crowded corner).
  Relics (`Player/Relics.cs`, user's picks): Siren's Pearl (kills heal 5), Drowned Doubloon (+15% points, in `AddPoints`), Angler's
  Lantern (a hip lantern carried everywhere, twice as far), Kraken Ink Sac (under 25% health an `InkCloud` decoy for 3 s, once a wave),
  Hermit's Shell (still 1 s: 30% less until you move, `Jetpack.StillFor`), Pufferfish Spine (an enemy that hits you within 4 m takes 15
  and is shoved), Shark Tooth Necklace (+25% on enemies under 30%), Eel's Spark (every 10th shot zaps 2 near it, `SparkDamage`); online
  only: Lighthouse Lens (a ping from you marks the enemy 5 s, sent with the ping; teammates do +10% to it) and Lifebuoy (station rebuilds
  take half the time, they get up with 60%; `RebuildSpeed`, `RebuildShare`). Hits dealt go through `Relics.OnHit` at the top of `NetCreatures.Intercept`/`InterceptHealth` (the local
  robot's only, before it is sent), hits taken through `Relics.Absorb` in PlayerPerks. Relics are each player's own (never shared online:
  each machine rolls and keeps its own robot's), at most 2; with two held the chest asks: tap use to pick which to give up, hold to
  swap (the one given up stays on the chest). A new run clears them. Test: `--lootrooms` (shots need a window).
  The island statue is Poseidon's own rig in gold (`Poseidon.BuildRig`, `BuildStatue`); the globe glass is a fresnel shader. Districts have their own roof colours, vines, banners, coral gardens and plazas
  (fountains, broken columns); arches span the avenues (the purple strip under each lintel hangs 8 cm below it: flush, it flickered, #27); `AtlantisFish` schools swim through. The canal floor has two market stands (one sells cheese), barrels and
  sacks of gold (`MarketStand`, `Barrel`, `GoldBag`). Dev menu: World, Waves, Teleport to Atlantis (stage 4).
- Poseidon (wave 40 boss, `WaveDirector.PoseidonWave`, the last wave in Atlantis, health `PoseidonHealth` 90000 (75000 in the boss health pass, #64, then more with his second phase, playtest #27) (+25% with
  the move from wave 30, then +10%, then about +25% rounded to 1000s, user's asks), takes MC61's place that wave) and the seahorse: built in code
  with `Sculpt` helpers (`Code/Creatures/Poseidon.cs`, `Seahorse.cs`). Poseidon floats and swims (tail wave), vanishes
  and reappears through whirlpools near the player inside the map (`Sculpt.InBounds`), throws tridents with the
  player trident's bubbles, throws a whirlpool that carries the player to him for a stab, and summons seahorses
  (`WaveDirector.Adopt` puts them in the wave). Dev menu: Enemies (spawn both, Poseidon attacks), World (Poseidon
  wave). Test: `--poseidon`. Looks: gold armour and collar, veins (`Veins` in `BuildRig`), tail scales baked into meshes with
  `ScaleShader` (hex lines), hands pinned to the chest's colour. His whirlpool sweeps the player up and carries them back
  to him (`Grab` with the vortex); on death he swells and bursts into loose pieces (`Burst`). The held trident is leant
  off the forearm in `Animate` so it never passes through his arm.
  Playtest #27 (user: his moves didn't feel great and he almost never hurt you): tridents fly at `TridentSpeed` 34 (was 24),
  lead the player fully (`TridentLead`), come as a fan of `Volley` 3 (`TridentSpread` 0.14 rad) and hit within
  `PoseidonTrident.HitRadius` 1.2 m (was 0.8); the whirlpool runs at 7.5 m/s, pulls from 8 m and catches at 2.8 m, the stab does
  45. New close move, the Tidal Slam (`Mode.Slam`, `StartSlam`, picked when the player is within `SlamRange` 22 m): trident
  overhead for `SlamWind`, a surge to just short of where the player is heading (`SlamRush`), then he drives it into the floor
  (`SlamDamage` 38 within `SlamRadius` 4.5 m, a throw) and a `ShockRing` runs out (`SlamRingDamage` 24, jump it). Second phase
  "Wrath of the Sea" at `Phase2At` (half health; notch, bar name; `Phase` synced in `PoseidonNet`): whirlpools burst round him
  and he vanishes (`Wrath`), then swims faster and closer (`SwimSpeed` 7, `KeepAway` 11), rests 0.65 as long (`Rest()`),
  comes up from a vanish ready to strike, vanishes more often, throws 5 tridents a volley and whirlpools in threes (joiners see
  the side ones as harmless `PoseidonVortex.Ghost`s), slams with two rings and keeps up to 8 seahorses. Test `--poseidon`
  checks a volley hits a player running sideways (2 of 3), the slam hurts, and phase 2 starts.
  Third phase "Lord of the Deep" at `Phase3At` 25% (user's ask 12/7, was 20%; `PoseidonStorm.cs`; notch, bar name, boss song 20% faster):
  a roar, a ring of bolts and whirlpools (`Storm`), green lightning flashing far off with thunder (`StormTick`), faster and closer
  (`SwimSpeed` 8, `KeepAway` 10, rests x0.55). New moves (picked first by `StormAttack`): Trident Lightning (`StormMark`: 4 + one a
  player circles of `LightningRadius` 2.6 m where they stand and will be, each struck `LightningWarn` 1.2 s later, `LightningGap`
  0.3 s apart, `LightningDamage` 32); Riptide (`Riptide`: a current across the arena for `RiptideTime` 6 s, `RiptideAccel` 18,
  streaks round the local player; he throws tridents while it runs); Maelstrom (one giant whirlpool `PoseidonVortex.Whirl` round
  him for `MaelstromTime` 7 s, pulls within `MaelstromRadius` 32 m, `MaelstromDps` 30 in the middle 5 m, two seahorses); Last
  Stand at `LastStandAt` 10% (user's ask 12/8; 6% before, 5% first; he rises and charges `LastStandCharge` 9 s in a green crystal on the trident, part `CrystalIndex` 7
  with `LastStandShare` 2.5% of his health; his body takes x0.25 meanwhile; broken: `Stunned` `LastStandStun` 4 s, x1.5 damage;
  not: `LastStandDamage` 75 to everyone within 80 m; again after `LastStandAgain` 25 s). Online: `StormWrite`/`StormRead` (bolt
  spots, riptide, crystal health), `StormModeChange` shows the maelstrom, crystal, shatter or blast on joiners. Kraken's Call
  (user's pick 12/7, `PoseidonKraken.cs`, `PoseidonTentacle`): he drives the trident down, green cracks open in the Atlantis floor
  under the target and another player (alone: where they are heading); `Warn` 1.1 s later a tentacle bursts up. One that catches a
  player (`GrabRadius` 1.9 m) lifts and squeezes them (`SqueezeDamage` 10 every 0.5 s, `HoldMax` 6 s) and his tridents go at them
  (`HeldVictim`); mash jump `MashesNeeded` 8 or shoot its glowing green sucker (parts `TentacleIndex` 8 + slot, `TentacleShare`
  0.5% of his health) to break free. One that catches no one stays `Linger` 5 s and lashes within `Reach` 4.5 m (`SwipeDamage` 18).
  Joiners copy the tentacles from `KrakenWrite`/`KrakenRead`. Test `--poseidon` checks each move and the phase. In Atlantis (user's ask 12/7: nothing through the buildings) `OpenSpot` puts circles and
  tentacles only on walkable floor with nothing over it (`BoltSky` 14 m, `TentacleSky` 6.5 m) and no wall within `TentacleClear`
  1.1 m, moving them up to 3 / 4.5 m out from under cover or leaving them out (cover shelters you); bolts start under whatever is
  over them (`SkyOver`); the Last Stand rise stops 4 m under a roof. Test `--poseidonatlantis` (under a roof and in the open).
  Animation pass (user's ask 12/7, every move goes hard in all 3 phases): each phase 3 move has its own body and arm pose
  (`PoseidonMotion.cs`); `MoveFx` (end of `PoseidonStorm.cs`) adds sparks, sky strikes, spray, bubble columns and floor
  bolts to every move (summon, throw, slam, stab, appear grow from phase 2); `Eyes` lights his face from phase 2.
  Frames: `--poseidongallery --storm --shots <dir>` (needs a window).
  He holds the trident low on the shaft, just above the butt cap (`GripLow` 0.27 in `HoldTrident`, user's ask 12/7).
  Smooth pass (like the mermaids, on `SmoothKit`): `PoseidonLook.cs` builds him from a lofted torso, round-ended limbs,
  smooth balls and fans; a stern sea god's face (white eyes with glowing green irises and lids, brow ridge, nose, fin
  ears, knitting brows on pivots, moustache, a beard on a `Jaw` that drops when he roars), skinned hair and beard locks,
  a crown with rims, one skinned tail painted by `GodTail` (jewel scales, gold bands). The statue uses the same rig
  (`Rig.Pose` after posing). On the burst `TailPiece` gives each flung tail section its own mesh. `PoseidonMotion.cs`:
  springs for lean, twist, rise, bank, head look; dolphin kick; a coiled throw with an aiming fist and follow-through; a
  rearing, roaring summon; a coiled lunge for the stab; hair and beard flung out in a whirlpool spin; a capped flinch.
  Test: `--poseidongallery` (body, face, three-quarter, side; `--motion` adds throw, summon and swim frames; needs a window).
  `SmoothKit` lofts and skinned tubes wind clockwise from outside (Godot's front faces); before this fix they were
  inside out and the far wall showed through. The sea glows purple, blue and green (`water.gdshader` `alien_mix`, `veins`).
- The Mermaid Queen (wave 35 boss, user's pick; `WaveDirector.QueenWave`, `QueenHealth` 62000 (boss health pass, #64), `EnemyKind.Queen`, takes MC-51's
  place in the middle of Atlantis): `Creatures/MermaidQueen.cs` (brain, attacks, hits, burst), `MermaidQueenLook.cs` (the build on
  `SmoothKit` at `Scale` 1.35 m a model unit, near 10 m long), `MermaidQueenMotion.cs` (springs, a pose per attack),
  `MermaidQueenFx.cs` (`QueenPearl`, `QueenWave`, `SirenRing`, the gaze beam, `ScorchMark`), `MermaidQueenNet.cs`. Alien look:
  an iridescent pearl hide with glowing green veins (`QueenSkin`), a swept-back skull, four black almond eyes on green rims, a
  mouth of four petals over a glowing throat, a crown of violet crystal spires, tentacle hair with lit tips, a jellyfish ruff,
  a gold shell collar and bodice with a glowing pearl heart, a tail with a line of lights down each side (`QueenTail`), a
  sceptre with a pearl in a coral claw. Attacks (`Force`: song, pearls, riptide, guard, gaze, plus dash and ascend): Siren
  Song (players who can see her are drawn in and their view turned to her, `LocalCharmed` drives the HUD's pink edges; one that reaches her `Lap` is bitten; `ChokeShare` of her health shot into the throat, part 7, open
  only while she sings, or the heart, part 1, chokes it off and she takes `ChokeMultiplier`), Pearl Storm (pearls gather
  round the sceptre and are flung, home gently, burst; a shot bursts one harmlessly, `PearlBody`), Riptide (crescents of
  water roll out in a fan; jump them), Royal Guard (mermen through `WaveDirector.SpawnAt`, `Mermaid.Guard`, at most
  `MaxGuards`), Abyssal Gaze (eyes charge, a line marks the spot, then a beam drags after the player at `BeamTrack`, walls
  stop it). She dashes back to a player who runs. At half health she ascends (`Ascended`: crown grown, mouth split, faster,
  more pearls and crescents). Phase 3 (user's ask 12/8, `MermaidQueenEmpress.cs`): at `EmpressAt` (25%) the Coronation
  (curls in, crown bursts out, she is the `Empress`: faster, attacks 25% sooner, bag `EmpressAttacks`; boss bar "EMPRESS OF
  THE DEEP", `Phase` 3 for the boss song). Mirror Court: two copies of her (`MakeCourt` duplicates her body, poses copied each
  frame by `PoseMirrors`; no heart glow is the tell) circle the player with her and fling pearls; a shot copy (parts 20+)
  shatters and costs her nothing. Coral Cage (`CoralCage`): spires burst up round a player (none through a wall, roofs cap
  them, `Layers.Plant` solids), glow, then crush anyone left inside (`CageDamage`); shoot one (parts 30+) to break out.
  Eclipse Gaze: four beams in a cross sweep along the floor, faster and faster; jump them. Swan Song at `SwanSongAt` (10%, user's ask 12/8, was 6%):
  she rises and sings, pulls in hard and bites; `SwanChokeShare` shot into her throat breaks it and she is `Stunned`
  (`SwanStun`, takes `ChokeMultiplier`), else she shrieks. Animation pass: every move has its own lean, arms, tail, hair,
  mouth and eyes in `MermaidQueenMotion.cs`, and its effects in `MermaidQueenFlair.cs` (light drawn in, flashes, crown
  shards, dizzy sparks). Sounds `queen_*` (`make_sounds.py`). Dev menu: Enemies (spawn; her moves), World, Waves.
  Test: `--queen` (phase 3 too, and a cage under a roof; `--portrait` stops after the pictures; shots need a window); `--nettest` checks her pearls and riptide
  show on the joiner.
- The Lighthouse Hermit (wave 10 boss, user's pick; `WaveDirector.LighthouseWave`, `LighthouseHealth` 7000 (8000 until playtest 11/30, then 5000, then 6400; 7000 in the boss health pass, #64; the tower kept at 3600), `EnemyKind.Lighthouse`, takes
  MC-51's place on the shore's last wave; MC-51 keeps wave 5 at 3500 (playtest 11/30: 3000 would be +9%), set in `levels/*.json` too, which override the code):
  `Creatures/LighthouseHermit.cs` (brain, attacks, hits, burst), `LighthouseHermitLook.cs` (built in code: a red and purple crab at
  `CrabScale`, alien eyes on stalks, one huge warty claw, legs that step on their own,
  a soft pink belly tucked inside the foot of a banded brick lighthouse leant back a little (`TowerTilt`, `BellyRest`), barnacles, glowing cracks (`TowerShader`), lit windows, gallery, a glass
  lamp room with an alien eye for a lamp (`LampShader`, fog_disabled), a brass foghorn), `LighthouseHermitMotion.cs`,
  `LighthouseHermitFx.cs` (the sweeping lamp cone and spotlight, the Lantern Beam, the erupt cue; `FogBank`: pulls the level's
  depth fog in for a player inside it and puts it back; `LampTrail`), `LighthouseHermitNet.cs`. He scuttles sideways round the
  player. The lighthouse is his shell and the first half of the fight (playtest 11/30, `LighthouseHermitTower.cs`, like the Kraken's dome): its own health
  (`TowerShare` 56% of his, 3600, the boss bar's second line), shots on it knock off its brick panes (8 a section, `PaneMesh`, ragged seams; barnacles and
  windows ride their pane) nearest the hit, the crab takes `ShelteredScale` (0.3) of a hit meanwhile (not the bared belly), and at nothing it blows:
  the gallery and lamp room crash onto his back (`FallenTop`), his belly is a weak spot for good, and he buries shallower (`Bury`). Joiners follow
  the host's tower health (snapshot). Dev menu: Enemies, Lighthouse Hermit: break the tower.
  Attacks (`Force`: slam, burrow, horn, beam): Claw Slam (hurts in front, `ShockRing` sand rings to jump), Burrow Ambush
  (only the lamp room above the sand, a glowing ring, bursts up and throws the player), Foghorn Blast (shoot the horn, part 7,
  `HornShare`, and it jams: he takes `JamMultiplier`; else fog over the basin, he hunts closer and faster, `FogCrabs` hermit crabs
  join the wave), Lantern Beam (rears up baring his belly, part 1, a weak spot then; a beam that drags after the player, walls
  stop it, a trail that burns; `BellyShare` shot into the belly puts it out). Enraged at half health. Sounds `foghorn_*`,
  `hermit_*`, `lamp_focus`. Dev menu: Enemies (spawn; his moves), World, Waves. Test: `--lighthouse` (`--portrait` stops after
  the pictures); `--nettest` checks his slam and fog on the joiner.
- Davey ("Davey phone home", `Creatures/DaveyJones.cs`, `EnemyKind.Davey`): the wave 20 boss (`WaveDirector.DaveyWave`,
  takes MC61's place, the last wave on the wreck site; health `DaveyHealth` 15000), an alien ghost pirate built in code: smooth lofted alien head with black
  almond eyes and a shut mouth, a man's lofted torso, a full beard, a bicorne (`HatMesh`: teal, gold trim, skull and crossbones, red feather), belt and buckle, one skinned curling tail (`SmoothKit.SkinChain`), a cutlass and a hook, all in
  `GhostShader` (translucent, fresnel glow, `fade` for vanishing). Attacks: vanish (gone 2 to 4 s, back behind the
  player, a swipe), cannons (`DaveyCannon`: three rise round the player, fuses lit one after another with
  `cannon_fuse`, one `Cannonball` each, then fade), sink (the player is slammed in, sinks, 10 a second, mashes jump
  10 to 12 times; `DaveyJones.Sinking`, the HUD's MASH prompt). His health stops at half until he grabs the player and
  takes them to `Game/DaveyLocker.cs` (a plank room 150 m under the map with a locker marked "Davey's"); there spawning
  stops and other creatures are `Frozen`; 6 s after he dies there the player goes back up (`ScreenFade`). Sounds
  `cannon_fuse`, `cannon_fire`, `ghost_vanish`, `ghost_appear` (`make_sounds.py`). Dev menu: Enemies (spawn, attacks,
  to half), World (Davey wave). Test: `--davey` (shots need a window).
- Mermaids (`Code/Creatures/Mermaid.cs`, `EnemyKind.Mermaid`; their trill call is rarer, `Creature.CallSpacing` 4, and the shield's tink is throttled, playtest 12/2): Atlantis only (`WaveDirector.MermaidChance` of each wave
  there), about player height (`Mermaid.Scale` of Poseidon's units), Poseidon's tail (`Poseidon.BuildTail`) and drifting
  skin, a coral-grown scallop shell mask with glowing eyes and spiky teeth, fin hands. Women have red, blonde or black
  hair and shell tops; men gold helmets. Trident ones swim in and stab behind a honeycomb energy shield held in
  the left fist (part `Mermaid.ShieldIndex`; each hex cell stops shots until it shatters at `CellHealth`, then shots go
  through the hole, `ShotThrough`; head and tail stay open); about a third are archers that keep away and
  shoot `MermaidArrow`s. Slower, 30% more health than a Bloober. Dev menu: Enemies, Spawn an enemy, Mermaid. Test:
  `--mermaids` (shots need a window).
  Rebuilt (the mermaid pass) in `Creatures/MermaidLook.cs`: alien but lightly cartoony. A lofted torso, a tail that is one
  smooth skinned mesh on a `Skeleton3D` (a bone per tail joint, `PoseChains` copies the joints onto the bones each frame;
  `TailPieceFrom` gives the flung piece its own mesh on death) painted by the `TailScales` shader (rows of scales, hip
  colour to tip colour), a two-lobed fluke, hip and ridge fins, a fin frill at the waist; one smooth head with big
  glossy black almond eyes (glowing iris, glint), pointed ear fins, gill slits, a mouth that is a line until it attacks
  and then gapes on needle teeth (`maw`); women have long hair, a shell tiara and shell top, men a gold helmet with a fin
  crest, shoulder plates and belt. Skin is the `BodySkin` shader (one colour, paler front; the head and hands without).
  Smoothing pass: every round part is a smooth mesh (`Loft` through `Smooth`ed spline rings, 32-segment balls, `Tube`s
  with rounded ends); fins and shells are one curved `FanMesh` each (fins use the `FinShade` shader: rays, rim, and a
  ripple driven by `beat`); hair is seven skinned three-joint locks (`SkinChain`, posed by `PoseChains`); meshes are
  cached and shared. Motion is `Creatures/MermaidMotion.cs`: springs (`Spring`) for lean, shoulder twist, bank, head
  look and tail swing; a dolphin-kick tail wave with the body pitching against it; a coiled wind-up, a lunging stab with
  an overshoot, an archer turning side-on to draw and rocking back on release; a hit flinch; flowing hair; gills flare.
  Test: `--mermaidgallery` (the four kinds lined up, faces, side, each one close; `--motion` adds side-on frames of one
  swimming in; needs a window).
- MC-51 is MC61's name in the game (the class and files keep `MC61`). His spin attack launches 5 to 8 `HomingMissile`s
  (`Code/Creatures/HomingMissile.cs`: slim bendy one-eyed rockets, black face, silver, rust and black body, 30 health, slower since playtest (dive 6.6 m/s), climb 6.7 to 10.7 s (as high as before) then dive, 15 damage) instead
  of cards; `AlienBlast` is the green, purple and yellow explosion. Sea mines (`Code/Game/SeaMine.cs`, `SeaMine.Lay`; in the Abyss only in the maze's corridors, `CaveWallClear` off the walls and off
  `AbyssProps.Solids`, and never where a sphere overlaps rock, `InRock`, playtest 12/2; laid
  after each area is built): `PerArea` (16) at random spots over the whole area every run (kept off the middle,
  spawns, stations, the player and each other), on chains of random length (a `HighShare` high up, to 10 m), drifting;
  shots tink off, touching one costs 45. One that goes off or is torn away is replaced at a new random spot after
  `RespawnMin`/`Max` seconds, rising out of the sand (`QueueRespawn`; `RespawnScale` speeds it up for tests).
  Test: `--missiles` (shots need a window).
  MC-51's seahorse look: the body and tail wear `fx_mosaic.gdshader` (`FxMaterials.Mosaic`: teal, aqua and deep blue
  stained-glass cells in yellow leading; `MC61.Look` is `Surface.Mosaic`), the tail curls tighter and ends in a spiral
  (`BuildCurl`: one swept tube replacing the last segment, so no seam), navy spikes run up his back (`BackSpikes`, placed from the body mesh), the
  yellow leading is bump-shaded as a raised bead (`bead_height`), and the gloved hands are fins (`BuildFin`, flapped by `FlapFins`; the old hand rig code stands aside).
  No suit: the body and head are built in code side on like a seahorse (`SeahorseBody`, `SeahorseHead`: swept
  mosaic tubes and `Lump`s, a long snout, a coronet), the one eye smaller on the brow (`EyeScale`), the hat on the
  coronet, a rippling dorsal fin above the tail (`DorsalFin`), the pectoral fins tucked in at the neck (`FinAnchor`, `Tuck`). Test: `--mc51` (shots need a window).
  Smooth pass: denser lumps and sweeps, 16-sided spikes, the tail sections are code tubes with seahorse ridges
  (`TailTube`, round tops hide the joints; the old tail models are no longer loaded) into the curl, and the top hat is
  built in code (`TopHat`, fitted to the old hat model's bounds) with a gold band. Motion: springs lean him into his
  travel and bank him into turns, his body rocks in a slow S against his head, the fins flutter, the tail uncurls with
  speed and winds tighter to fire, the beam kicks him back as it fires, each missile snaps his snout up, a hit makes him
  flinch (at most once a second), and the hat rides on its own spring. `--mc51 --motion` adds frames of each move.
- Skill trees (user's design, replacing the pickup drops): `Player/Skills.cs` (`SkillId`, `SkillDef`, `Skills.All`, the
  per-player `PlayerSkills` node: ranks, `Tokens`, `Earned`). Each robot has three trees (primary, secondary, core), each
  three rows of two skills and a capstone; a skill takes 5 points (3 for the capstones, Biden Blast, Trident Swarm,
  Clusterfunk and Double Jump), and `Skills.UnlockPoints` (3) in a row open the next. Clearing a wave gives a token
  (`WaveDirector`, up to `Skills.MaxTokens` 50 a run); a new run clears them; no refunds (user's choice). Pausing opens
  the trees (`Game/SkillTreePage.cs`; click or A buys a point); the arrow on the right (or a bumper) goes to the menu
  page. Skills that were pickups (`SkillDef.Perk`) feed `PlayerPerks.Count`, so their code stays in PlayerPerks; the
  rest hook in where the weapon works (`Weapons/PlayerWeaponSkills.cs`, `Player/JetpackSkills.cs`, GoreVac, BubbleCannon,
  PlayerMelee, Health for Bubble Prison) with their numbers in `Weapons/SkillFx.cs` (also burn/bleed `Affliction`, the
  Full Choke slug, `ToxicTrail`, the Phase Shift `Decoy` (enemies go for `PlayerSurvivor.WorldPosition`; player-body
  checks use `RealPosition`), `SurgeWhirlpool`, and the `BlackHole`: the huge Gore Vac shot opens it, it drags enemies
  in (`Reach` 5.5 m +1.5 m a point; it hurts `DamageCut` 30% less, playtest 12/1) for `Life` s (bent light via a screen-texture lens, accretion disc, horizon rim, negative light), then bursts; the gore it swallows goes into the Gore Vac's tank, 2 a piece, `PlayerWeapon.HoleGunkPer`; recycled lumps stay at 0.1).
  Weak spots for Headhunter are `Creature.WeakSpot`. Icons: `python Tools/godot/make_skill_icons.py`. Dev menu: Player,
  Skill trees. Test: `--skills` (with `--shots` in a window: the tree page and the black hole).
  `--treeshots`: every robot's tree page (all 21 skills on screen, captions fit, the d-pad reaches every skill from
  Resume, every rank's text filled in); with `--shots` in a window, `tree_<id>.png` each. The pad's focus is a white
  ring round the badge. Skill text is short and punchy (user's ask 12/4): `SkillDef.What` is one line, `SkillDef.Num(n)`
  its numbers, shown now -> next; "[blast]" in a line becomes the button. The page calls capstones ULTIMATE and a shut row says
  "N MORE POINTS TO UNLOCK" (user's ask 12/4: no jargon). Kraken's Undertow drags at `KrakenFx.UndertowPull` (full at 5; it used to cap at 3).
- Balance pass 12/5 (user's ask, aiming at damage a second at one target, fire rates kept): Pinball flippers 54 a flip
  (180/s; replaced by the Pop Bumper, 60 a pop), launcher 33.3 (80/s), Kraken anchor 83 a swing (+8 again 12/5), swat 53 (80/s, raised again 12/5; the swat was replaced by the Grip the same day), Chef mallet 93.5 (110/s), fryer 8.5 a tick
  (85/s), Trident spear 94 (150/s), Hook harpoon 64 (160/s), Bubble Cannon 46.2 (120/s), Eel beam 10.5 a tick (105/s).
- Starter guns (user's asks): the rifle 30 a bullet (12/10; 33 on 12/9, 34 before, set in `PlayerWeapon.Rifle()`; the field default stays 34), the shotgun 19 a pellet (was 20, 12 pellets).
- Rocket-Bot (was Ram-Bot; id still `rambot`), the rocket jump robot (user's ask 12/4): rifle, shotgun and a Rocket Launcher in slot 3 (`Weapons/RocketBot.cs`).
  A slow rocket (30 m/s) bursts on what it meets for 130 to every enemy within 4.2 m (`RocketFx`); the blast throws the
  robot that fired it (13.5 m/s at its feet, fading to the edge, never hurting it): a rocket at your feet as you jump
  climbs about 9.5 m against a plain jump's 1.4. The rifle got a tracer, a brass casing and a varied pitch per shot
  (`Weapons/RifleFeel.cs`). Test: `--rocketbot`.
- Cut (user's ask 12/4): Coral-Bot and Goo-Bot, code, tests and skill icons deleted (8 robots now; a saved pick of
  either falls back to Rocket-Bot). Their 8 sounds are still in `assets/sounds` (removing recipes would shift the seeds
  of the ones after them).
- Hook-Bot (robot 4, three skill trees like the others; 250 health, `Paint`
  "Hook"; `Weapons/HookBot.cs`, numbers in `HookFx`): slot 1 is the 4 Barrel Harpoon and hook hand (user's design; the hook replaced a cutlass 12/11; four barrels since playtest 12/2, `HarpoonModel.Barrels`, `BarrelAt`; replaced
  the Grab Reel; `Weapons/HookHarpoon.cs`, `PlayerWeapon.HarpoonGun`): a sawn-off double barrel in the right hand
  (`HarpoonModel`, built in code on the Blaster's rig; the action behind the barrels is sized to the 2x2 block, user's ask 12/3: a brass breech face with four firing pins, four hammers (two on top, two on the sides), a longer hinge pin, the reel moved out, a wider fore-end), 4 in the barrels and 48 spare (+8 on 12/3, +4 on 12/4), 60 a harpoon (playtest 12/1), reload 1.536 s (user's asks); the loaded harpoons stand out of the mouths, bright with orange barbs (`HeadOut`), so a loaded barrel shows. Right click fires one harpoon on a
  line (`HarpoonLine`, one out at a time): a `Pullable` enemy it hits is reeled in (`GrabbedBody` on the line toward the
  chest at `ReelSpeed` 19.4 (playtest 12/1; enemies are caught by a fatter head, `CatchRadius` 0.35 m, so crabs low on the sand latch), slides over the sand, bowls other enemies over) and dropped dazed (`ReelStun`) at `ReelStop`; a
  heavy one, a puppet or the world it lodges in a moment, then it comes back; in a boss (`HookFx.IsBoss`) or any enemy too heavy to reel (not `Pullable`: the Charioteer, anglers, playtest 12/2) it pulls the robot to it (`Jetpack.HarpoonZip`, the grapple's zip at `BossPullSpeed`, 1.6x, free; to a boss `BossPullScale` 0.7, 30% slower, user's ask 12/3; test in `--hookbot`). A harpoon far from the gun (the robot spat out of the Leviathan, a teleporter) is home at once (it used to be stuck). Empty, it breaks open and reloads by itself
  (`HarpoonModel.PoseView`: tipped about the breech, the barrels hinge open at `Barrels`, spent shells kicked out, the
  hook lowered while it brings in, speared on its bend, as many shells as were spent, up to 4 in a 2x2 block (`BuildShells`), one shell thrown out per spent barrel (`EjectShells`, user's ask 12/3), snapped shut; sounds `break_open`, `shell_eject`,
  `shell_insert`, `break_close`). The left hand is a pirate's hook (user's ask 12/11; `Weapons/HookHand.cs`: leather cuff, brass bands and rivets, iron
  shank, a tapered 215 degree hook with a bright point; `HookWrist` shrinks the rig's hand_L; `HookHand.OnArm` wears it on lower_L in third person and on
  the picker). Left click swings it (`SwordArm` bends the arm to the view's "Sword Target" and lays the hook along the forearm it
  got, the keys' edge only turning the curl so it shows): one
  click is a slash, quick clicks slash and backhand, and holding left click runs slash, backhand, hook-and-yank over and over (playtest 11/30; `SwingPose` keys, `ComboWindow`; `PlayerMelee.StrikeWith`
  with its own fan, `hook_swish`, `hook_lunge`; 67 a slash, 122 the jab (+2, 12/3), reach +0.3 m, `SwordSpeed` 1.05). The third blow yanks (user's ask 12/11, `HookYank`):
  the first `Pullable` non-boss enemy it hit (`PlayerMelee.Struck`) is dragged to the chest at `YankSpeed` 24 down to `YankStop` 2 m (at most `YankTime` 0.7 s) and
  dropped dazed `YankStun` 1 s, `hook_yank`; `HookFx.Yanks`/`Yanked` count them. A click mid reload stops the reload if a harpoon is in. In third person
  the rig's left arm swings the same keys with the hook on its wrist, laid along the eye's aim (not the body's).
  Melee strikes in third person trace from the eye, not the camera (6.5 m behind: they fell short of the robot). Catch of the Day: Heavy Hands (harpoon and
  hook damage, `HeavyHandsPer` 8% a point: 8-40%), Long Line (range), Strong Arm (reel speed, `HookFx.StrongArm`: 15, 25, 35, 45, 55%, user's ask 12/3), Barbed Hooks (`Crusher`: a hooked enemy hurts on the line, and takes `HookFx.TenderPer` (5%) a point more hook damage on the line and `TenderTime` (4 s) after, `HookFx.Tender`, user's ask),
  Bowling, Quick Break (`DeepQuiver`: reload time), Whiplash (the capstone, issue #51, replaced Depth Charge; `Weapons/HarpoonWhip.cs`: with all four loaded, right click spends the load firing every harpoon; they seek up to four enemies in a `WhipCone` in front out to the harpoon's range (seen if the ray reaches near the part or the body's middle is clear: a leg on the sand traced into the ground; `HookFx.WhipSkipped` says why one was passed over), then each light one (`HookFx.WhipThrowable`: anglers, small and mid mobs, not bosses, Cave Wardens, the Charioteer, the turtle or garden eels, user's ask 12/3) swings out at another enemy within `WhipSwingReach` (4 m, +1 m 12/3; `WhipSwingOut` 2.5 m out when none is near) of it and swats it for `WhipSwatDamage` (30, user's ask; `BeginSwing`, `Swing`, `Swat`; the swing out takes `WhipSwingTime` 0.5 s (was 0.3, user's ask 12/3: slower, more real) and builds up, slow off the mark and gathering speed (pull 0.45 to 1.55, was a flat 1.6); a little out from the middle if none is near; `whip_swing`; the lines are 12 rope pieces, `LayRope`, that bow behind the way they drag the enemy and crack with a wave down the line, single and multi, user's ask 12/3; the whip sounds are louder and `harpoon_reel`/`trident_pierce` quieter on it, they drowned the whip out), then the lines crack like a bullwhip (`whip_crack`, user's ask: an adventure film whip: a rising whoosh, an N-wave snap, a slap echo) and whip them into each other (into a heavy one or a boss, which stays put) and they slam together in a gory blast, `Explode`: the blue shockwave, an `AlienBlast` fireball, each one's gibs and blood thrown out, splats, its own gory boom `whip_boom` (a smack, a bone crunch, a wet blast over a deep boom, gibs splattering, goo drips) (user's ask: graphic and explosive); `WhipDamage` within `WhipRadius`, then they ricochet back out at `WhipFling`; one alone is lifted and slammed into the floor; none, the four fan out and come back; the rest of the tree feeds it, user's ask: Strong Arm whips faster (`Quick`), Barbed Hooks tenderise every hooked one and bleed a heavy anchor too (`Barbs`), Bowling flings them `WhipBowlPer` 10% a point further; once bought the loaded heads in first and third person wear a pulsing explosive charge, `HarpoonModel.BuildCharge`: a red canister with glowing blue bands, a brass detonator cap, hot red barbs and fins, a glowing tip, and the flying heads get it too, `BuildHead(charged)`, user's ask). The
  Lantern Lure lobs a `LanternLure` that is the player's decoy while it glows (`PlayerSurvivor.Decoy` is a `DecoyBase`,
  shared with Phase Shift), zaps what is near (`ZapDamage` 20 within `ZapRadius` 1.6 m) and bursts (56; 2 loaded, 6 spare) (Abyssal Bloom: `AbyssJaw`); mouse 4 is the grapple zip
  (`RobotClass.Grapple`, `Player/JetpackMoves.cs`, the blink's surge along a cast line). Its guns are built in code on
  the Blaster's rig with `GunKit` (`HookModels`). Balance (user's ask: nothing one-shot all game): skill blows go to
  health through `SkillFx.HitPart`, and skill effects scale with half the damage upgrades (`PlayerWeapon.UpgradeScale`).
  Test: `--hookbot` (prints hits-to-kill for crabs by wave, checks the yank drags a 600 hp crab in from 3.8 m; shots need a window, with a third person portrait; windowed, the quick click and whip checks can fail on slow frames, headless they pass). Suit:
  `PlayerRig.BuoyTexture` (slanted orange and white life buoy bands with navy rope lines), lantern green eye glow
  (`CharacterSkins.GlowOf`).
- Pinball-Bot (the physics robot; three skill trees). Balls that bounce share `Weapons/BotBall.cs` (a sphere trace a
  step, bounces off the world, bumpers off enemies, rolls, `Strike` lands a hit like a shot). The guns that fire on
  their own terms (pinball, Eel, Chef) go through `PlayerWeapon.BotShot` (in `PinballBot.cs`), which stirs the sea like
  `PlayerWeapon.Shoot`.
  Pinball-Bot (175 health, user's ask, `Paint`
  "Pinball"; `PinballBot.cs`, `PinballFx`; the deep pass): hold to pull the launcher's plunger (33.3 a hit, 80 a second; 12/5, was 34) (the shot has the Gore Vac's aim
  assist: `GoreBall.NearestToLine` at launch, then `Pinball.Seek` homes gently until the first enemy hit, only when it would miss); a `Pinball` hitting
  an enemy is a pop bumper hit (`BotBall.BounceOffEnemy`): a `BumpPause` beat, a `BumperFlash`, the user's hit sounds
  (`pinball_hit_1..6`, cut from their recordings), a `PinballPopup` (x2, JACKPOT!), and a kick out at `BumperKick`+
  aimed most of the way (`ChainAim`) at the next enemy (`PinballFx.NextTarget`, `AimPoint`), flattened along the floor.
  The Pop Bumper replaced the Flipper Arms (12/5, user's design: a chain partner for the ball when no enemies or only a
  boss are left; `PopBumper.cs`, 60 a pop, carry 2 (`BumperMax`), the oldest goes when you throw a third). Click throws
  one; it lands with a pop (`LandPop`, light enemies launched as `HumanPinball`s, heavy ones shoved and stunned), lures
  light enemies in (`LureRange`), pops what touches it, and right click pops round every bumper (`ManualPopReach`).
  A ball hitting it is kicked (`Kick`) at the nearest enemy, else at your other bumper, so a lone boss or an empty
  field still rallies (`Pinball.Bumped`, `toBumper`; `BounceOffEnemy` heads to a bumper when no enemy is next). Each kick
  costs a hit (`BumperHits` 15), and it lasts `BumperLife` 30 s. Aim (issue #69, 12/6 playtest: kicks went into walls, balls
  missed bosses): `PinballFx.NextTarget` skips an enemy with a wall (Layers.World) in the line and tries the next (3
  tries, `LineBlocked`); a bumper kick takes the nearest seen enemy in any direction (`nearest`). Big enemies (`IsBig`,
  parts over `BigSpread` 2.5 m from their middle) are aimed at by `AimAt`: the nearest visible weak spot, else the
  nearest part, not the middle (open water on a Kraken). A lone boss with no bumper gets the ball back `BossReturns` 2
  times, `BossReturnOut` 0.3 s out (`BossReturned`). Parts per creature are cached once a frame (`PartsOf`). Skills (Bumper Crop): Hard Kick, Big Bumper, Bright
  Lights (lure), Steel Post (life, hits), Rally (faster each kick), Spare Bumper (+1 carried), ULTIMATE Bumper Lane (two
  bumpers zap what crosses between them). The launcher's old Bumper skill is now Kicker. Models: `PinballModels.Bumper`
  (in code, neon skirt, chrome post, star cap), `BumperGun` holds one, posed by `PoseBumper`. Launcher model:
  `Tools/blender/pinball_guns.py` (gun space, exported without the Y-up turn) to `pinball_launcher.glb`, posed by
  `PinballModels.PoseLauncher` (plunger, spring, ball count lights); the plunger at the back pulls on its
  own as the trigger is held (a hand pulling it was tried and dropped, user's choice). Mouse 4 is the roll
  (`JetpackToys.RollStep` through `PlayerController.MoveOverride`): third person while it lasts, a glass pinball shell,
  its own momentum (`JetpackToys.ShellRadius` 1.02 m so the tucked robot stays inside; steer, faster downhill, wall bounces, a hop on jump); held past a full plunger pull it launches on its own and stays a ball while mouse 4 is held (the timer waits, `RollHoldDrain` 8 power a second; issue #67), let go and the roll runs its time; enemies take `RollDamagePer` a m/s, light
  ones fly off as `HumanPinball`s, heavy ones bounce it off. Suit `PlayfieldTexture`. Balance as for Hook: skill
  effects scale with `UpgradeScale`; each test prints hits to kill a crab by wave.
  Sounds `boing`, `pinball_ding`. Test: `--pinballbot`.
  Lag with many balls out (Dec 2026, `--pinballperf`, a window; `--split` switches each look off in turn): a ball hit
  ran a full shot wound (dented mesh, flesh chunks, chips, a chunked stump on a cut), ~6 ms, dozens a second. Now only
  `BotBall.GorePerSecond` (8) ball hits a second (all balls together, `GoreBurst` 4 at once) leave one; the rest set
  `CreatureGore.Quiet` (no wound or chips, the plain stump). Balls share their meshes and paints; only 6 have a glow
  light (`LitMax`). `BumperFlash` rings share a paint a colour (faded by the instance's transparency), at most 16 alive
  and 4 with a light; at most 8 `PinballPopup`s alive. The roll's looks (user's ask: the robot sat oddly in the glass):
  `Jetpack.RollLooks` mock-ups, `--rolllooks --shots dir` (a window) saves each and `rolllooks_all.png`. The user's pick
  (`Spread`, the default): the glass ball with the robot strapped in an X like Axel, facing the way it rolls, arms out along
  the axle, turning with the shell (`PlayerRig` `spreadOffset`, `Jetpack.RollShellBasis`); straight limbs, so the robot is
  shrunk to `PlayerRig.SpreadScale` (0.68) while it rolls; `--rolllooks` checks no hand or foot pokes out.
  Roll combat (user's picks, Dec 2026): Bumper Shell (hits use the pinball's own hit sounds, light enemies kicked
  `ShellKick` harder, each bump sends the ball off at top speed or `ShellGain` faster), Tilt Slam (jump in the air: down
  at `SlamSpeed`, the landing hits within `SlamRadius` for `SlamDamage` x `UpgradeScale`, throws light ones as human
  pinballs, bounces back up), Plunger Launch (mouse 4 held pulls for `RollChargeTime`, the jet bar shows it; let go to
  launch at up to 1 + `LaunchBoost` x the start speed; `Jetpack.RollInput`). All in `--pinballbot`.
- Eel-Bot and Chef-Bot (robots 8 and 9, user's picks to replace Plunger-Bot; three trees each, numbers set between the
  strongest and weakest builds on paper; the old "plungerbot" id loads Eel-Bot). Eel-Bot (200 health, `Paint` "Eel": navy
  moray hide with yellow spots and electric streaks, `EelTexture`; `Weapons/EelBot.cs`, `EelFx`): the Arc Lance (hold left
  click: a beam, `EelBeam`, on the enemy under or just beside the crosshair, arcing on to `Chains` (2) more within
  `ChainReach`; 11 a tick, 10 ticks a second, chains at `ChainShare` 60%; a 60 tick battery) builds Charge on each
  (`EelCharge`: up to 100, held `ChargeHold` then drains, sparks); right click discharges every enemy you charged for
  charge x `DischargePer` (1.2). The Capacitor Mine (`CapacitorMine`, 2 carried) lands on the floor, zaps the 3 nearest each
  `PulseTime` for 18 and 15 charge, and blows on right click (or after `MineLife`) for 80 plus each enemy's charge. Mouse 4
  is Ride the Current (`Player/JetpackDash.cs`): a bolt along the aim (bent onto an enemy just beside it) through enemies,
  untouchable, 45 and 25 charge each. Capstones: Shock and Awe (a full enemy overloads), Thunderhead (bolts on a mine
  blast), Storm Trail (`HazardTrail`). Chef-Bot (225 health, `Paint` "Chef": chef's whites with red gingham,
  `GinghamTexture`; `Weapons/ChefBot.cs`, `ChefFx`): the Fish Fryer (hold: a 7.2 m, 12 degree cone of hot oil (12/4, was 7 m and 22), 7 a tick to
  every enemy in it; the cone is drawn, `ChefSpray`'s faint additive shimmer sized to the reach and angle) cooks them (`ChefCook`: Rare 30, Medium 65, Well Done 100, popups) and cooked enemies take +10/20/35%
  from the chef's own blows (`ChefCook.Scale`); the Meat Tenderiser (slot 2; `PlayerMelee.StrikeWith`, `MalletHit`): left
  click smashes (100, stuns), right click flips them up (45). The mallet is 6x longer (12/4: head 90 in out, `MalletHeadAt`,
  `ChefModels.MalletHead` with a spiked steel head; built on a "Mallet Axis" node whose handle, `MalletHandle` 1.05 in thick,
  runs up through the fist like a gun grip, `MalletGrip`, raked `MalletRake` 16; rest `MalletRest` 0.5 keeps the fist where
  guns are held, third person turns it down by `MalletTilt`), swung one-handed (`OneHandGrip` shrinks the left arm, and the right upper arm with the elbow kept in place so no shoulder shows after a smash, user's ask 12/11): `MalletAngle`
  (rest raised over the shoulder, wound back, slammed onto the crosshair, held, lifted) poses first person (`PoseMallet`
  turns the whole holder, arm and all) and third person (`PlayerRig` turns the gun about the chest). The hitbox follows
  the head: 3.2 m reach, 0.5 m radius, a 16 degree yaw fan and a pitch fan (`StrikeWith` pitchUp 36, pitchDown 10); one
  hit per mob per blow, the crosshair trace tried first (`FanYaw`, `FanPitch`) so it lands where aimed, not on a leg. `--chefbot` checks a crab 3 m out is hit. Ranks (12/4): Heavy Mallet +10% (to +50%), Quick Hands -5% (to -25%), Pancake +0.1 s, Wide Swing +4% reach (to +20%); Quick Cook +10% (to +50%). Mouse 4 is the Food Truck: a charge along the ground on a
  food truck (`ChefModels.Cart`; 12/12, user's ask: a real retro food truck, chef themed: a rounded two-tone step van, cherry red under a chrome belt line and cream above, round nose, chrome grille, round headlights, bumpers, whitewall wheels, an open cab with the robot driving, a kitchen box with a serving hatch, striped awning, counter and menu board, a chimney, a giant cheesesteak sign on the roof (`ChefModels.Cheesesteak`), a chef's toque over the cab and cheesesteak badges on the sides; first person hides the roof, sign, toque, awning and windscreen; third person pulls the camera back and up while driving, `PlayerRig.TruckPullBack`), 70 to each enemy it bowls aside. Driving (12/12, user's ask: one use, steerable, 2.8 s, first person behind a wheel): `TruckCost` 100 (a full bar; no recharge while `Trucking`, so one drive per bar), `TruckTime` 2.8 s, A/D steer at `TruckTurn` 100 deg/s and the view turns with it; `controller.Driving` puts the gun and melee away; first person shows a dash with two gauges, a steering column and a wheel (raised clear of the body, 12/12 clipping fix) that turns with the steering, with the robot's own painted hands at ten and two (`ChefModels.DriverHands`). `--chefbot` checks the robot is at the wheel, the drive ends and a second truck straight after is refused.
  Right click on the Fish Fryer (12/12, user's ask: a hot oil noob tube, `Weapons/ChefOilBomb.cs`): lobs a glass jar of boiling oil for 40 ammo
  (`OilBombCost`, 0.8 s cooldown, 22 m/s with a 3 m/s loft, gravity 9) that bursts on the first thing it meets: 110 (scaled by upgrades
  and Hot Oil, half at the 4 m edge, more on cooked enemies), +50 cook and a 15/s Burn for 4 s on everything splashed. Sounds
  `oil_tube`, `oil_burst`. Tested in `--chefbot` (ammo, both crabs hit and burning; shots `chef_oil_bomb`, `chef_truck_outside`). Capstones: Flambé (turning Well Done bursts into
  flame), Chef's Kiss (a Well Done kill by the local chef drops a `ChefMeal`, sent to every machine by `Net.SendMeal`;
  each robot eats its own by walking over it; `Creature.AnyKilled`), Grease Trail. Online: each machine runs its own
  charge and cook, damage goes through `SkillFx.HitPart` like the other robots. Guns built with `GunKit` (`EelModels`,
  `ChefModels`); icons `overload`, `thunderhead`, `stormtrail`, `flambe`, `chefskiss`, `greasetrail`
  (`make_skill_icons.py`). Sounds of their own (user's ask): `eel_*` and the chef's `fry_*`, `cook_ding` (throttled, pitch
  per stage; never under the fryer, 12/4: only the mallet's Tenderise rings it, `Heat( ding: false )`;
  `fry_sizzle`/`fry_start` remade as water thrown into hot oil, `spatter`; later 12/4 soft clipped (`dense`) and played at 0.6/0.7 so it carries over the music), `mallet_*`, `spatula_flip`, `flambe`, `meal_*`, `truck_*`, `grease_burn`; both tests check each one played and had a file. Tests:
  `--eelbot`, `--chefbot` (each prints its damage a second on paper); `--netrobots` runs the beam, ride, fryer and mallet
  from the joiner.
- Kraken-Bot (robot 10, issue #52; 225 health (12/11, was 250), `Paint` "Kraken": maroon hide with pale sucker rings, `SuckerTexture`,
  brass trim; picked with 0). Numbers in `KrakenFx` (`Weapons/KrakenFx.cs`), models `KrakenModels` (`KrakenTentacle`,
  `KrakenFlail`). Octopus Gun (slot 1, `Weapons/KrakenBot.cs`): left click Grip (12/5, user's ask; replaced the Swat): hold left
  click and the tentacle shoots out (`GripReachSpeed` 45 m/s) to one mob, auto aimed (`TryGrip`: the throwable mob
  nearest the crosshair in a 22 degree cone out to `GripRange` 12 m, in sight; Long Reach +1.5 m a rank), wraps it with
  the squeeze's coil (`KrakenSqueeze.Hold`, `Gripping`: no crush, no stretch) and holds it 1.3 m off the floor
  (`GripLift`), rising with the bar up to `GripRaise` 3.4 m more at red, counted from the height it was grabbed at (12/8, user's ask; `gripStartUp`, was a set 1.3 m) (user's ask; 2.4 before 12/6; the coil goes with it; kept 2 m under
  any roof); the bar falling brings it back down. While held a small bar (64x6, under the crosshair, `WeaponHud`) fills green, yellow, red over
  `GripCycle` 0.9 s, then bounces back down and up again (`GripPower`); letting go (or after `GripMaxHold` 5 s) slams it
  down onto the floor (`Slam`, `KrakenFlight.Launch` down; a slam that would kill, damage x1.5 over its health, lands the
  blow on the floor instead, `KrakenFlight.Smash`, so it is smashed down and bursts there, user's ask; counted in
  `SmashKills`, `LastSmashHeight`, tested in `--krakenbot`) for 30 at green to 130 at red (`GripMin`/`GripMax`, Heavy
  Arm +9% a rank; "SLAM!" past `GripRed` 0.85). A tap grabs and slams at once, low. Each grab spends a round from the
  same 3/36 as the stakes (user's ask 12/5: shared ammo; 1.8 s reload when the drum is empty). Mobs on the Whiplash's list (`KrakenFx.Launchable` =
  `HookFx.WhipThrowable`, whatever their health, user's ask; dazed with `KrakenFx.Daze`, since `Creature.Stun` skips
  mobs over 1000 health) fly (`KrakenFlight`, host side, brain off via `Grabbed`),
  bowl over what they hit and land dazed; Bowling Alley makes a slammed mob skid farther (`SlamSkid` +15% a rank) and
  bowl harder. Online the grip runs on every machine (the weapon code), the puppet is only drawn wrapped. Right click: Eruption, a stake
  (3 a drum, 1.8 s reload) lobbed onto the floor, a 0.4 s fuse, then tentacles launch mobs in 3 m (`KrakenEruption`).
  Squeezin' (Brawler capstone, replaced Kraken's Wrath; nothing is squeezed before it; row 3 is Heavy Stakes, +8%
  eruption damage a rank; Heavy Arm +9% a rank, Aftershock 20/30/40/50/60%, user's ask 12/3). 12/4 (user's ask): no
  more holding right click (right click always fires a stake on the press); with Squeezin' the eruption's tentacles
  wrap every mob in the circle the Whiplash can throw instead of launching it (`KrakenEruption.Strike` ->
  `KrakenSqueeze.Grab`), hold it still (pinned where it was grabbed, `pin`, and dazed) and crush it 15 to 45 a second (12/5, was 10 to 40)
  (ramping over the hold) for `SqueezeHold` 1.5 s (+0.5 s a rank; 12/4, was 3 s), then the arm lets go and erupts
  straight up like an eruption tentacle, throwing what lives up and a little out (`Erupt`, `Erupting`, `SqueezeOut`);
  an aftershock leaves wrapped mobs wrapped; a crush kill pops (`Pop`, 40 splash in 3 m). The squeeze stretches the
  mob's meshes each frame; a part the mob turns itself is taken back without the stretch (`Reposed`; 12/4, it used to
  build up frame on frame and a pop threw gore 50 times the size), and a dying mob is unsqueezed before its gore.
  The wrap (`KrakenSqueeze.Measure`/`Coil`): one eruption-style tentacle (`KrakenTentacle`, now with any number of
  pieces) rises out of the sand on the circle's side and coils round the middle of the body turn against turn (the
  coils overlap, no gaps), suckers against the body. Each mob is measured from its mesh bounds in its own frame: a
  long, low body (shark, fish, ray, crab) is wrapped round its length, over the back and under the belly; a tall one
  round the waist. The band is 40% of the body, so the head and tail stay out; those swell up like balloons (half
  again at full pressure, wobbling) and are pushed out of the ends, the middle is pinched thin (`Deform`, after the
  mob poses, since a mob's rig copies only its rotation). 12/11 (user's ask): the Anchor Flail and its whole tree moved to Captain-Bot (below; the text here still describes it), and Kraken-Bot's slot 2 is the Siphon Gun. Anchor Flail (slot 2, `Weapons/KrakenAnchor.cs`; the anchor has small rust spots, `KrakenModels.Rust`, user's ask 12/10):
  left click a slow swing (90, 12/10; 87 12/8; 83 12/5; 100 degrees, `SwingCooldown` 1.44 s with wind up 0.288 and strike 0.211, 4% faster 12/10 (1.5 s, user's ask 12/4); the robot moves at `SwingMoveScale` 0.85 through the wind up, strike and follow, eased, `AnchorSwingSlow`, user's ask 12/6: more open) with the anchor drawn in the world
  where the sweep is; right click Cast Anchor (12 m out at 30 m/s, 50 out and 30 back, Undertow drags what it hit back
  in); once Sunken Ship is learned right click is only that (12/4; a click while it cools down clanks) (capstone: arcs
  onto the aimed spot, 150+ in 4 m, 15 s). Anchor ranks (12/4): Iron Weight +11% damage (12/8, was +10%), Tetanus Bleed (renamed from Barnacle Crust 12/10, id still `BarnacleCrust`) bleeds `BarnaclePer` 7 a second a rank (6 before 12/10) for `BarnacleTime` 3 s +0.5 s a rank (12/8, `BarnacleTimeAt`), Broadside +4 degrees and +2%
  knockback (12/4, was +10 and +5%), Quick Haul -5% swing and cast time (5 ranks each: 50%, 20 degrees and 10%, 25%). Long Chain casts +1 m a rank (+5 m, 12/4, was +10). A fish swarm can't be squeezed
  (12/4, `KrakenSqueeze.Grab`) but an eruption still throws it. Mouse 4 Tentacle Vault (`Player/JetpackKraken.cs`, 35 power,
  forward 11 and up 8.5 m/s); Double Jump vaults again in the air, Crash Landing slams on landing; Call of the Deep (Abyss
  capstone) comes with the vault (`KrakenCall`, 25 s). The 7 clash rules from the issue:
  tap/hold split; an eruption breaks a squeeze and throws harder, nothing airborne is squeezed or gripped; one boss stagger cooldown shared by every move
  (`KrakenFx.Stagger`, 6 s); stacked bonuses capped at 2.5x (`Bonus`); pops splash only. Hit stop
  (`Jetpack.HitStop`, offline only). Third person: `KrakenModels.Pose` on the gun in hand and `KrakenTwist` on the spine.
  Sounds `kraken_*`, `anchor_*`. Tests: `--krakenbot` (grip, bar bounce, slam damage, tap, shared ammo, no Warden); `--netrobots` grips, erupts and swings from the joiner.
  Notes batch (#54): the gun model has no moving tentacles; the whipping tentacle idles out of the muzzle between swats
  (`IdleArm`, first and third person). It no longer shakes as the robot walks (12/4): `KrakenTentacle` and `KrakenFlail`
  are placed every frame, so physics interpolation is off on them (they inherited it from the robot), and the first
  person gun (`ViewModel`, `ProcessPriority` -1) sways before the guns read its muzzle. A pop knocks the rest out of the
  middle (`PopKnock`). A swing bats a throwable mob `SwingKnock` 4.5 out and `SwingKnockUp` 2.5 up (12/6: was 7 and 3.5;
  user's ask, mobs get back to attacking sooner). Every `KrakenFlight` sweeps the mob's body as a ball (`Body`, from its parts)
  against the world and the rocks and plants (rocks are on the plant layer: batted mobs went into walls), and a landing
  inside a rock is lifted out over it (`Sculpt.OutOfRock`, `Unrocked`); tested in `--krakenbot`. The anchor swing hits where the anchor is (`AnchorSweep`: a diamond round the head plus the whole chain from
  the hand, `SwingChainRadius` 0.9 m, head 1.05 by 1.15 m, both reaching `SwingBelow` 1.8 m down and `SwingHeadTall` 1.2 m up,
  12/4: it was hard to land in first person, then grown again to match the swing; `SwingBoxBase` 1.15 at the start, +3% a rank by Long Chain to 1.3 at 5 (12/4, `LongChainSwingPer`); it keeps hitting
  through the follow-through, `SwingFollow`, as the chain is drawn in), not in front of the robot. The Octopus Gun's mouth
  (`KrakenModels.GunMuzzle`) is the kraken cannon's bore (16.9, 0, 2.4) so the tentacle grows out of the gun; the loaded stake model is
  hidden (its glowing tip showed as a blue line between the gun and the arm, 12/4). Call of the Deep rises with a Tentacle Vault, follows it and crashes down where the robot lands
  (`KrakenCall.Summon( follow )`, `Track`, `Land`). A "purple oval" chasing a player is Poseidon's whirlpool
  (`PoseidonVortex`), not a Kraken move.
- Siphon Gun (Kraken-Bot slot 2, 12/11, `Weapons/KrakenSiphon.cs`, numbers `SiphonFx`, model `SiphonModels`): left click fires
  sucker darts (8 each, 4 a drum, 3/s, 1.6 s reload); a dart that hits sticks a `Sucker` (up to 3 of yours a mob) that drains
  8/s for 8 s (big enough to see, 12/12 user's ask: a 0.14 m pale cup with a rim and a fat stalk that pops in and squeezes
  each drain tick; the gun has a row of suction cups down its side), half of it healing you, at most `HealCap` 20/s from all suckers (so crowds can't make it unkillable). Suckers are
  top level and follow their part (`Anchor`, `Follow`): when the part is shot off they move to the nearest part left, or drop.
  Right click Rip: every sucker comes out for 35 each and pulls the mob toward you. Leech tree: Deep Suckers, Big Drum,
  Bloodthirst, Barbed Suckers, Spreading Suckers (a dying mob's sucker jumps on), Yank, Feeding Frenzy (rip 6+ at once: full
  heal, 35 s cooldown less 5 a rank). Core: Bottom Feeder (replaced Anchored) sticks a sucker on every enemy near a vault
  landing. Heals only on the owner's machine; drains are hits, so online they go through `NetCreatures.Intercept`.
  Tests: `--krakenbot` siphon section, `--netrobots` "siphon" step.
- Robot looks, the Customize panel (user's asks 12/11: cosmetics to swap to, the base robots stay as they were; then a
  panel in the picker's bottom right with hat, costume and antenna; hats don't mix across robots; no boots, every robot
  keeps its own feet; `Player/RobotLooks.cs`): a `Look` is three slots picked on their own: Hat (its own hat or None),
  Costume (its own outfit or None) and Antenna (Top, the model's own; One side, the left ear; Both sides; None). Top pokes
  through hats, so a hat moves it to both ears and Top is skipped while a hat is on (`Fix`, `Step`). Default: nothing worn,
  Top (Captain-Bot: Both sides, and only the Antenna row, its cap and uniform are its base). Rocket, Hook and Trident keep
  their new paints whatever is worn (user's ask: base colours match the hats). `ClassPicker`'s Customize panel: a row per
  slot with < and > (`CycleSlot`); up and down pick a row (off the end, none), left and right then change it, otherwise they
  turn the table; the tank re-dresses (`PickerTank.Dress( Look )`, also on `RobotLooks.Changed`). Saved per robot
  (`GameSettings.RobotLooks`, "rambot=112;..." for hat, costume, antenna; old "Aviator" style saves read as all on). The rig
  reads `controller.Look` (`ApplySkin`: `SetHat( robot, hat, costume )`, meshes swap between the untrimmed and
  `RobotAntenna.Trimmed` copies only between Top and the rest, `Ears( ..., antenna )` builds 0, 1 or 2). Online the robot
  is sent tagged with its look ("rambot/112": Hello, Joined, RobotPicked; `RobotClass.Find` drops the tag) and a change
  alone goes by `Net.LookPicked`. Tests: `--hats` (default wears nothing; each antenna option has its ear count; hat alone,
  costume alone, both; shots `classic_`, `onear_`, `hat_`, `outfit_<id>_front/back`), `--pickershots` (hat and costume on
  through the panel, `picker_<id>_costume`), `--netrobots`.
- Robot hats (user's ask 12/11, `Player/RobotHats.cs`): each robot's Hat slot (RobotLooks), keyed by
  robot id (`PlayerRig.SetHat`, from `ApplySkin`; `PlayerRig.DressHat` on the picker tanks too), so online every machine
  draws the same ones. Rocket-Bot a leather aviator cap with fleece rim, ear flaps outside the ear pods, goggles and a red
  rocket fin; Vac-Bot a lime trucker cap worn backwards (bill and white badge behind; it faced front for a while, user went back); Trident-Bot a bronze Greek helmet with a red
  half-disc crest and cheek guards; Hook-Bot a pirate tricorn with gold trim and an orange feather; Eel-Bot a deep navy
  hard hat (its hide's colour) with an electric stripe and a glowing bolt; Chef-Bot a toque; Pinball-Bot a propeller beanie
  (`HatSpinner`, faster as the robot moves); Kraken-Bot a little octopus, its skirt over the crown and six tentacles,
  four at the sides (user's ask: moving them all behind looked like they were gone) and two behind (four until 12/12, user's ask), off the visor and antennas; Captain-Bot's cap is its Hat slot and its uniform its Costume slot (12/12, user's ask; both on by default, `DressCaptain( on, hat, costume )`). On the head bone at (0.3, 0, 12.6) in.
  The head there is about 6 in round (7.7 at the ear pods lower down), its top 3.9 in higher: domes are open half spheres
  (`Dome`) from the rim up, about 7 in round; whole balls cut back into the head under the rim and showed it through (user's
  note). No two surfaces flush (the barrel lesson).
  Antennas (`Player/RobotAntenna.cs`, the Antenna slot): the model's antenna on top of the head poked through the hats, so `Trimmed` folds its
  vertices (the metal stalk, frame collar and glow ball in a small column over the head) down inside the head, rig and
  picker, and `Ears` builds one (left) or two out of the ear pods, angled up and back, in the paint's metal and glow,
  each on an `AntennaSpring` that lags the head and springs back.
  Outfits (`Player/RobotOutfits.cs`, user's ask: like Captain-Bot's; the Costume slot) with new base paints to match the hats: Rocket-Bot
  (Paint "Rocket", its first own paint, so the dev menu skins no longer show on it) a brown leather flight jacket: fleece
  collar, white scarf with tails streaming back, zip, red rocket patch, gold wings, belt, fleece cuffs. 12/12 (user's note: costumes sitting inside the body): a real mid brown leather `Shell` "Jacket" with a knitted waistband; the zip, patch and wings sit on its face (`Face`). Hook-Bot (Paint
  "Hook", was an orange buoy suit) a pirate: crimson coat, jabot, baldric, gold buttons, black belt, orange sash, big gold
  edged cuffs (its boot tops removed 12/11). 12/12 (user's ask: the coat never showed, the crimson was only the body paint): a real
  black frock coat, a `Shell` worn open over the crimson body (`Shell(..., open: 32)`, everything but the front 32 degrees either side),
  gold piping down the front edges, turned-back lapels, a stand collar and knee-length skirts in panels with a gold hem. Trident-Bot (Paint "Trident", was teal and yellow) a Greek hoplite: bronze cuirass with chest
  muscles, red frame, teal shoulders, a red cape of five folded panels round the backpack, a skirt of 16 leather strips
  (pteruges), leather bracers (greaves removed 12/11). 12/12 (user's note: the armor sat mostly inside the body): the cuirass is a bronze `Shell` "Cuirass" all round the torso, rimmed at neck and waist, chest and stomach muscles on its face; a brighter, less metallic bronze (full metal read black in the dark water). The other five (12/11, user's ask): Vac-Bot a red flannel work vest
  (plaid bands, denim placket, snaps, chest pockets, work belt with a tape measure), Eel-Bot an orange hi-vis vest (silver
  bands and straps, badge, tool belt with pouches, hammer and screwdriver), Chef-Bot a white apron (bib, neck strap, waist
  ties knotted behind, spoon in the pocket, skirt panels, red hem) and red neckerchief, Pinball-Bot red suspenders crossing
  behind with gold clips, a pink bow tie and token buttons, Kraken-Bot a yellow rain slicker (high collar, storm flap with
  toggles, patch pockets, a 12 panel skirt, wide cuffs). Vests are `Shell`s (12/11, user's ask: the cone vests clipped, the flannel most): a lofted mesh that follows the
  measured torso (`Torso`: its reach every 15 degrees round, an inch a row, from the model's spine and pelvis vertices, backpack left out; an ellipse let the
  chest's square corners and knobs poke through, user's ask) `ShellGrow` 0.45 in out, two sided; bands,
  straps and pockets sit on it through `Reach`, `Round`, `Face(z, off, y)`, `Side`, `Band`, `Strap`, `OnFace`. `PlayerRig.TestHideGun` hides the gun for the outfit shots. Measured body: chest front 6.8 in ahead of the spine bone, waist 5.2 round,
  hips 8, backpack out to 10 behind, shins about 4.8, forearms 3. Test: `--hats` (each robot wears exactly its hat, both ear
  antennas, the three outfits; `--shots` takes head close-ups and outfit front and back shots; `--front` for straight on).
- Captain-Bot (robot 11, id `captainbot`, 12/11, user's ask: split from Kraken-Bot; 225 health, `Paint` "Captain": navy
  with gold pinstripes, `PinstripeTexture`; uniform in `Player/PlayerRigCaptain.cs`: peaked cap (sits down over the crown,
  2.6 in lower and 8% smaller after the first look), epaulettes, shirt and tie, gold buttons, aiguillette, cuffs; the picker
  dance is a hornpipe). Numbers in `CaptainFx` (`Weapons/CaptainBot.cs`). Chain Shot Cannon (slot 1): two spinning iron balls
  on a chain (`ChainShot`, 64 a ball (+24, user's ask 12/12), 4 a load, 1.25/s, 2 s reload) home on the enemy nearest the crosshair; after the first
  hit the chain swings the second ball into the nearest other enemy in `TetherReach` (or round the same one again for half).
  Chain Shot tree: Heavy Shot, Powder Monkey, Long Tether, Hog-Tied (holds the pair it joins), Powder Keg (each ball explodes),
  Skip Shot (skips on to more, 70% a skip), Cannonade (every few shots a fan of three). Anchor Flail (slot 2) and the whole
  Anchor tree came from Kraken-Bot (ids unchanged). Drop Anchor on mouse 4 (`Player/JetpackCaptain.cs`, 30 power): a hop,
  then a plunge at 28 m/s; the landing hits 70 in 3.2 m, throws or staggers. Admiralty tree: Deep Draft, Brass Buttons
  (health), Man Overboard (higher throw and daze), Quick Moor, Anchored (moved from Kraken), Ship's Bell (rung at the hop,
  drags enemies to the landing spot), Fire at Will (chain shots at the nearest enemies on landing, `FreeChainShot`).
  Online: every machine runs the cannon and the drop; hits go through `NetCreatures.Intercept`. Tests: `--captainbot`,
  `--netrobots` steps "chainshot", "anchor", "dropanchor" (the joiner is Captain-Bot there).
- Third person poses for the mouse 4 moves (`Player/PlayerRigMoves.cs`, hooked into `PlayerRig.PlaceFrame` and `Pose`):
  the grapple reaches along the line, the Eel-Bot's ride flies superman, the roll tucks into a ball that rolls along the ground. The Pinball-Bot's third person guns
  flip and squash like the ones in view (`PinballParts`). Test: `--moveposes` (shots need a window; it slows time).
- The main menu (issue 49, `Game/MainMenu.cs`): opens once a launch on the dock (`DockHouse.MenuView`): Single player (the robots),
  Multiplayer (name, host, join, then the robots), Settings (the pause menu's page), Quit. `ClassPicker.IsOpen` covers it too, so
  everything that waits for the picker waits for it. The picker's Back and the pause menu's Main menu return to it. Test: `--mainmenu`.
  12/11 (user's ask): the dock's stars and planet show behind the title: `NightSky.Frame` points the planet up and right of the view while it is open, `Frame( null )` puts it back.
  The look (user's ask 12/3, the game to be called NO DUMPING; lore: aliens dumped radioactive garbage in our water, the robots clean
  it up): a close-up NO DUMPING sign (`Game/NoDumpingSign.cs`, built in code: glowing cream enamel, red border and header, "violators
  will be liquidated", rusty bolts, alien goo dripping over the top, a pier post) held left of the camera with a slow sway, the view
  turned `ViewTurn` so the dock sits on the right. The menu is painted on its face: `MainMenu.OnSign` scales and turns a `FaceSize` box
  over the face's corners each frame; buttons are dark stencil text with a red painted bar on focus, the typing boxes pale panels.
  Version (user's ask: build numbers that count up by themselves): `Core/GameVersion.cs`, "ALPHA v0.1.N" painted small along the
  sign's bottom, where N is the commit count, stamped from git on every build (`StampBuild` in RiskOfCopyright.csproj writes
  `BuildStamp.g.cs`; CI checks out the full history). CI and `release.sh` push to itch under the same number (Major.Minor read
  from GameVersion.cs, so a milestone is one edit). Logged at start as `[version]`. Online, the joiner's `Hello` carries it; a
  different build is turned away with both numbers on the menu (`Net.Refused`). Test the mismatch with `-- --asversion 0.0.1`.
- Online co-op (`Code/Net`, up to 4, ENet on UDP `Net.DefaultPort` 24565): host or join on the main menu's Multiplayer page, or
  `-- --host` / `-- --join <address>`. `Net` lives at /root/Clock/Net and carries every message with the sender's peer id.
  Each machine runs its own robot; others are `PlayerFactory.CreateRemote` copies (`PlayerController.IsRemote`, `PeerId`,
  `Robot`, `SeenFromOutside`) moved by their owner's state (`NetPlayer`, 30 a second) and driven by their owner's button
  presses through `controller.In` (`PlayerInput`: `LocalInput` or `RemoteInput`). Player and weapon code must read
  `controller.In`, never Godot's Input, and gate on this machine's menus only for the local robot (`PlayerWeapon.LocalBlocked`).
  The host runs every creature; joiners get numbered puppets (`NetCreatures`, `Creature.Puppet`: brain off, placed from
  snapshots, `PuppetMoved` for leg animation). Every creature's `ReceiveShot` starts with `NetCreatures.Intercept` and
  creature `Health.OnDamage` goes through `InterceptHealth`: the host sends each hit and joiners replay it (so limbs and
  deaths match); a joiner's own shots never hurt a puppet. Enemy hits on another player's robot go to its owner
  (`NetHits`); shoves and grabs (Scripted) the host's creatures put on it are sent on (`NetPlayer.HostSide`, own moves
  inside `Sfx.Remote` scopes don't count). Remote robots' "own" sounds play at the robot (`Sfx.Remote`). Waves, game
  over, restarts, teleporters and areas follow the host (`NetWorld`, `WaveDirector.ApplyNet`); wave bonuses, tokens and
  respawns for a remote robot are sent to its owner. Bubbles on puppets come from the host (`Net.Bubble`). Online the
  menus don't pause the game. A joiner's own hits on puppets are sent to the host as requests (`ShotRequest`,
  `HealthRequest`), so they land where the shooter saw them; the host's copies of remote robots never deal damage themselves.
  Black holes open where their owner's shot burst (`Net.BlackHoleAt`). Davey's locker takes everyone (`Net.LockerGo`).
  The co-op HUD is `Net/TeamHud.cs`: names and health over teammates, `Pings` (middle mouse, pad left stick click),
  the Tab (pad View) scoreboard, `Spectate` (dead online: watch a teammate, click to switch). Names come from the
  main menu's Name box (`GameSettings.PlayerName`). Emotes (`Player/PlayerRigEmotes.cs`, `EmoteWheel`; T or hold the pad's
  D-pad down): the Griddy, Wave hi, Wanker, High five, Fist bump (1 to 5; pad D-pad left, up, right, X, Y), rig poses in
  the move-pose style with a camera in front; moving or firing ends one; online the others see it (`Net.EmoteNow`).
  Test: `--emotes` (shots need a window).
  Proximity voice (friendslop, issues #78 and #101; `Net/VoiceChat.cs`, made by `WaveDirector._Ready`): Godot only, no
  packages (`audio/driver/enable_input` in project.godot). The mic (`AudioStreamMicrophone` on a muted `VoiceMic` bus with
  an `AudioEffectCapture`) is box-filtered to `Rate` 12 kHz mono, 8-bit mu-law, sent in 40 ms packets (`Net.SendVoice`,
  unreliable, channel 5; about 12 KB/s while talking). Each teammate's voice plays from their robot's head (an
  `AudioStreamPlayer3D` named Voice with an `AudioStreamGenerator`, `Hear` 30 m, full volume to `FullUntil` 4 m) through
  the `Voice` bus: high-pass 300 Hz, low-pass 3400 Hz and a little clip, a helmet radio (underwater the Master muffle
  adds to it). Pause menu: Voice chat Off / Push to talk (B, the default) / Open mic (noise gate `Gate`, held
  `GateHold` 0.4 s), Voice volume (`GameSettings.VoiceMode`, `VoiceVolume`). HUD: <)) TALKING while you send, <)) before
  a talking teammate's name (`TeamHud`). `--revive`: the joiner talks a test tone (`TestTalk`), the host hears it from
  the joiner's robot.
  Duo emotes (friendslop, user's ask 12/11, issue #100; `Player/DuoEmotes.cs`): High five (hand up high, bouncing) and
  Fist bump (fist out) are held for `OfferTime` 6 s. A teammate in `Reach` 2.4 m meets it with use (HUD: E TO HIGH FIVE
  NAME) or by picking the same one (if both hold one out, the lower peer id goes): both step in to `Gap` 1.05 m, face
  each other and play `HighFiveHit` (swung to the middle, the hands meet) or `FistBumpHit` (the knock, then the fingers
  blow up), `MeetTime` 0.22 s in: `high_five` (a slap) or `fist_bump` (a knock and a pshh), gold sparks, HIGH FIVE! or
  BOOM!. Nobody comes: LEFT HANGING and a sad low beep. The one who meets it sends `Net.SendDuo`; each owner moves and
  turns its own robot. `--revive` checks a met high five (facing, the hit pose, `duo_high_five` shot) and a fist bump
  left hanging on both machines.
  Run awards (friendslop, issue #100; `Game/RunAwards.cs`): online, the game over screen lists up to 6 awards under the
  detail line (`GameHud`): TOP GUN (kills), AMBULANCE (teammates carried to the rebuild station, `LastCarried`),
  CHIEF TROLL (teammate pranks, `TeamPlay.Send`, and throws), PROFESSIONAL NAPPER (downs), CHATTY GHOST (drone beeps),
  BEST BUDS (high fives and fist bumps), LEFT HANGING. Each machine counts its own robot (`RunAwards.Mine`, reset in
  `WaveDirector._Ready`) and sends it at the game over (`Net.SendRunStats`); ties go to the lower peer id. `--revive`
  checks both runs arrive and the awards name the carrying, the high five and the downs (`run_awards` shot).
  Enemy attacks online: a creature's `NetWrite`/`NetRead` add its attack state (move, timer, aim, a shot counter) to each
  snapshot so a joiner's puppet draws it; puppet projectiles (mermaid arrows, Squilien ink, Kraken ink, Poseidon's
  tridents, Davey's cannons) are harmless copies (damage 0). Done for the angler, MC-51, crab, spider, Bloober, Rocky
  Shark, Squilien, mermaid, and the bosses (`KrakenNet.cs`, `PoseidonNet.cs`, `DaveyNet.cs`). `--nettest` checks the
  hook, beam, slam, trident and cannons show on the joiner.
  The host lays the sea mines and sends the list each second (`SeaMine.NetList`, `ApplyList`; each machine sets off and is
  hurt by its own robot's, then tells the host); glow bulb bursts are sent by a fixed key (`AlienFloaters.BurstNet`); both
  sway by the host's clock (`Net.SharedNow`). Never use `HashCode` for anything shared (seeded per process). Effects the
  host runs for another player's robot on its enemies (the reel, human pinballs) count inside `NetCreatures.OwnerRuns`.
  Pickups are rolled on each machine, so only the local robot takes them; another robot's copy never uses stations or
  switches weapons on this machine's keys. A host creature that holds a robot (Scripted) and lets it go far away (the
  Leviathan's spit) moves the owner there (`NetPlayer.Held`), and the let-go carries the speed it was let go at (the spit's fling; an
  impulse sent apart was dropped while the joiner was still held); the host doesn't snap a held or just-released robot to
  its owner's packets. Bulb mimics are picked by key, so the layout matches. Bite venom, radiation and curses (`PlayerAfflictions.Cursed`) the host gives
  another robot go to its owner (`Net.SendAffliction`; curses are kinds 10 and up). Prompts, rumble and 2D sounds for a held or hit robot are only
  for its owner (`CameraJuice.Shake` rumbles only the local robot). `--nettest` also checks the Leviathan's swallow
  and spit and the venom.
  Peer ids in snapshots go through `NetCreatures.WritePeer`/`ReadPeer` (two 16 bit halves: a float rounds ids past 2^24,
  so Davey's sunk joiner never saw its prompt). A creature that leaves the tree dead sends `Net.SendCreatureDied` (bosses
  free themselves on death, so no snapshot carried it); hits for a copy built that frame wait for its Setup
  (`NetCreatures.Later`). Davey's locker return is the host's call alone.
  Downed and rebuilt (user's ask; `Player/PlayerDowned.cs`): online, a robot whose health runs out while a teammate is
  still up goes down instead (`Health.OnDamage` asks `PlayerSurvivor.TryGoDown`): on its back (`PlayerRigMoves` downBlend,
  one arm up), crawling at `PlayerController.CrawlSpeed` with the view near the sand, no gun, melee or emotes; `IsAlive` is
  false (enemies leave it be, a game over comes when nobody is up) but `IsDead` is not (no ragdoll, no 20 s respawn). Hits
  don't land. No bleed-out: it waits until a teammate carries it to the rebuild station, a cleared wave gets it up at full
  health, or nobody is left up (`GiveUp`, it dies). Not offline, not while held (`Scripted`), not in Davey's locker. Each
  machine downs and raises its own robot (state flag 16; `Net.SendRevive` for the wave clear).
  Rebuild station (friendslop, user's ask 12/11, issue #98; `Player/RebuildStation.cs`, replaced hold-E revive): one per
  stage, made by `WaveDirector._Ready` (`Ensure`), online only (`TestShow` offline). `Place` (every 2 s) puts it in the
  first open spot (`SpaceFree`: no world or plant collider where the pad and posts go, so not on a shop machine) in rings
  around `WaveDirector.RespawnBase` (shore spawn, wreck, `Abyss.Arrival`, `Atlantis.Arrival`), `Offset` 4.5 m out, snapped
  with `Nav.Closest`; it moves with the team to the next area. A steel pad (`Radius` 1.9 m) with a gold rim and glowing
  ring, two posts, a crossbar with a REBUILD sign, two hanging welding arms, an 18 m cyan beam and a light. A downed robot
  on the pad that was carried, thrown or shoved in the last `HelpWindow` (4 s; crawling there alone doesn't count) is
  rebuilt in `RebuildTime` (1.2 s) and gets up with `RebuildShare` (50%); the downed robot's own machine decides. Every
  machine swings the arms and sparks while someone downed is on the pad, and plays `rebuild_ding` (ratchet clicks, a slide,
  a chime), REBUILT! and sparks when they get up. HUD (`HudOverlays`): DOWNED with BEING REBUILT and its bar, X IS CARRYING
  YOU TO THE REBUILD STATION, or WAIT FOR A TEAMMATE; `StationPin` shows REBUILD N m (an edge arrow off screen) while you
  are down, carrying, or a teammate is down; DOWNED: CARRY TO REBUILD! over teammates (`TeamHud`). Test: `--revive` (host
  and joiner; CI runs it): carry, throw, carry onto the station; the host carried there by the joiner; alone on the pad
  stays down; nobody up, both die (with `--shots` on the host, `carry_*` and `rebuild_working`/`rebuild_done`).
  Ghost drone (friendslop, user's ask 12/11, issue #99; `Player/GhostDrone.cs`): `LaunchDelay` (0.8 s) after going down
  the view pops out of the body as a little drone (a pale see-through ball, one glowing eye, a spinning rotor, an antenna,
  a wispy tail; your own is hidden, you look out of it through `PlayerController.DroneView`, and the body shows as seen
  from outside and stops crawling). Move keys fly it along the view, jump/duck up and down, `Speed` 6, on a `Leash` of
  25 m to the body (it follows a carried body), and it bumps off walls and floor (`Trace.Sphere`, `Size` 0.25). Left click
  pings from it (`Pings.Place`), right click beeps (`drone_beep_1..4`: soft chirps, hello, sad droop, over here, curious
  whistle; `BeepCooldown` 0.9 s, never the same twice running; the eye flashes gold and it wobbles). Back up (or dead) it
  pops back in. Its machine sends where it is (`Net.SendDrone`, unreliable, 12 a second) and its beeps (`SendDroneBeep`);
  other machines show it with the owner's name and hide it when it goes quiet 1.5 s or they're up. HUD: GHOST DRONE
  with the keys under DOWNED. `--revive` checks the joiner's drone flies off, the camera rides it, it beeps and goes back
  in, and that the host sees and hears it (`ghost_drone` shot with `--shots`).
  Floppy, carried and thrown (user's ask 12/11, issue #79; `Player/PlayerCarry.cs`): a downed robot goes floppy
  (`RobotRagdoll.Floppy`: bodies on the rig's own skeleton, so hat, costume and hook stay on; the pelvis on a critically
  damped spring, `AnchorStiffness` 16, to the robot's feet + `FloppyLift` 0.35 m; `PlayerRig` skips `Pose` and hides the
  world gun; dead, the death ragdoll takes over from that pose). A teammate presses use beside it (`PickUpRange` 2.4 m,
  `PickUpTarget`) to pick it up: it hangs at `HoldPoint` (`CarryAhead` 0.6 m ahead, `CarryDrop` 0.5 m below the
  eye), `PlayerController.HandsFull` puts guns and melee away. Left click throws it (`ThrowSpeed` 11
  along the aim, `ThrowUp` 5, plus the carrier's speed), use puts it down. Online the carrier's machine tells every machine
  (`Net.SendCarry`, `SendThrow`); the owner hangs its robot on the carrier or flies the throw (`CarryMove`, a
  `MoveOverride`), other machines hang their copy on the carrier (`NetPlayer.Follow`). HUD: E TO PICK UP, CARRYING
  with TAKE THEM TO THE REBUILD STATION / CLICK THROW / E PUT DOWN. `--revive` carries and throws it.
  Teammate horseplay (friendslop patch, user's ask 12/11, issue #97; `Player/TeamPlay.cs`): tools shove, yank, fling,
  squash and zap teammates, never hurting them. The tool owner's machine decides (`TeamPlay.Runs`: its own shot hit the
  teammate's copy) and `Send`s a `Kind` to every machine (`Net.SendTeam`, channel 3); `Do` plays the sound and look on
  that robot everywhere and only its own machine moves it (`PlayerSurvivor.Shoved`: up, it takes the velocity off the
  floor; downed, it tumbles like a carry throw). Copies of other robots' weapons are not trusted for this (a harpoon
  fired by a copy never hit). Hook: the harpoon traces `Layers.Player` and lodges in a teammate, `Yank` lobs them to 1.4 m
  in front of you; Whiplash puts a teammate in the cone on the last hook (`SeekMate`), `ThrowInto` lobs them onto the
  slam (or reels them in with no enemy hooked) and the slam pops them back out. Pinball: a bumper pops a teammate who
  touches it (`Bumper`, 8 m/s, 11 on a manual pop, `BumpRehit` 0.8 s). Kraken: eruptions and Call of the Deep launch
  teammates in the ring (`Burst`). Vac: the black hole (open on every machine) sucks this machine's own robot round and
  in to hover by the core and spits it out (`BlackHole.Suck`). Eel: the arc jumps from the last enemy to a teammate within
  `ChainReach` (`Zap`: buzz, sparks, `ZapStun` 0.5 s via `PlayerController.StunLeft`, at most every 2 s). Rocket: a burst
  throws teammates like the rocket jump (`Rocket`, plus 2 m/s up). Trident: a teammate just behind (up to `SurfBehind`
  3 m, `SurfSide` 1.6 m) a surging Trident-Bot rides along in its wake (`Surf`, worked out on the rider's machine from the
  copy's speed, over `SurfSpeed` 11 m/s). Chef: the mallet's smash squashes a teammate in the blow flat (`Mallet`,
  `PlayerRig.Pancake`: `Flatness` scales the rig wide and flat about its feet for `PancakeTime` 1 s then a wobbly spring
  back, seen on every machine; stunned 1 s; "PANCAKE!"). Captain: a teammate within `LoadReach` 2.2 m in front of the
  cannon is fired instead of the shot (`Fastball`, 22 m/s along the aim + 4 up; a copy firing skips the ball too,
  `Loaded`). Kraken (a troll, user's ask): a Siphon Gun dart that hits a teammate sticks a `TeamSucker` on them (a pale cup with a red hose back to the Kraken-Bot, seen on
  every machine, "SLURP!") that drains `SiphonDrain` 8 health a second for `SiphonTime` 4 s, never below `SiphonFloor` 20%
  (it can't down anyone), and their machine sends it back as Siphon Gun ammo (`Kind.Refuel`, a dart per `HealthPerDart`
  4). Sounds (cartoon, quiet): `team_yoink` slide whistle, `team_fling`, `team_boing`, `team_zap`, `team_squash`. With `--shots` the host takes `team_*` stills of the joiner.
  `--teamplay` (one machine, `TestSelf`: bumper, eruption, black hole, Eel arc on your own robot); `--netteamplay`
  (`--host` / `--join 127.0.0.1`): harpoon, Whiplash, rocket, surf, pancake, fastball, siphon, each checked on the teammate's
  machine (it moved, unhurt) and on the host's (it saw it move or go flat).
  Test: `--nettest` with one copy `--host` and one `--join 127.0.0.1 --class vacbot` (CI runs both). `--netrobots`
  (CI too; join `--class hookbot`): the joiner's harpoon reel, cutlass, lure, grapple, pinball, bumper, roll, arc beam, ride, fryer and mallet on the
  host's crabs (600 hp: 1000+ is too heavy to reel), the Warden hearing it, Davey's sink. `--netsoak` (bug hunting, not
  in CI): `--host --players 3` and two joiners, all with `--waves`, crude bots fight every boss (`--only <name>` for one);
  checks no puppet outlives its creature and every boss dies on the joiners.
- Fish swarms (`Creatures/FishSwarm.cs`, user's ask): a regular wave enemy (`EnemyKind.FishSwarm`, `WaveDirector.FishChance`
  of each wave from `FishFromWave` 2, at most `MaxFish` 3 alive, health `FishBaseHealth` + `FishHealthPerWave`); none are
  set about the map. One swarm is one creature (one health bar); its fish die as its health falls (`Thin`, the nearest
  to the blow first). A wave swarm (`SpawnHunter`, `Hunter`) comes from a spawn point already on the nearest player,
  circles the body at arm's length below the eyes and nips (`BiteDamage`, less as it thins), never gives up or comes
  back. (`Spawn` still makes the old idle kind that loops a home and respawns.) Joiners get puppets (`NetCreatures`
  "FishSwarm"). A dead fish is a ragdoll (`KillFish`: head, body and tail as gibs on cone-twist joints) and
  `TearChance` of them come apart, spurting. Looks (`Creatures/FishLooks.cs`, user's ask: less plain): each swarm has a colour (`FishLooks.Colours`: rust, yellow,
  green and more) and a `Theme` (most of its fish that kind, one MultiMesh per kind): plain (back to belly shading, bars on
  some colours), undead (rotted hide, a gash with bare ribs, a milky glowing eye, a brain bulging out of the skull that
  throbs and pops up, `BrainShader`; dead ones lose it as a `Fish Brain` gib) or alien (glowing spots, a lure, back spikes,
  extra glowing eyes, neon fins, green blood). The fish are drawn at `FishSwarm.Small` (0.53, 6% up, user's ask) of the decorative schools, with hit capsules a little bigger than them. A swarm is 40 to 60 fish in a tight shoal that circles the player as one knot (`Pack` spaces them so none overlap, with room for the wag and bob; the ring keeps the spacing by arc length); `RagdollShare` of the dead become ragdolls, the rest tear into gore scraps (`GibKit.Chips`). The brain is one lump (folds and the middle groove are drawn by `BrainShader`; `alive` 0 for the loose one). Joiners get the theme, the seed and the host's max health (`NetCreatures.Build`; `Spawn` alone gives Count x FishHealth, and the joiner's copy lost most of its fish on the first hit). Dev menu: Enemies, Spawn an enemy, Fish swarm. Test: `--fish` (with `--shots`, each kind close up).
- Robot oil and dismemberment (`Player/RobotOil.cs`, `RobotRagdoll.BreakApart`): hits spray black oil and sparks, hard
  hits splatter oil on the visor, a badly hurt robot leaks oil and sparks; on death the ragdoll loses 2 to 4 limbs (the
  head now and then) as robot pieces with chrome joints, oil gushing from both ends.
- Pickups: a dead creature drops one thing at most (`PerkPickup.MaybeDrop`: 30% ammo (a magazine a gun, never past
  `PlayerWeapon.MaxReserve`, the spare ammo it starts the run with plus `ExtraReserve` for any ammo upgrade; user's ask: it was twice the start), then the 0.5% pirate chest, 2500
  points; `PlayerPerks.Drops`). The other old pickups are skills now (above), at per-point numbers in `PlayerPerks`:
  rifle reload -10% and fire rate +8% a point, explosive round `ThrownClip` (heat seeking; blast `ClipRadius` 7.5 m, +1.5 m a point after the first), electric bullets
  `LightningArc` (25%, +5% a point), the shield through `Health.Absorb` (25, +10), movement +0.3 m/s and +10% stamina,
  Trident Pierce (+1 seek), Reach (+2 m), Swarm (at most 3: 1 point 30% of one small half-damage trident; 2 points 50%
  of one, 30% of two; 3 points 70%, 50%, 30%; `TridentBolt.Splinter`), Shield Bulwark (+5% blocked, 45% up to 70%),
  the Biden Blast on the `blast` action (one a wave per point, up to 3; `BlastBase` 200 plus 25% per damage upgrade on the best weapon, user's ask): G (RB on a pad, which fires it instead of the
  axe only while it is ready). `PlayerPerks.Give` still works (dev menu, tests). Icons: `python
  Tools/godot/make_pickup_icons.py`. Dev menu: Player, Pickups. Test: `--pickups`.
- Quality of life batch: `Creatures/Blinker.cs` blinks eyes on creatures with no lids of their own (Bloober, Rocky Shark,
  Kraken, Poseidon, mermaids, seahorses, missiles: it squashes each eye's meshes shut). The Junk Crab's eyes are on ant
  antennas (`BuildAntenna`, `WaveAntennas`: a waving shaft and a springy whip) with the Kraken's eye on the tip (teal bulb, glossy black almond slanted 38 degrees, glowing green rim).
  Atlantis overhangs are solid (roof slabs, porch roofs, shrine roofs, arch caps, the base rim, the market awnings), and
  it has small details on their own seed (`Atlantis.detail`, so the layout never shifts): doorsteps, scallops, planters,
  lanterns, shrine candles and braziers, starfish, clams and pebbles on the avenues, bubble vents in the canals
  (`AtlantisVents`). Test: `--crab` (shots need a window); `--atlantis` checks standing on an arch and a porch roof.
- The clutter pass (visual clarity): `AlienFloaters.cs` is glow bulbs, about 80 in drifting schools (teal, violet; 1 in
  40 gold), a hazard (the star ferns were removed, user's choice). A bulb a player comes within 3.5 m of swells and flashes for
  `PuffTime`, then bursts (20 to players within 3.2 m, once per school thanks to `BlastGrace`; 80 to enemies there); a
  shot bursts it at once (`GlowBulb`, an `IShootable` on the creature layer: 25 points, gold 150 and a pickup). They grow
  back after 45 s. None inside the wreck (too tight to step back).
  Scenery keeps off neon green (that is for enemies, weak points and pickups); `AlienReef.FadeNear` dithers plants away
  within 2 m of the camera. `SeaTerrain.Fit` grows kelp and coral in groves with open sand between and keeps the lanes
  from the spawn points clear. (A warm rim overlay on enemies was tried and removed: they keep their own look.) `Atmosphere.cs` (node "Backdrop"): light shafts
  (`fx_light_shaft.gdshader`) out past the basin and leviathan silhouettes (`fx_silhouette.gdshader`, no fog) circling
  high over the rim. Marine snow is round and fades near the camera. Mood goes far away or high up, never between the
  player and the enemies. Tests: `--bulbs`, `--clarity` (shots need a window: before and after views of each area).
- Wounds (`Gore/WoundCarve.cs`, made for the Deep Diver, any PartCreature can use it): real holes carved in the shader, no mesh
  edits. `WoundCarve.Variant(code)` turns any spatial shader into a wounded one (front faces inside a ragged sphere are discarded, back
  faces draw the cavity at the sphere's exit depth, blood runs down from each wound in model space); up to `Max` 12 wounds per mesh in
  uniform arrays. `Wounds.Allow` a material (ShaderMaterial or StandardMaterial3D), `Gather` the meshes, `Hit` finds the exact skin point
  (`TriangleMesh`), `Carve` adds or grows a wound; a wounded mesh gets its own material copy, uploads only when changed and ticks
  `wound_now` at 10 Hz. Blood and flesh carry emission so they stay red under the Flat stylize pass. Keep the variant shaders in static
  fields and rerun the warmup record (`--spawnlag --warmup --record` shoots the diver for them).
- Gibs (the chunking pass): `Gore/GibKit.cs` builds detailed pieces in code (curved shell shards with a pale underside,
  faceted rocks with fresh broken faces, flesh chunks with skin, fat and meat, smooth jelly lumps, torn ends with a skin
  rim, meat, bone and sinew) and throws them with a hull collider. `Gore/GibRecipes.cs` says what each creature is made
  of and its special pieces (crab claws, legs, gills; jelly tentacle tips and cores; shark crater stones, teeth, fins;
  MC-51 mosaic cells, spikes, fins; Kraken sucker strips and teeth; mermaid scales, fins, shell mask; seahorse rings;
  Poseidon's gold plates). A creature's `Gibs` recipe drives `GibKit.Chips` (shot), `GibKit.Burst` (death) and torn
  stumps (`CreatureGore.AddStump(..., recipe)`). `Gib.Stuff` makes stone, armour and glass sink, shell drift down, jelly
  and flesh float, with their own landing sounds. Each recipe builds a few template variants once (in a hidden node,
  warmed a frame at a time for the shark, MC-51 and Kraken) and copies them; random creature colours are snapped to a
  few shades so recipes are shared. Tests: `--gibs` (every mob kind and MC-51 blown apart, each checked for a gory burst, shots need a window), `--gibgallery`
  (each recipe's pieces up close, and the burst build time).
- UI themes (`Core/HudTheme.cs`, drawn by `Core/UiStyle.cs`): twelve HUD looks, picked in the dev menu (Look tab,
  "HUD theme") and saved in settings.cfg (`game/hud_theme`); `--hudtheme <name or letter>` forces one. Arcade Dive is
  the default (user's choice: chunky outlined Lilita numbers, suit frames, glossy pills). The others are the mockup
  letters A to K: Brass Diving Gear (porthole health), Robot Visor (small sizes and a minimal scanline on purpose,
  user requests), Bubble Pop, Ink Comic, Copyright Stickers (fine print jokes), Sonar (health in a sonar screen with
  real enemy blips), Fish Tank (sloshing tank), Deep Glow (tentacle lights), Dive Computer (LCD), Arcade Dive Juiced,
  Diving-Bell Robot (brass plus the visor). A theme is data: palette, number font, BigLook, FrameLook, BarLook,
  CrossLook, HealthLook, Scale, Tilt, visor Scan/Rim/Glitch. `UiStyle.Theme` setter fires `UiStyle.Changed`;
  GameHud, WeaponHud and HudOverlays rebuild their labels on it, PauseMenu restyles. Sizes in HUD code are Arcade
  Dive's, wrapped in `UiStyle.S()` so each theme scales them. `Game/VisorOverlay.cs` draws the scanline, rim and hit
  glitch only for themes that set them (`Glitch`, `Jitter` shift the HUD sideways on hits of 12+).
- Visor goo (user's ask 12/3: the flat tinted splat stickers looked childish): `Game/LensGoo.cs`, one full-screen shader
  under the HUD draws every `PlayerAfflictions.Splattered` drip (`MaxDrips` 2 at once, 30-75 px at 1080p, 12/3: more took up too much screen) as a wet see-through layer: a ragged splat
  with a thick heart and specks, two drips that run down the lens to a fat bead, the world bent and blurred through it
  (screen texture), tinted by thickness, a dark meniscus edge and a glossy highlight. It thins as it dries over
  `DripLife` (2.6 s) and lags behind turning and moving, then sticks. Test: `--autotest` (default) shots `screen_goo*`.
  The old Blender splat PNGs (`assets/textures/goo/goo_splat_*`) are no longer drawn. Ground and wall goo
  (`GoreSystem.GooSplat`) matches it (user's ask 12/3): `Gore/WetGooDecal.cs` makes 6 decal variants at load from the
  same height field (lobed splat, heart, specks, runs streaking outwards, see-through where thin, dark meniscus, normal
  map, glossy ORM); the Blender `goo_decal_*` renders are no longer used.
  Fonts in `assets/fonts` (SIL OFL, licences beside them): Lilita One (`UiStyle.Display`), Chakra Petch
  (`Label`/`LabelBold`/`Caption`; the project default via `gui/theme/custom_font`), Share Tech Mono (`Mono`);
  `UiStyle.Number` is the theme's number font. Use `UiStyle.Big`/`Tag`/`Text`/`Sub` for labels,
  `DrawBig`/`DrawTag`/`DrawPills`/`DrawFrame` in `_Draw`, `UiStyle.Frame` (plus `DrawFrameExtras` on the panel's
  Draw signal) for panels and `UiStyle.Menu` as a menu's theme; colours are `UiStyle.Teal`, `Gold`, `Ink` and
  friends (theme properties), not inline hex. Test: `--hudshots` (firing, a boss bar, the pause menu; needs a
  window); add `--allthemes` for one shot per theme, switched live.
- The deep sea angler (`Creatures/Angler.cs`, `EnemyKind.Angler`): from the Abyss on (user's ask; `WaveDirector.AnglerChance` of
  each wave in the Abyss and Atlantis, at most `MaxAnglers` (3) alive at once, base health 370, `Speed` 4.67 m/s: 8% faster twice, then 20% in playtest 12/2, +0.6 m/s 12/3, user's asks). Tall round body (a `SmoothKit` loft) in
  blue and green scales, about 30% yellow, with purple spots (its own `SkinShader`, after Poseidon's tail), a jutting underbite of huge needle
  teeth on a hinged `Jaw`, two black almond alien eyes on green rims like the other enemies' (the weak spots), and a whole lantern glowing
  green on a jointed stalk off its brow. Attacks: a lantern swing (wind-up, whip; `SwingRange`), a chomp (jaw wide,
  lunge, snap; `ChompRange`; the two take turns), and the hook (`HookThink`: the jaw gapes, a barbed bone claw on a line
  shoots up to `HookRange` 9.5 m, pierces the player, reels them in at `ReelSpeed` (4.13 m/s, 20%, 30%, then 40% up, user's asks) with `Scripted` set, then bites; shooting off
  `HookBreak` of its health snaps the line). Dev menu: Enemies, Spawn an enemy, Angler. Test: `--angler` (shots need a window). A torn fin is skipped in its swim pose once it is a gib (its freed gib threw every frame and froze the angler: the host's late-game stutter, 3,000 errors in one run); `--angler` frees one and checks it keeps posing.
  The angler pass: a deep sea hide (`SkinShader`, user's redesign: navy back to teal flanks and a pale belly, fine
  tone-on-tone scales, dark mottling, purple spots with glowing rims, yellow freckles, slowly pulsing green alien veins,
  photophores down each flank), lips, a red mouth, glowing teeth, warts, back spines, short glowing chin barbels, the
  eyes set close into the head. Gore (`AnglerGore.cs`): every hit that
  doesn't kill wounds and oozes (`Bleed`), the hide bloodies as it is hurt (the skin's `bruise`) and badly hurt it
  bleeds as it swims; parts have their own health (`EyeShare`, `LanternShare`, `JawShare`, `FinShare`): an eye bursts,
  the lantern is shot off its stalk (no more swings), the jaw is torn off (no bites or hooks), fins rip, and mouth hits
  knock teeth out (every third, plus `ToothChance`); on death it comes apart (`FallApart`: jaw, lantern, fins, eyes,
  tail and the oozing carcass as loose gibs, with a burst).
- The oil slick sting ray (`Creatures/Stingray.cs`, `StingrayLook.cs`, `StingrayGore.cs`, `StingrayOil.cs`, `EnemyKind.Stingray`,
  user's design, made oily in #64): waves 15 to 30 (`WaveDirector.StingrayFromWave`, `StingrayToWave`, user's asks: none after the
  Abyss; `StingrayChance` of each wave, at most `MaxStingrays` (4) alive, the angler's health). One flat disc mesh built in code;
  its top is oily black with a rainbow sheen and dim alien spots; a pale belly with glowing gill slits and a smiling mouth; the
  classic alien eyes; an oily whip tail ending in a flint lump with a green vein (`Flint` material). The wings move in the vertex
  shader (`DiscShader`). It glides low (`CruiseHeight`), comes round behind the player and, watched from afar (`Watched`), lies
  still in a slick of its own (`HideRadius`, `Hides`). Flint Flick (`FlickRange` 7, replaces the zap): it rears up scraping the
  flint (sparks, `flint_scrape`) for `FlickWindup`, then flicks a `FlintFireball` (`FlickDamage` 12, `FlickSpeed`, an arc; `Grow` 3x size, hit box `HitRadius` and ignite radius too, playtest #27, the King's as well); a direct
  hit burns (`PlayerAfflictions.Curse.Burn`); where it bursts, `FlintSparks` light any slick. Oil (`StingrayOil.cs`, `OilFrame`,
  every copy from the synced act and place): a thin trail gliding (`TrailSpacing`, `TrailRadius`, `TrailLife`), a puddle where a
  dive pulls out (`SplashRadius`, `Splashes`), fuel dripping. Dive (`DiveMin`..`DiveMax`): flaps up `DiveHeight`, aims, nose dives
  spinning, taking `DiveDamageScale` (half) damage, pulls out over the sand. The ground (user's ask): its height keeps clear of the
  highest ground under its nose, wing tips (and where each tip is heading, so turning onto a rock doesn't clip), tail and the spot
  ahead; never under `MinClear`; walls are felt with a sphere. Dev menu: Enemies, Spawn an enemy, Sting ray. Test: `--stingray`
  (flick hit and burn, trail, hide slick, slow, sparks light oil, dive splash, lowest clearance over the hills; shots need a window).
- Oil slicks (`Creatures/OilSlick.cs`, #64): `OilSlick.Spill(owner, at, radius, life, grow)` lays a glossy puddle (shared shader,
  `ShaderPrep.Shared`). Unlit, a player in it is slowed (`Curse.Oil`: `OilSpeed` 0.7 while in it plus `OilLinger` 0.45 s, no shake);
  lit (`Ignite`, `IgniteNear`, `IgniteRing`; fire runs to touching slicks after `SpreadDelay`) it burns `BurnTime` 5 s at `BurnDps`
  14 plus the burn affliction (once per 1.5 s), sound `oil_ignite`, then chars and fades. Hard caps (user's ask): `Max` 48 slicks
  (the oldest unlit one goes) and `MaxBurning` 16. Only the host hurts; dictionaries are keyed by instance id. `ClearFrom(owner)`
  on death. Test counters `Spilled`, `Lit`, `PeakCount`, `PeakBurning`, `BurnHits`, `Slows`.
- King R. Rockefeller IV (`Creatures/StingrayKing.cs`, `StingrayKingPhase.cs`, class still `KingRaymond : Stingray`,
  `EnemyKind.KingRaymond`, user's design, oil rework #64): the wave 15 boss (`WaveDirector.KingRaymondWave`, takes MC-51's place;
  health `KingRaymondHealth` 20000 (14000 before #64)), the oil ray at `KingSize` (3) with a gold crown that drips oil (part 7,
  comes off black, `Blacken`). Name "King R. Rockefeller IV", banner "oozes in", boss bar "KING R. ROCKEFELLER" + "IV" (+ "CRUDE
  AWAKENING" in phase 2, a mark at `Phase2At`). Phase 1: Flint Flick (`FlickRange` 15, `FlickDamage` 30, `FlickSize` 2.2), the nose
  dive (half damage, a shockwave and a ring of 7 slicks where it lands), the carpet bomb (marks follow then lock; oil drums
  (`RayBomb`) that tumble and spill on landing; `BombRows` 3), the oil seep ambush (`Burrow`, `Buried`, a seep slick grows over
  `EruptCue`, `Seeps`; he bursts up and launches the player; no stun), the shock rings (warning rings, then `RingCount` rings that
  stun and light any oil they cross, `IgniteRing`) and Spill and Spark (`SpillRun`: a fast run laying a line of slicks, then a
  flick lights it, `SparkRise`). Phase 2, Crude Awakening, at `Phase2At` (50%, `CheckBreak`, host): `Break` (he crashes, the crown
  cracks and takes `CrownBonus` x3 damage for `BreakTime`, his belly spills, then the crown comes off), a burning `OilFireRing`
  (user's ask: every player inside it. Lit centred on the king and every player, `FireStart` 26 or more, each player at least
  `FireMargin` 4 m in, no cap; a player who turns up outside without having been in (respawned, `Forget` from `Respawn`, or
  joined) widens it to take them in, `Widened`; creeps in `FireCreep` to `FireMin` 13; walk out and it burns), faster (`Speed` x1.2), Oil Rain
  (`RainRise`, `Rain`: `RainDrops` 10 `OilDrop`s), Call the Slicks (`Call`: oil rays from the fire's edge, at most `CallMax` 2),
  4 bomb rows (`Rows`) and rings in pairs (`PairGap`); burning eyes and a flame tail (`KingLookFrame`). Every copy draws cues,
  bombs, rings, fire and drops from the synced state (`KingWrite`/`PhaseWrite`); only the host hurts. Moves rest `BossPace`
  (`Rest()`). Dev menu: Enemies, Spawn an enemy, King R. Rockefeller IV; to phase 2 (`ForceBreak`). A new look: rerun
  `--spawnlag --warmup --record` in a window. Test: `--kingray` (every attack, phase 2, caps, cleanup; shots need a window;
  first a free run: left alone for up to 60 s he must get off the sand and carpet bomb on his own). Playtest #27 (wave 15:
  he stayed on the floor and never carpet bombed): the bomb needed open water straight over the player, so a player by the
  wreck or under its vines blocked it for good; now open water over a spot 4 m round them will do (`SkyNear`), it can start
  from 3 m (was 6: up close he only ever flicked; the climb backs off), and once it is twice `BombCooldown` overdue it
  comes before anything else, the flick too.
  In the ship (12/7, issue #77: wave 15 is in the dining saloon and he never carpet bombed, his checks wanted 11 m of open
  water): `BombRoom` lets him bomb under a ceiling from as high as it allows (`IndoorBombMin` 3.5 m over the player's floor),
  the marks land on the deck (`CueGround`), not the sand under the hull. Sting rays in the ship (`Stingray.inShip`) ray
  for the floor from their body's height, keep their ground within 1.2 x size of the floor under their middle (tables and
  chandeliers under a wing had ratcheted him up through the roof and out of the ship), stay under the ceiling, and take
  the heeled deck's plane as their worked out ground (`DeckAt`). `--kingray` stands the player in the saloon for "on his own".
- Six-pack eels (`Creatures/SixPack.cs`, issue #63, "No Dumping"; user's ask: the floating spotted eel, the Bloober, becomes
  six small ones in a six-pack ring): the wave's `EnemyKind.Bloober` spawner makes a `SixPack` (one wave enemy, Bloober
  health), which makes six `Bloober`s with `Small` (`MakeSmall`: 7 segments, head 5.5, bite 4) each with a sixth of the health,
  stuck through its loops (`Pack`, `Slot`, `Packed`; `Hold` places them, heads `HeadOut` ahead). The pack swims and lunges like a
  Bloober and bites `BiteDamage` 2 per eel still held. The pack is not a target (`IsEnemy` false: skills, bars and aim assist
  go to the eels); only bullets on its ring (part 0, a box) hurt it: `RingHealth` (`RingShare` 12%, at least `RingMin` 14),
  then `Snap`: `sixpack_snap`, the loops fly off (`RingBit`) and each eel is let go (`Bloober.Release`) to hunt on its own.
  The pack's health is its eels' total (`SyncHealth`, host); it dies with its last eel (one wave kill), and a kill on the pack
  itself takes its eels. Online: the host runs the pack and eels; a joiner's pack is a ring only (`withEels: false`), the eels
  are Bloober puppets (look flag `Small`), the ring's state is `NetWrite`. The dive's column of Bloobers is unchanged.
  Dev menu: Enemies, Spawn an enemy, Six-pack eels. Test: `--sixpack` (shots need a window).
  Eel count (user's ask): each pack rolls 3 to 6 eels (`RollEels`, `FewestEels`; tests pin it with `TestEels`) in random
  loops; the ring always has all six loops, the empty ones bare. Each eel has a sixth of the full pack's health and the
  pack's health is reset to their total; the surround spots are spread over the eels actually freed.
  Ammo (user's ask 12/10): one ammo box per pack at most, ring and eels together (`SixPack.AmmoDropped`, checked in
  `PerkPickup.MaybeDrop`); the other drops roll as before. `--sixpack` rolls a sure ammo drop on every eel and the ring.
  Surround (user's ask: surround the player quicker once broken apart): `Snap` gives each freed eel its own spot round
  the nearest player (`Release( push, angle )`, six spots evenly round from the pack's side, `SurroundRing` 3.2 m out); the
  burst off is short, then it races there (`SurroundSpot`: `SurroundBoost` 1.7x speed, 3x turn, little wiggle) for up to
  `SurroundTime` 3 s and only bites once there (counted in `Bloober.Surrounded`; the test wants half or more there in 3 s).
  Out of the floor (playtest: Kraken slams left eels in the sand, one under the map): a thrown-down swimmer comes to rest
  `LandLift` up (`Creature.LandLift`, Bloober `(MinAltitude*0.6 + HeadRadius)`, six-pack ring too), and every 8th frame
  (stunned too) a Bloober whose 10 m floor ray misses or starts inside is put back on top (`Creature.OutOfFloor`: the
  nearest floor above, 4 m then 40 m, unless a roof's underside is between, so a cave swimmer is never put on the roof;
  counted in `Creature.Unstuck`). The six-pack does the same in its `Move`. Tested in `--krakenbot`.
  Playtest #27: the pack and eels are `Size` 1.65 (1.2, then 25% more, then 10% more, user's asks) with `HealthScale` 3x health; the first hit on the pack or a
  wrapped eel does no damage and snaps the plastic (`Health.Absorb` -> `Shield` -> `FirstHit`, counted in `Shielded`), so the
  eels scatter; a kill blow (`KillHit`) still goes through. For `SnapGrace` 0.35 s after the snap (`Guarding`) the rest of
  that blow is soaked up too (user's ask: one anchor swing snapped it on the first eel, then killed all six); tested in
  `--sixpack` with one blow on all six at once. A Pinball-Bot ball hitting a wrapped pack bounces on to another
  mob in range, never that pack's own eels (`PinballFx.PackBounces`). They bite twice as often (user's ask): the pack's
  and each small eel's `BiteCooldown` 0.8 s (was 1.6), `RetreatTime` 0.45 / 0.4 s after a lunge (was 0.8 / 0.75).
- Garden eels (`Creatures/GardenEel.cs`, `GardenEelLook.cs`, user's design after spotted garden eels): scenery, not the round
  (never in the wave's `alive` list, no pickups). `EelBed.Lay` (from `AreaTwo.Go`, `AbyssArea.Go` and `AtlantisArea.Go`, host and offline only)
  puts 4 to 6 beds of 2 to 4 eels packed 0.45 to 0.75 m apart on open sand (Atlantis: the dry canals); a bed grows a new eel
  in a dead one's hole after 45 to 75 s. Hidden in the sand (`IsEnemy` false: no bar, no aim assist) until a player comes within
  `WakeRange`; then it digs out (a hole appears), stands swaying with its head on them, and nips anyone within `Reach` (bed mates never go through each other: each pose is checked against the neighbours' `Spine` and bent round or leant less, `Crowded`)
  (`BiteDamage` 4; health `EelBed.HealthAt`: 45 on wave 11, +6 a wave, user's ask); a shot sends it ducking into its hole. The hole (`ShowHole`) is laid on the ground in the floor's own sand (`Stingray.Sand`, `SeaTerrain.ShadeAt`; Atlantis `CanalSand`) and fades out at its edge. One skinned spotted tube (`SpotShader`), its skin green, purple or orange (`Skins`, `Tint`, sent to joiners) on a chain built hanging
  down and turned upright; angry head (yellow eyes, slanted brows, a frown, an underbite of teeth on a jaw). Dev menu:
  Enemies, Garden eels. Test: `--eels` (shots need a window).
  Trash cans (issue #58, "No Dumping"; `Creatures/TrashCan.cs`): each eel lives in a half buried steel can over its hole
  (`TrashCan.For`, made by the eel itself so joiners get them too; grey, faded blue or rusty orange, leaning, goo on the rim,
  a sand mound round its foot from `ShowHole`'s `MoundRadius`; a `Layers.Plant` solid, so shots still reach the eel). The lid
  pops open (`can_clang`, silt puff) as the eel digs out and drops shut once it is hidden again; a killed eel's can waits for
  the bed's next eel (gone after `RegrowMax` + 20 s with none, or with its eel when the area is cleared). `--spawnlag --record`
  draws one open with its eel up for the warmup.
- The bag jelly (`Creatures/BagJelly.cs`, `BagJellyLook.cs`, `EnemyKind.BagJelly`, issue #62): a plastic bag drifting like
  a jellyfish (pulses every `PulseEvery` 1.15 s, `Speed` 3, was 1.5; within `DartRange` 3 m it darts at `DartScale` 2.2x;
  re-wraps after `WrapCooldown` 1.5 s; playtest #27: players got bagged once at most), the shore and the wreck only (`SeaTerrain.Area <= Wreck`), from
  `BagFromWave` 2, `BagChance` 0.07, `MaxBags` 1, health `BagBaseHealth` 40 + 6 a wave. It goes for the nearest player's head
  (`PlayerRig.HeadOf`: the head bone in third person, over the eye in first) and within `WrapRange` 0.8 wraps it (`Wrap`,
  host): the robot is held (`Scripted`, the host moves it; online `NetPlayer` sends the hold) and floats up as the bag fills
  (`FillTime` 0.7 s, was 1.4, `Inflate` 1.6, `RiseSpeed` 0.9 to `FloatHeight` 5 m, less under a roof), helpless. Pops: the wrapped
  robot's melee (`PlayerMelee.Swung`, `MeleePops`), any shot on the full bag (a teammate's rescue, `ShotPops`; players'
  weapons never hurt players), or the gas running out after `HoldMax` 20 s. A pop is its death (one wave kill), drops the
  robot, bursts into `BagScrap`s. Drifting, shots just damage it. Down or dead, it lets go (`WrapCooldown` 3 s). Screen:
  `BagCrinkle` (`Game/BagCrinkle.cs`, in `PlayerFactory`): only a light crinkled-plastic edge, the middle clear; HUD cue
  "POP THE BAG!  MELEE" (`HudOverlays.BagPromptShown`). Looks: milky see-through bag (`Plastic`, `BagMesh`: a
  crumpled egg cinched onto the gum ring, open underneath, no skirt; user's ask), Squilien alien eyes stuck on
  the crinkled plastic (`BagAt`, nothing inside; user's ask), a ring of `Teeth` 14 round the opening, the two handles and two torn strips hanging as swaying
  tentacles. Online: `NetWrite` act, time, wrapped peer (`WritePeer`), rise; `WrapsLocal` by peer id. Sounds `bag_wrap`,
  `bag_pop`. Dev menu "Bag jelly (plastic bag)"; model viewer "bagjelly" (move: wrap). Test `--bagjelly` (CI). New looks:
  rerun `--spawnlag --warmup --record` in a window.
- The puffer bomber (`Creatures/PufferBomber.cs`, `PufferLook.cs`, `EnemyKind.Puffer`, user's pick): a wave enemy from
  `WaveDirector.PufferFromWave` (3), `PufferChance` of each wave, at most `MaxPuffers` (4), weak on purpose (60 + 8 a wave), 8% faster (user's ask). A
  spotted pufferfish with the classic alien eyes; within `ArmRange` it lights its fuse (`FuseTime` 1.6 s: swells to `Swell`,
  spines stand up, its skin goes hot red flashing on each `puffer_tick`, a red ring on the sand at `WarnRadius` = `SpineRange`)
  and creeps on, then bursts (`Burst`, also however it dies): a blast and a ring of `PufferSpine`s that hurt players and other
  enemies (`PlayerPerks.HurtCreatures`, `PlayerPerks.Hurt`), so shooting it early by other enemies turns it on them. Hit spheres
  sit on `body` (scaled evenly; the wobble is on `look`, Jolt refuses uneven scale). Test: `--puffer` (shots need a window).
- The hermit crab squatter (`Creatures/HermitCrab.cs`, `HermitShells.cs`, `EnemyKind.HermitCrab`, user's pick): `HermitShare`
  of the crabs from `HermitFromWave` (2), a `JunkCrab` (its `BuildArmour`, `Exposed`, `PanicUntil` hooks) living in one of eight
  shells built in code (`ShellKind`: toilet, diving helmet, garbage can, recycling bin, tea cup, disco ball (`HermitDisco.cs`: spins at `DiscoSpin`, glints twinkle, sparkle particles, coloured spots sweep the sand; off when the shell falls apart),
  milk carton, a classic spiral whelk (`Spiral`, in place of the croissant, user's choice; turned by `SB.Rotate` so its mouth faces down onto the crab's back); the toilet, can, bin, empty cup
  and opened carton are worn upside down over the crab (`SB.UpsideDown`), rims kept above the legs so nothing clips, and
  each crab's shell leans back and to a side a little), drawn `ShellScale` (1.8) up, each cut into thick tiles with jagged edges (`SB.Patch`) plus lids and handles,
  one template per kind. Shots on the shell (part 1) pass `ShellPass` through and knock off the pieces nearest the hit as its
  health falls (`Crumble`); a shot over a hole goes through to the crab; at none the rest falls apart (`ShellFallsApart`) and the
  naked crab (pink tail, soft) panics, then comes back `NakedSpeed` faster. Pieces are gibs of their stuff (porcelain sinks, the
  carton floats). Online: `Shell` is sent. Test: `--hermit` (shots need a window).
- The cleaner wrasse (`Creatures/CleanerWrasse.cs`, `CleanerLook.cs`, `CleanerWard.cs`, `EnemyKind.Cleaner`, user's design): a healer
  from `WaveDirector.CleanerFromWave` (6), `CleanerChance` of each wave, at most `MaxCleaners` (2), weak (50 + 6 a wave). A 1.05 m (`LookScale` 1.5, user's ask: easier to see and shoot)
  bluestreak-style fish (pale front, electric blue back, a black stripe widening to the tail with a glowing edge, small classic
  alien eyes). It picks a patient (big and hurt first, one wrasse each, `Treats`: no bosses, wrasses, missiles, fish swarms or
  scenery), hides behind it from the nearest player and links with a green beam (bubbles along it): the patient heals
  `HealShare` (7%, user's pick) of its full health a second and wears a `CleanerWard`, a see-through teal bubble with faint
  hexagons fitted round its meshes, that fills to `ShieldMax` (`WaveDirector.CleanerShield`: 100 on wave 6, +15 a wave) in
  `FillTime` (2 s, user's pick), ripples when hit, shatters at nothing, regrows `RecoverTime` after breaking and stays `Linger`
  after the link drops. Every shot and health hit on a creature goes through it first (`NetCreatures.Intercept` and
  `InterceptHealth` take the damage by ref and call `Shielded`, on the host or offline; snapshots carry each creature's shield
  for joiners, `CleanerWard.FromHost`). The enemy bars show it as a teal bar. Aimed at for `AimReact` (0.5 s) or shot, it darts
  aside within `LinkRange` (8 m), drops the link, then comes back; at most once every `DartEvery`. Dev menu: Enemies, Spawn an
  enemy, Cleaner wrasse. Test: `--cleaner` (shots need a window).
- Playtest 11/12 (issue #44, test `--playtest44`): dying plays `death_womp` (a sad trombone, `make_sounds.py`) and cuts the
  music (`Radio.WatchDeath`); it comes back with the next run or a respawn. MC-51 has 20% more health each visit on top
  of the flat `BossHealthPerVisit` (`WaveDirector.BossHealthAt`, `BossHealthGrowth`). The ally spider only stabs an
  enemy whose lowest part is within `ReachHeight` over its feet and harpoons no higher than `HarpoonRise` (4 m, user's pick).
  Its harpoon is now a lure laser (12/3, user's ask: better animation, more impact; `Creatures/SpiderLaser.cs`):
  `SpiderLaser.Charge` 0.55 s (it stops, rears up on its hind legs trembling, the lure pulls straight at the target, an orb
  swells on the bulb, a ring spins in, motes stream in, a faint aim line), `Fire` 0.32 s (a thick beam with a white core and
  running energy, muzzle flash, light, recoil kick on body and lure, `ray_zap`/`eel_discharge`, a small shake near the hit),
  `Recover` 0.3 s; the ally lasers 2/5 as often as an enemy spider would (12/4, user's ask: `AllyLaserCooldown`
  6.5 s between shots, `LaserCooldown`); `SpiderLaserImpact` is the flash, shockwave ring, sparks and bubbles. The host hits once at fire
  (`UpdateLaser`, traced: a wall stops the beam and the damage); `HarpoonCooldown` 2.2 s, `HarpoonDamage` 1.36 (same damage
  over time as the old strand). Joiners get `timeSinceLaser` and the aim in the snapshot and play the same effect. The
  glow shader is `SpiderLaser.GlowShader`; `--spawnlag --record` spawns one so it's in the warmup. Test `--spiderlaser`
  (slow motion shots with `--shots`, needs a window). You can no longer bounce off the ally by dropping onto it (user's
  ask; `Jetpack.UpdateDock` still docks and refills power).
  Ally brain deep pass (12/3, user's ask; `Creatures/SeaSpiderAlly.cs`, `ThinkAlly`, host only): follows a slot behind and to
  one side of its robot (`FollowDistance` 3.2 m, `FollowSlack` 1.4 m, led by the robot's speed, out of the line of fire),
  sprints to catch up (`CatchUpScale`, up to `SprintScale` 2.6x: it used to top out at 5 m/s, slower than a walk, and stood
  still until 9.6 m behind); in a corridor where that spot is through a wall it follows the robot's breadcrumb trail
  (`TrailBack`). When the robot stands still it pokes about near it, mostly on its own side, and looks where the robot looks.
  Targets are scored every 0.3 s (`PickTarget`: near the robot first, sticks with its pick, high ones cost more; follow
  leash `LeashRange` 16 m, `GuardRange` 7 m round a downed owner it now guards), it lasers anything out of reach past
  `LaserMin` 4.5 m, and steps round its enemy between jabs. Stuck (`WatchProgress`): replans, steps aside, then pops back
  beside the robot in bubbles (`PopTo`, also when over `TeleportRange` 30 m behind and out of sight). Test `--allyai`
  (follow walk/run, idle, a pack of crabs, a lone crab at 10 m; `--maze` adds a walk through the Abyss; `--shots` films).
  Before/after: 5.3 to 3.5 m behind at a walk, 2 s to 0 s standing still while left behind, 13 to 0 target flips, 123 to
  303 damage on the crab pack in 12 s; in the Abyss 5.8 m behind on average (16.7 m at worst round corners).
  The spider is earned (12/4, user's ask: find a hidden egg, watch it hatch; `Game/SpiderEgg.cs`, `Creatures/SeaSpiderHatch.cs`):
  a robot starts without one (`AllyCommander.Unlocked`; `StartWithAlly` keeps the old start under `--autotest` unless
  `--egg`; the dev menu's spawn unlocks it). `SpiderEgg.Tick` (host) hides an egg 4 s into each area while any robot has no
  spider: `FindSpot` tries 160 navmesh spots past `MinFromMiddle` 30 m, joined to the area's middle, off keys, chests and
  the teleporter, and keeps the most shut in (`Hidden`: 16 short rays out and one up hitting rock, plants or wreckage).
  `EggNest`: a pale speckled egg (glowing teal speckles) in a ring of pebbles held by silk; a heartbeat (`egg_heartbeat`,
  heard within `HeartbeatRange` 22 m) swells its glow, and a bubble rises now and then. A robot without a spider within
  `Reach` 1.7 m wakes it: it rocks harder and harder, cracks three times (`egg_crack`, glowing seams, chips), and at
  `BurstAt` 2.4 s the top bursts (`egg_hatch`, shards, flash, bubbles, sand); the bottom stays as a cup. The spider comes
  out at `HatchStartSize` 0.3, curled up, unfolds and stands, chirps (`spider_chirp`), shakes, and grows to full size over
  `HatchTime` 4.2 s (`SeaSpider.StartHatch`; `Size` drives the rig). From then on that robot keeps its spider. In co-op each
  robot finds its own egg (a new one is hidden after a hatch while anyone has none). Online: the host places and hatches;
  `SpiderEgg.Pack` rides the wave state from index 12, joiners build it and ask with `Net.RequestEgg`; the spider's
  snapshot carries its hatch age (puppets grow too) and its owner's peer id in two halves (it was one float). Test `--egg`
  (no spider at start, egg reachable and hidden, hatch, grows, follows, comes back, no second egg, new eggs in the
  wreck site and the Abyss; `--quick` stops after the shore, `--shots` pictures the hatch, needs a window).
- Leaking alien barrels (issue #59, the No Dumping theme #58): `Game/AlienBarrel.cs` (`AlienBarrel`, `AlienBarrelShell`,
  `GooPuddle`) and `Creatures/Mutation.cs`. From the wreck site on, `PerArea` (6) purple alien drums with a glowing band lie in
  puddles of swirling toxic goo (`GooPuddle.LeakRadius` 2.1 m, mesh laid over the sand), on open sand (`SeaTerrain.HeightAt`,
  level round the puddle, nothing over it), off spawn points and stations (12 m), the middle, the arrival (18 m), the
  Abyss's keys (8 m) and each other (16 m); in the Abyss in the maze corridors, in Atlantis in the dry canals. Fixed seed
  per area, so every machine lays the same; `AlienBarrel.Lay` runs before `SeaMine.Lay` and the mines (`KeepBarrel` 7 m)
  and eel beds keep off the puddles. A mob within a puddle (up to `GooPuddle.Reach` 3 m over it) mutates (`Mutation`, host
  and offline; joiners get the snapshot flag): a pulsing green rim over every mesh (its outside parts too, the Bloober's
  segments), a green light, `Grow` 1.3x, takes `Armour` 0.6 of shots (`NetCreatures.Intercept`) and blasts
  (`PlayerPerks.Hurt`), `SpeedUp` 1.3x (its own step each frame stretched). Bosses and the heavy elites never mutate
  (`Mutation.Can`, `HookFx.WhipThrowable`). Shots (a glow bulb's kind of target, `GlowBulb.ReceiveShot` is virtual) burst a
  barrel after `Toughness` 60: an alien blast, goo splash, `BurstDamage` 150 to enemies within `BurstRadius` 6 m, and a
  fresh puddle (`FreshRadius` 3.4 m, brighter) in place of the old (`Net.SendBarrel`, every machine bursts the same key).
  Sounds `barrel_burst`, `mutate`. Test: `--barrels` (with `--shots`: close up, a mutant beside a plain mob, the burst,
  the fresh goo, the Abyss).
- The mimic octopus (`Creatures/MimicOctopus.cs`, `MimicLook.cs`, user's pick): scenery like the garden eels (never in the
  round). Each sea mine (`SeaMine.PlaceRandom`, respawns too) and glow bulb (`AlienFloaters.AddBulb`) laid is a mimic
  `MimicOctopus.Chance` (0.2%) of the time, host and offline only, disguised with the mine's own ball and chain
  (`SeaMine.MakeBall`, `MakeChain`, `LayChain`) or a bulb. Within `RevealRange` (or shot) it gives itself away (colours run
  over it), drops to the sand, crawls after the nearest player and lashes an arm out (`Lash`) to grab them: held
  (`Scripted`), drawn in, squeezed and bitten; `HudOverlays.CutPromptShown` flags it (no words, user's ask 12/3). Any melee
  strike by the held player cuts the arm off (`PlayerMelee.Swung`, raised for the axe, the spear and anything striking through
  `PlayerMelee`), frees them and takes `CutShare` of its health; shooting the arm (part 2, `LashHealth`) does too. Health `MimicOctopus.HealthAt(wave)`: 360 + 25 a wave, 1.3x from the Abyss on (user's ask), set again when it gives itself away (most wait in disguise for waves). Eight arms
  (skinned chains with suckers). Dev menu: Enemies, Mimic octopus. Test: `--mimic` (shots need a window).
- The pistol shrimp (`Creatures/PistolShrimp.cs`, `PistolShrimpLook.cs`, `EnemyKind.Shrimp`; reworked 12/5, issue #56, user's ask:
  the game's story is that the aliens' trash makes the sea's mobs evolve, so no more cowboy kit: a real snapping shrimp, evolved):
  waves `ShrimpFromWave` 11 to `ShrimpToWave` 30, `ShrimpChance` of each wave, at most `MaxShrimp` (3), health `ShrimpBaseHealth` +
  `ShrimpHealthPerWave`. A salmon pink banded shrimp drawn `Size` (1.6) with the alien eyes under its head shield and one huge
  snapping claw (part 5) grown round a swallowed battery (part 6): the black and copper cell shows through cracks with neon green
  fluid glowing in them (brighter with heat and charge), a brass terminal, two copper prongs at the tip that spark as it cocks.
  It walks the navmesh keeping 7 to 14 m off. Snap shot: cocks for `DrawTime` with a rising whine (`shrimp_whine`), aim locks
  `LockBefore`, snaps a `ShrimpBubble` (18), aimed `LeadShare` 0.75 of the way ahead of a moving player (12/6, user's ask: it
  missed too often, not OP: a steady strafer is hit, one who turns during the cock still dodges; hit radius 0.7, was 0.6, the
  bubble drawn to match; fan spread 3 degrees, was 4; tested in `--shrimp`); a hit during the draw staggers it and wastes the shot. Rapid snaps (`Act.Fan`):
  `FanShots` quick snaps. Flash bubble (`Act.Charge`, every `FlashEvery` 3 draws): a 1.3 s charge, then a big slow (13 m/s)
  glowing bubble (12) that can be shot out of the air (`ShrimpBubbleBody`, 25 points) and pops with a flash (`shrimp_flash`):
  each machine flashes its own robot by distance (full inside 3 m, none past 10) and how square on it looks (looking away is a
  flicker), `PlayerAfflictions.Flashed`, up to `FlashMax` 1.5 s, never stacking: `FlashBlind` (`Game/FlashBlind.cs`, a canvas
  shader over the world under the HUD) whites out then fades through a glowing blur, with `shrimp_ring`. Online a joiner's copy
  (no damage) still pops on whoever it reaches so the flash lands for them; shooting it down on a joiner only pops their copy.
  Overheat: each snap is one `Heat` (cools one every `HeatCool` 5 s); at `HeatMax` 3 it steams (`diver_hiss`) and backs off
  for `OverheatTime` 3 s with the battery a weak spot (`HotBatteryMultiplier` 3x, 0.8x when cool); a hit there shorts it out
  (`Act.Shorted`, `ShortTime` 2.2 s, sparks, `shrimp_short`). Snap Blast: a player within `BlastRange` is thrown back. Eyes
  take double; `ClawShare` of its health into the claw or battery shoots the claw off (the battery spills) and it can only come
  in and pinch. Its gore spills trash (`TrashBits`: a battery, bottle caps, a crushed can; each bit builds a fresh model, never a static template, which leaked at exit and broke CI). The old hat class lives on as
  `ShrimpHat.cs` (the Charioteer, turtle and philosopher use it). Dev menu: Enemies, Spawn an enemy, Pistol shrimp; its moves
  (Draw, Fan, Charge, Overheat, Blast). Test: `--shrimp` (shots need a window). A new look: rerun `--spawnlag --warmup --record`
  in a window for the flash shader.
- The Glass Knuckle, the mantis shrimp (`Creatures/MantisShrimp.cs`, `MantisShrimpLook.cs`, `EnemyKind.Mantis`; was the Champ,
  the boxer; reworked 12/5, issue #57, trash evolved, no boxing kit): a wave mob from `WaveDirector.MantisFromWave` (11) on,
  `MantisChance` of each wave, at most `MaxMantis` (2), health `MantisBaseHealth` + `MantisHealthPerWave`. A peacock mantis
  drawn `Size` (1.15) standing on its curled tail: green with violet trim and dark leopard spots, blue head, orange legs and
  paddles, purple ringed meral spots on its forearms, and raptorial clubs (parts 5, 6) grown over with glowing sea glass and
  bottle caps like brass knuckles. Two big stalked alien eyes (2, 3, double damage): one on you, one wandering, until both snap
  onto you and flash (`EyesLocked`, `LockOn`, `mantis_lock`): the tell, `LockLead` 0.25 s before the one-two and at the
  haymaker's cock-back. Every punch hits twice: the club, then the cavitation bubble pops where the club was `PopDelay` 0.15 s
  later (`MantisFlash`, `mantis_pop`, `PopRadius` 1.5 m): backing off dodges the pop. The shell cracker: club and pop go through
  shields and armour (`DamageInfo.Pierce`: no perk shield, Guard (Kraken-Bot's Anchored), spear block or Hermit's
  Shell; sent over the net with the hit). One-two (jab 7, cross 10, pops 4.5), Haymaker (clubs rolled round each other, then
  18 + pop 10 that launches; `HaymakerBreakShare` shot into a club in the wind-up cancels it), Tail Coil (`Act.Guard`: curls
  its armoured tail fan up over its front, shots from in front take `GuardScale`), Meral Spread (`Act.Taunt`: rears up, arms
  spread, spots out, 40% resist, user's ask). Burrow ambush: a wave's mantis arrives dug in `BurrowChance` 60% of the time
  (`MaybeArriveDug`, only the wave's own, not placed ones) and may dig in again far from everyone (`BurrowAgain` 14 s): it sinks
  until only the eye stalks are out of a sand hole lined with trash, and lunges out (`Act.Lunge`, `mantis_burst`, 14 + pop 8)
  at a player within `AmbushRange` 5 m it can see, or when shot, or after `BurrowWait` 9 s. `ClubShare` into a club shatters it
  (glass spills); that arm only slaps. Gore spills trash (`TrashBits`: sea glass, caps). Voice `mantis_lock`. Dev menu: Enemies,
  Spawn an enemy, Glass Knuckle; its moves. Test: `--mantis` (shots need a window).
- Atlantis's own mobs (user's design, waves 31 to 40 only, scaled for the late game like the mermaids; `WaveDirector.SpawnAtlanteans`,
  rolled after the mermaids, each with its chance, cap and health base + per wave). Dev menu: Enemies, Spawn an enemy (each); their moves.
  Sounds `chariot_*`, `squid_*`, `turtle_grunt`, `discus_spin`, `shotput_land`, `torch_roar`. Tests: `--charioteer`, `--philosopher`, `--turtle`
  (`Test/AtlanteanTest.cs`).
  The Charioteer (`Creatures/Charioteer.cs`, `CharioteerLook.cs`, `EnemyKind.Charioteer`, at most `MaxCharioteer` 1, health 700 + 75 a wave): a
  red crab in a gold Greek helmet in a gold and marble chariot pulled by two seahorses (playtest 12/2: `ChariotSize` 1.2, `CrabSize` 1.3 riding at `RideHeight` with its claws over the
  front rim and its legs tucked in; they went through the chariot). Chariot Charge: it lines up (a strip on the sand,
  locks `LockBefore`), thunders `ChargeLength` along it, a player in the way takes `ChargeDamage` and is knocked flying (`ChargeKnock`,
  user's ask); into a wall or off the navmesh it crashes, dazed (`DazedMultiplier`). Whip Crack pulls a close player in. After a hit, a
  Victory Lap (`VictoryMultiplier`). A seahorse (parts 2, 3) shot for `HorseShare` swims off; with both gone the chariot
  crashes and the crab fights on foot (pinches, `OnFootMultiplier`). Head weak (0), chariot armour (4).
  The Philosopher Squid (`Creatures/PhilosopherSquid.cs`, `PhilosopherSquidLook.cs`, `EnemyKind.Philosopher`, at most `MaxPhilosopher` 1, health
  450 + 45 a wave): a purple squid in a toga, laurel wreath and gold spectacles with a tentacle beard and a scroll (deep pass 12/3, user's ask: a lofted mantle swept back to a point, diamond fins,
  wreath at its base, spectacles and moving brows, a pale skinned beard in front of a draped gold hemmed toga, skinned arms (beard
  stroke, scroll on rods), 8 skinned tentacles and 2 club tentacles; each move eases into its own pose, `Pose`; portraits
  `--philoshots --shots dir`, needs a window). It hovers 3 to 5 m up
  (no navmesh, `Sculpt.InBounds`), keeps 10 to 16 m off and jets up (`HighHover`) and back from anyone within `JetRange`, then throws a volley from up there and
  fights for `HighTime` instead of jetting again (playtest 12/2: rushed, it only ever backed off). The Question: a "?" hangs `QuestionSide`
  (60 degrees) off the player's view; looking at it for `AnswerTime` answers it, left `QuestionTime` it hurts and curses Slow. Scroll Volley:
  three `InkScroll`s lobbed in arcs (damage and ink). Eureka!: a bulb (part 3) lights for `EurekaTime`; `EurekaShare` shot into it stuns it
  (`EurekaMultiplier`), else every enemy within `EurekaRange` that a wrasse would treat (`CleanerWrasse.Treats`) heals `EurekaHeal` (15%).
  It jets out of a Question or a volley too. Eyes (2) and head (0) weak, the scroll (4) half armour. Joiners get the "?" position and the answer progress.
  The Olympian Turtle (`Creatures/OlympianTurtle.cs`, `OlympianTurtleLook.cs`, `EnemyKind.Turtle`, at most `MaxTurtle` 2, health 550 + 55 a
  wave): a sea turtle athlete on its hind flippers, laurel wreath, gold medal, a torch (playtest 12/2: the shell is a filled dome
  with an underside, its scutes on it and the gold rim on its edge; the plastron is flush with the belly, it read as a giant egg; the shot put is
  back to 0.2 (12/3). The torch flame is a small `DiverFlame` (3 cards, `quiet`: no roar or smoke; `Boost` 1.5 on the run), user's ask 12/3: the old blue and orange glow balls read as a big glitching ball). Discus Throw: it spins and throws its own shell
  straight out past the player and back on a curve (`DiscusAt`, drawn from the synced timer on every machine), hitting and shoving; while
  the shell is off it takes `ShellOffMultiplier`. Torch Run: a sprint through the player (`TorchDamage`, a shove, the Burn curse) leaving
  `GreekFire` patches that burn `FlameBurn` a second (three `DiverFlame`s each, size 0.31, 20% bigger than the old balls, fading with `Boost`; the Deep Diver's oil fires use them too). Shot Put: a ring marks the landing (locks `LockBefore`), the ball is lobbed and lands
  in a shockwave. A slap close up. Head weak (0), shell armour (1).
- Mob pace (`Creatures/MobPace.cs`, playtest #27): every mob that isn't a boss moves `Scale` 6% faster; `Creature.RunSetup`
  calls `MobPace.Apply` after `Setup`, which scales the movement fields by name (`Speed`, `SwimSpeed`, `LungeSpeed` and the rest).
- Flanking (`Creatures/Flank.cs`, user's ask: enemies bunched up in one spot): chasers of the same player ask
  `Creature.Approach`, and twice a second `Flank` sorts them round the player and gives them bearings spread evenly round
  the circle (none sent more than `MaxTurn` round); further off than `Near` (4 m) they head for a ring on their bearing
  (`RingShare` of the distance, at most `Radius` 9 m; one still far round from its bearing keeps its distance and circles), so they spiral in from all sides; close up they go straight in.
  Used by crabs and hermit crabs, spiders, Bloobers, Rocky Sharks and the pistol shrimp (the others already circle or
  ambush). Test: `--flank`. Not in the ship (playtest 12/10, mobs lost in the ship): with the ship as the stage, or the
  player or the chaser inside it, `Creature.Approach` is the player itself, no flank point or crowd offset (those landed
  behind a bulkhead, in the next cabin or on another deck, and walkers went to that room).
- Crowd spacing (`Creatures/Crowd.cs`, 12/3, user's ask: enemies spread out, not piled into one heap): once a physics
  frame living enemies narrower than `MaxMember` (2.2 m, so not bosses) go in a 3 m grid; `Crowd.Push` is the shove off
  neighbours closer than `Gap` (1.25) x their summed body radii (`RadiusOf`, from the spread of their hit parts, as the
  bodies live in rigs of their own; a heavier neighbour shoves harder), cached per creature per frame. `Creature.Approach`
  adds `Crowd.Offset` (up to `MaxOffset` 2.5 m) to every chaser's goal, so swimmers and walkers steer round each other and
  fan out round the player; `NavAgent.Update` adds the flat push to a walker's velocity, so crabs and spiders at the player
  shuffle into a ring instead of standing in each other. Host only. `--nocrowd` turns it off. Test `--crowd` (8 crabs and 6
  Bloobers from one side): overlapping pairs 10.5 to 0.5 on average, about 0.08 ms a frame; `--chase` unchanged (19-20 of 36).
- The Abyss's route map (`Creatures/ChaseMap.cs`, user's ask: enemies should hunt the player through the maze): the cave
  floor as 1.5 m cells, open or rock (read from the colliders on first use, again after the statue slides), and a
  distance map filled out from each hunted spot (Dijkstra, cells beside rock cost 2.5x, refreshed every 0.6 s, 8 kept).
  `ChaseMap.Waypoint` gives the furthest point down the route a chaser can see (at least two cells on); `Flank.Point`
  uses it in the Abyss for chasers without their own navmesh agent (`Creature.PathsOnNav`: crabs, spiders, shrimps keep
  theirs), so swimmers go round the corridors instead of popping up over the walls, and every third chaser (`Flank.CutOffLead`)
  heads for where the player is going, 2.5 s ahead, to come at them from the front. The Puffer and the Squilien use it
  too. `Creature.HuntBoost`: a Bloober, Rocky Shark or Puffer far round the maze from its player swims up to 1.45x faster
  (from 25 to 60 m of route), so players out after keys stay hunted. Test: `--chase` (every Abyss kind from the far cave
  mouths to a player waiting in the middle or outer ring, 40 s: before 16 of 36 reached the player, Bloobers 0 of 4,
  Puffers stuck 10 s; after 18 to 20, Bloobers 4 of 4, no Puffer stuck. Squiliens keep their distance by design, the
  Warden is slow).
- The Squilien steers by the navmesh when a wall is between it and the player (`Squilien.Detour`; in the Abyss the route map first, `Squilien.Route`; they were stuck behind the Abyss's maze walls and the wreck's decks; checked in `--abyss`).
- The Squilien swims like a jellyfish (user's reference video): each stroke the bell squeezes narrow and tall, then
  relaxes wide and flat on an underdamped spring (the jelly wobble), and the tentacles trail and sway slowly instead of
  whipping (`Squilien.PoseBody`). Test: `--jelly` (with `--shots` in a window, portraits from the front, side and
  below, then a side-on frame every 0.1 s).
- The Squilien's frill of spines round the bottom of the bell is gone (user's ask 12/3; a simpler smooth-dome remake
  was tried and turned down: keep the bell, spots, eyes, crown and tentacles as they are). The spots, the crown and the
  eyes ride the bell's squeeze and relax (`Squilien.spotDots`, `SpotRestWide`/`SpotRestTall`; user's ask: they sank in
  and popped out as it swam, fixed to the bell while its skin changed shape).
- Sounds (`Tools/godot/make_sounds.py`, `godot/assets/sounds/README.md`): needs numpy only. Each recipe's randomness is seeded from its
  name (`Sounds`), so editing one leaves the others alone and a full run matches the files; the real recordings (`RECORDED`) are
  skipped unless named; `finish` eases the ends on a cosine (straight cuts clicked). The sound review (user's ask) dropped the dead
  Magnet-Bot and Plunger-Bot sounds and the old plain footstep, and softened `deny` (it was two raw square waves, the loudest sound). Round 2 (user's ask: weapons that borrowed another thing's sound): the harpoon shotgun (`harpoon_shotgun`, was the harpoon
  twang plus a pitched-up shotgun), `harpoon_unhook`, the grapple, the Lantern Lure, the pinball plunger, the trident shooter, energy shields (was glass), Full Choke's
  slug (the Gore Vac keeps its original sounds, user's ask: `gorevac_*` are the files from before the review, no recipe); the hook hand's `hook_swish`, `hook_lunge`, `hook_yank` (12/11; redone 12/12, user's ask: no cutlass whoosh or steel tink, now a soft low water push, all under ~1.5 kHz). The Siphon Gun's `siphon_shoot` (a soft pneumatic thwup) and `siphon_stick` (a wet suction-cup schlup) replaced the long `kraken_suck` on its shots and hits (12/12, user's ask). The Hook-Bot
  and Pinball-Bot tests check theirs played. Round 3 (user's ask: fix ones that still sound off): booms that were
  nearly all sub bass were silent on laptop, phone and Deck speakers (the Leviathan's moan had nothing over 300 Hz), so `presence`
  adds harmonics in the mids and trims the deepest sub (the list at the end of `build`); `land`, `low_health`, `jet_thrust`,
  `axe_hit`, `warden_clap` and `spot_spider` were reworked.
- Sea floor props come from `Tools/blender/sea_props.py` and are placed by `godot/Code/Game/SeaDressing.cs`
  (fixed seed). Dock wood textures: `python Tools/blender/wood_textures.py`.
- Crashed alien saucer (issue #75, user's pick 12/6, `Game/AlienSaucer.cs`): the shore's landmark (area 1 only, built in
  `Level` before the dressing and navmesh; `AreaTwo.Go` clears it). Picks the flattest spot 26 to 52 m out (fixed seed),
  away from spawns, stations, the landing and teleporter, scoring the level's own rocks/kelp/cliffs against a spot; what is
  left of them inside the rim is removed (before `VegetationColliders`), floaters there resettle (`Covers`), junk and mines
  keep off. A 13 m half-buried disc, breach turned to the landing: a walk-in hull (floor 10.3 m, inner wall 10, 3.3 m
  inside), a hub ring round the reactor, three rooms behind bulkheads (BRIDGE, SPECIMEN LAB with tanks, ENGINE BAY via a
  rear hatch), a top deck under the glass dome reached by a sand berm and a fallen panel. Colliders follow the drawn
  shapes (cylinders for floor, ceiling and dome; `--wallprobe` checks). Test `--saucer` (in CI): placed, nothing of the
  level inside the hull, every room and the deck reached on foot and stood on, shots from `Views` with `--shots`.
- Model viewer (dev menu, Enemies, Model viewer; `Game/ModelViewer.cs`): every model in `Game/ModelCatalogue.cs` (each entry's
  variants and moves, shared with `--modelboard`) on a clear lane of sand in the game's own light, a free noclip fly camera by
  default (user's ask: drag to look, WASD fly, Q/E or Ctrl/Space down/up, Shift fast, wheel speed; "Orbit" for the old drag/wheel/pan
  camera), creatures held still on arrival (user's ask; a move frees them for its length), its moves, Free/Hold still/Death, speeds, turntable. Waves stop, the robot can't be hurt, the ally spider is
  sent away; Esc or Close puts it all back. The Abyss bosses only in the Abyss. Test: `--modelviewer` (shots need a window).
- Model review board (art review artifact): `--modelboard` (needs a window, run with `--fixed-fps 30`) spawns every model on open sand
  and runs it through its moves; with `--glb` (`Test/ModelExport.cs`) each one is saved as a .glb with its motion baked into named
  clips (parts sampled 15 a second, shader paint flattened to each part's rendered colour, robots from their third person rig);
  without it, jpg frame loops for `Tools/godot/modelboard.sh`. `--only a,b` takes model slugs.
- Desktop shortcut: run `Tools/godot/make_desktop_shortcut.bat` once; the shortcut runs `play_latest.bat` (pulls main, builds, plays through `play_dev.bat`; it imports assets on every run, since a never-imported model shows up missing).
- Release: `bash Tools/godot/release.sh` builds, smoke-tests and pushes to itch.io (`jadjoker/risk-of-copyright:windows`).
  Every push to `main` also publishes (a push to a `claude/**` branch is built and tested, not uploaded):
  `.github/workflows/itch.yml` (the job may run 210 minutes, user's ask) builds, exports, runs the headless tests and `butler push`es the Windows build (channel
  `windows`) and the tested Linux build (channel `linux`, for the Steam Machine) (needs the `BUTLER_API_KEY` repo secret; the
  page is `Tools/godot/itch_target.txt` unless the `ITCH_TARGET` repo variable is set).
  Every game run is `timeout -k 15 N`: a hung game ignores the plain stop (the .NET runtime catches it), so it is killed
  15 s later; without it one hang (`--gibs`, 12/5) ate the whole 210 minutes. `--gibs` prints each mob before spawning it.
- Blender scripts for Godot assets write to `godot/assets` (`buy_station.py`, `dock_house.py`, `fps_rifle.py` with
  `RIFLE_OUT` set, and so on).
- Commits reference the migration (#26) or playtest (#27) issue. Chat-only tasks need no issue.
- Merging: once a change passes CI on its `claude/**` branch, merge it to `main` (which publishes) without asking (user's standing instruction).

- The world feels alive (user's ask, test `--alive`). `Game/SeaStir.cs`: blasts (`AlienBlast.Spawn` calls `SeaStir.Blast`),
  gunshots (`PlayerWeapon.Shoot`), hard landings and dropped enemies are "stirs" in `SeaStir.Recent`; the glow bulbs
  are shoved off their drift, Atlantis's fish schools burst apart and gather (`FishScatter`), swaying plants are shoved
  over and spring back (`Sway` lean) and lean toward the Gore Vac's nozzle (`SeaStir.Pull`); silt rings roll off the
  sea bed (`SiltRing`, `SiltColour` by area); a kill of 500+ health leaves a `GooHaze` in its `Creature.Blood`.
  Enemies: `Creature.Voice` (`spot_*` sounds) cries out on spotting a player and calls now and then (`EnemyVoices`,
  spaced across all enemies); the last enemy of a wave panics once (`WaveDirector.LastOnePanics`, `Creature.Scare`:
  `Seen` gives the flee point while `Scared`; crabs use their panic; bosses, kamikazes, swarms and scenery have
  `CanScare` false; running when badly hurt was dropped, user's choice); crabs far off forage (`JunkCrab.Foraging`, synced), mermaids glance
  at each other. `Game/AreaLife.cs`: `Tension` 0 to 1 over an area's ten waves; the shore's leviathans circle closer and
  lower, the wreck's hull groans (`hull_groan`), the Abyss's moss lamps flicker and go out (`AbyssProps.MossLamps`), big
  blasts shake rubble off its roof (`GibRecipes.CaveRock`, `rock_crumble`), a `SkylightPass` leviathan crosses the
  skylight on boss waves and sometimes late on (`leviathan_moan`, the statue's light dims), and Atlantis's heart beats
  faster (`AtlantisHeart.BeatRate`).
- Performance (`--perf`, a window: frame times idle, in a gore-heavy fight, with the Gore Vac sucking and in a
  shot barrage, plus per-label code times from `Core/Perf.cs`; `--perfsplit` shows what each big subtree and the
  per-frame nodes cost). Patterns kept on purpose: goo drops are one `GooDroplet` system drawn as a MultiMesh, each drop stretched along its own flight (no node
  per drop); `AlienBlast` shards and smoke are MultiMesh batches with shared per-colour materials; `GoreBall` reads
  enemy part positions once per frame (`EnemyParts`); gibs set gravity/drag only on change and use continuous
  collision only while fast; all `Sway` plants are moved by one driver; `UiStyle.DrawFrame` and the HUD widgets reuse
  their style boxes; alien floaters far from the player update every other frame. Don't reintroduce per-frame
  allocations (LINQ `ToList`, new StyleBoxes, group queries) in hot paths.
  The Godot perf pass (Nov 2026): `--perftypes` switches off each code type's per-frame work in turn (paired
  before/after) in idle and in a fight; `--perfcreatures` times ten of each enemy (`Perf.Time` labels in their
  `_Process`); `--perf` logs each hitch frame (its code labels, GC counts and render pipelines built; `--warmup` runs
  the dock warm-up as in play). Kept on purpose: `NavAgent` asks the navmesh's closest point only every `SnapEvery`
  (it cost ~0.5 ms a call) and keeps the feet on the floor by a ray (plus the navmesh's height) between, and plans paths
  at most every `RepathEvery`; paths planned a frame are `PlansPerFrame` (1) and more while the frame's searches took under
  `PlanBudgetUsec` (2.5 ms; one a frame starved a crowd in the ship, 12/10). Between plans the path's end follows the goal
  only while its last corner still sees it (`NavAgent.Follow`, a ray), else the next plan comes as soon as there's time; in
  the ship an agent with no path yet waits for one (outside it still heads straight at the goal); an agent with no half
  metre of headway for `NoHeadway` (3 s) plans again (`NavAgent.Replans`). Ship chase test in `--shipfights`: walkers let
  loose in every room find the player in the saloon (9 of 10 in 75 s; 2 to 4 of 7-9 in 45 s before); `Shapes.Tint` only touches a material when its colour changed; HUD labels go through
  `LabelSet.Show`/`FontColour` (setting a label's text relays it out); far sea mines, swaying plants and alien floaters
  update in turns; gib templates are shared between colour shades (`GibRecipe.Shape`, `GibKit.Recolour`), built
  at most two a frame, prewarmed when each creature spawns and in batches on the dock; `ShaderWarmup` draws the
  common effects once on the dock so their first-draw stalls happen there; `Sfx.PreloadAll` loads every sound on a
  worker thread at start; the Gore Vac catches resting pieces a few a frame. Mass deaths: past `Creature.DeathBudgetMs` a frame the falling
  apart waits for the next frame (`RunLateDeaths`, Killed still fires at once); a killing shot skips the hit's wound
  (`Creature.Lethal`); goo spray rays run in the next physics tick; the goo decal textures (made in code) and the visor splats are
  loaded at level start and held (a texture no decal uses leaves the decal atlas, rebuilt when it comes back). `--perf`
  kills the dozen inside the measurement and splits each hitch into process, deferred calls, frame end, draw, physics.
  Wave-start freezes (Nov 30): Godot compiles a material's shader on the frame it is first drawn, so each new enemy froze
  the game for seconds on a cold cache. `Gore/ShaderPrep.cs` draws every look once behind a loading screen, once a launch.
  What is compiled belongs to the shader OBJECT, so hold 3D shaders in a static `Shader` field, or make them from a
  `const string` with `ShaderPrep.Shared( Code )`; a `new Shader` made per use is compiled again in play. New enemies or new
  looks: rerun `--spawnlag --warmup --record` in a window (rewrites assets/warmup/materials.tscn). `--spawnlag --warmup`
  with APPDATA set to an empty folder measures every enemy's first appearance from a cold cache.
  Ship stage draw cost (12/7, user's ask: fps in the ship): inside the sealed liner the whole shore (junk piles ~95 meshes
  each, dumping signs, dressing) drew behind the hull, and the sun's shadow pass drew it again: up to 7600 draw calls a
  view. `Game/ShipOcclusion.cs` (added at the end of `AreaTwo.Go` on the ship stage, undone on leaving it) makes the
  ship's opaque faces over `MinFace` 0.3 m² an `ArrayOccluder3D` (~32k faces) with occlusion culling on, turns the sun
  shadows off, and gives every outside mesh a visibility range of the murk's end + `PastFog` 12 m (windows still show
  out). Worst views went from 2000 to 7600 draw calls to under 800, most rooms 120 to 200. Test: `--shipperf [quick]`
  (needs a window: draw calls per room four ways, then the breach without it, which must be at least double).
  Ship stage lag, part 2 (12/9, user's ask): every room drew the whole liner (~390k triangles; the outside kudzu and vines
  alone 226k) since `MeshKit` merged it into one mesh per material, which can't be culled. `MeshKit.Cell` (ship: 12 x 7 x 9
  design units) splits each material's mesh into cells, so the occluder and the view cull the rest: median triangles a
  view 442k to 153k, worst 700k to 475k, draw calls about the same (`--shipperf` also lists the biggest meshes by
  triangles and each shadowed light). `Nav.Bake` on the ship stage bakes only `ShipWreck.StageBounds` (the ship +4 m and the Diver's sand off the breach): the seabed
  outside is out of reach, and its polygons (28.8k, now 9.8k) made every `Nav.Closest` ~1.4 ms and `Nav.Path` ~4 ms;
  `--perfhorde wreck` went nav 1.8 to 0.5 ms a frame, the crew's thinking 2.0 to 0.9, p95 frame 15.7 to 10.9 ms.
  `ModelViewer.OpenLane` falls back to the sand where there's no navmesh (tests out on the wreck site's sand).
  Leaving the ship, the new area's navmesh only lands at the end of the physics frame, so `Nav.Closest` in that frame
  gives the sea floor under the spot (it read the ship-only map and put the player at a ship spot in the Abyss).
  Host lag (Dec 6, user's ask: their PC stuttered hosting while the joiner's didn't; the host runs every creature):
  `--perfhorde [shore|wreck|abyss]` (headless is fine: it is the CPU side) lets real waves build round the unhurt player
  and prints frame times, Godot's process/physics times, creatures by type, code labels and each type's cost (off/on).
  Once a minute in a wave the log gets a `[perf]` line (median and slowest 1% frame, hosting or not, creatures by type,
  nodes: `Clock.WatchMinute`), so a host's lag can be read back from godot.log. Found: the six-pack eels (`Bloober`)
  asked `ResourceLoader.Exists` for their serpent model several times per segment per frame (now asked once: their
  code went 0.18 to 0.06 ms an eel); eels over `Bloober.FarAway` from every player pose their body every other frame
  (`--sixpack` checks); the creature snapshot reuses its list.

# Rules and backlog

- No on-screen instruction text for bosses and no floating world labels (user's ask 12/3): `HudOverlays` boss
  callouts (SHOOT HER THROAT!, LOOK AWAY!, HOOKED!, SHOOT HIS HAND!, the Hermit's FOGHORN/BELLY, SHOOT YOUR WAY OUT!,
  CUT THE TENTACLE OFF!, the Diver's objective and phase banner, the whirlpool hint) are gone; so are the Label3Ds over the
  teleporter, the Abyss hole, the buy stations, level `text` objects, the Champ's taunts, the Charioteer's victory
  lines, the shrimp's DRAW! and the squid's answers. Kept: MASH prompts and counters, revive, IRRADIATED, WHIRLPOOL
  countdown, boss bars, the squid's "?", painted shop signs. Tell the player with looks and sounds, not words.

## Backlog
- Work items live in GitHub Issues (github.com/jadjoker/zombie/issues), tracked on the project board "Risk of Copyright Backlog" (github.com/users/jadjoker/projects/1).
- Every issue goes on the board (the board auto-adds new issues into Workshop; `.github/workflows/presort.yml` moves `bug` and `playtest` issues to Todo, using the PROJECT_TOKEN secret).
- Columns: Workshop (idea still being fleshed out) -> Todo (ready to build) -> In Progress (optional) -> Done.
- Reworks of finished items: a new issue titled "Rework: ..." with the `rework` label, linking the original ("Refs #12"), placed in Todo (or Workshop if unclear). The original stays Done.
- Check open issues before starting work, and note the issue number in commits ("Fixes #12").
- CLI: `"C:/Program Files/GitHub CLI/gh.exe"` (`issue list`, `issue create`). Labels: bug, playtest, idea, workshop, rework, enemy, map, weapon, movement, art, needs-testing.
- Junk piles (issue #61, No Dumping #58): `Game/JunkPile.cs`. `JunkPile.Lay` (Level before the bake; `AreaTwo`, `AbyssArea`, `AtlantisArea` before theirs: clears the last area's, lays only in areas 1 and 2) puts `BasinCount` 7 / `WreckCount` 9 mounds from a fixed seed per area (same on every machine) on fairly level sand, off spawn points, stations, the landing, the arrival pad, the wreck's plain and solid things. Each: a sludge cone (convex collider on World, `RockMeta`) stuck with tires, trash bags, crates (some alien, glowing) and litter, built in code. Shots stop on it; `MaxHealth` 900, at each quarter the top layer of junk sheds as tumbling `JunkBit`s and the mound sinks; at 0 only a stain is left and shots pass. The navmesh baker read the cone as a hollow shell and baked floor under its peak: an inner `Filler` plate stops that (off once the mound sinks). The navmesh is not rebaked when a pile is gone. Weapons (`PlayerWeapon`, melee, harpoon, trident) hit it like the sea floor. Online: joiners send hits (`Net.SendPileHit`, `NetPiles.cs`), the host sends stages (`SendPileList`, on a change and every 2 s). Test: `--junk` (shots need a window).

## Screen look setting (Flat, Flat + detail, Clean)
- Pause menu "Screen look" button cycles Flat, Flat + detail, Clean. Saved as video/look in the settings file; empty keeps the level's own (Flat). `game/look` in project settings still wins for dev runs.
- Flat + detail (`Look.FlatDetail`, style 13): Flat's bands on the brightness of a blurred copy, applied as a brightness scale (0.6 to 1.5) on the sharp image, saturation 1.15. Textures keep their own colour and grain. The first version (colour bands times a detail ratio) blew dark rooms out to pure red and green; its first shots hid that because the .glsl had not been reimported (run `--headless --import` after editing a compute shader, or shots show the old one).
- Ship texture pass (12/6): cloth and bedding Fabric019, brass and silver Metal038 tinted, silt Ground054, books dyed Leather037, funnels (buff) and hazard stripes and the ammo locker PaintedMetal013 tinted, hold doors MetalPlates006. Left smooth on purpose: china, glass, glows, kudzu. Small props need a small repeat: the bridge wheel uses `helm_wood` (0.35) and brass is 0.15, since a 1.5 m wood repeat across a 5 cm spoke shows as flat colour. The wheel is now an open rim with spokes and handles (it was a solid disc).

## Loose furniture slid down the heel (12/6)
- User's catch: the ship lies at 27 degrees (23 since 12/8), so anything not bolted down should have slid to the low side (+Z).
- Bolted, left in place: dining tables, about 18% of saloon chairs, cabin tables, bunks, wardrobes, shelves, the bar, gym machines, kitchen counters, the crew mess tables and benches, the fireplace.
- Slid: the other saloon chairs and cabin chairs (`ChairScatter.Settle`: from where they stood, +Z in 5 cm steps until blocked, mostly fallen), lounge sofas (slewed, some on their backs), low tables, piano, palms, library tables, stools and globe, smoking-room card tables and armchairs, officers' desks, suitcases (`Slide`: pieces slid lowest first, each stopping at the low wall or the piece below; bolted things are `Stop`s).
- Shots: `ship_*_low` views look down the heel at the piles.

## Scanned textures beyond the ship (12/6)
- `ShipTextures.Scanned` works on any mesh (object space triplanar, `size` in the mesh's own units, metres outside the ship).
- Junk piles (`JunkPile.Mat` by key: wood, crates, cans, hubs, the sludge mound), treasure chests (planks and rusty iron), the dock house (`DockHouse.Surface` by colour: the three woods and the roof), Abyss props (brass, rust, planks, the rowing boat). Plastic bags, tyres, goo, glass and glows stay plain.
- Atlantis (`Atlantis.Scan`, keeps the city's rim light): marble Marble021, obsidian Marble016, rock Rock063, roofs and terracotta RoofingTiles013A, gold Metal038 (still emissive), wood, sacks. Cheese, coral, domes, banners and glows stay plain.
