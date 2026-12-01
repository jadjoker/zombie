# Sounds

Most are placeholder sounds made from code by `Tools/godot/make_sounds.py` (nothing to license). Except these, which
are real CC0 recordings (no credit needed, licence text in `CC0_LICENSE.txt`), set up by `Tools/godot/import_sounds.py`
(issue #36); the generator skips them unless asked for by name: `rifle_shoot` (AR-15) and `shotgun_shoot` (Benelli Nova), from
the Free Firearm Sound Library by Ben Jaszczak; `footstep_dock_0..4` (wood) and `footstep_floor_0..4` (soft, played
lower on the sea floor), from Kenney's Impact Sounds. The generated ones that are numbered (`dock_wave_0..2`, `gull_0..2`,
`stab_squish_0..2`, the ally spider's flesh stab) are picked at random (`Sfx.Pick`). The player's own gunfire plays on
the `Gun` bus, which filters it to sound underwater. Rerun it after
tweaking a recipe (each sound's randomness is seeded from its name, so editing one leaves the rest as they are). To use a real recording instead, drop a file here with the same name (`.ogg`, `.wav` or `.mp3`;
remove the generated `.wav` of that name). Missing names are silent.
Big booms get `presence` in the script (harmonics small speakers can play): check new low sounds on a laptop or phone.

| Name | When |
| --- | --- |
| `rifle_shoot`, `shotgun_shoot` | a shot (the weapon's ModelName + `_shoot`, or its `ShootSound`) |
| `mag_out`, `mag_in`, `dry_fire`, `weapon_switch` | reloads, an empty trigger, switching weapons |
| `hit_world`, `hit_flesh`, `axe_swing`, `axe_hit` | bullet impacts, melee |
| `jump`, `land`, `dash`, `slide`, `jet_thrust`, `surge`, `swim`, `splash` | the robot's moves (footsteps are the recorded `footstep_dock_*` and `footstep_floor_*`) |
| `hurt`, `death`, `death_womp`, `low_health` | player damage, death, the sad trombone, the heartbeat under 25% health |
| `splat`, `gib`, `creature_death`, `stab_squish_*` | gore |
| `creature_attack`, `crab_snap`, `ink_throw`, `harpoon`, `spot_*` | enemy attacks and calls |
| `dive_whoosh`, `dive_impact`, `dock_wave_*`, `gull_*` | the dive and the dock |
| `wave_start`, `wave_cleared`, `suit_alarm`, `suit_restore`, `buy`, `deny`, `heal`, `ui_click` | waves, stations, menus |
| `trident_*`, `shield_block`, `shield_break`, `bubble_*`, `bubbles` | the trident shooter (`trident_fire`) and spear, energy shields, the Bubble Cannon |
| `gorevac_*` | the Gore Vac (user's ask: its original sounds, copied from before the sound review; not made by the script) |
| `slug_zip` | Full Choke's slug |
| `harpoon_shotgun`, `harpoon_reel`, `harpoon_unhook`, `break_open`, `shell_eject`, `shell_insert`, `break_close`, `sword_swish`, `sword_jab`, `lure_throw`, `lure_land`, `grapple_fire` | Hook-Bot |
| `spine_shot`, `seed_lob`, `coral_grow`, `coral_shatter` | Coral-Bot: the Spine Gun and polyp turrets, Reef Seeds, walls growing, coral growth shattering |
| `goo_*`, `jelly_*`, `boing`, `pinball_ding`, `pinball_hit_1..6` (recorded), `flipper`, `plunger_pull`, `plunger_launch`, `magnet_clang` | Goo-Bot, Pinball-Bot |
| `eel_beam`, `eel_discharge`, `eel_mine_throw`, `eel_mine_land`, `eel_pulse`, `eel_mine_blast`, `eel_ride`, `eel_overload`, `eel_thunder`, `eel_storm` | Eel-Bot: the beam (every 4 ticks), the discharge, the mines, the ride, Shock and Awe, Thunderhead, Storm Trail |
| `fry_start`, `fry_sizzle`, `cook_ding`, `flambe`, `mallet_swing`, `mallet_smash`, `spatula_flip`, `meal_drop`, `meal_eat`, `truck_horn`, `truck_hit`, `grease_burn` | Chef-Bot: the fryer, each cook stage (pitch climbs), Flambe, the mallet and flip, Chef's Kiss, the Food Truck, Grease Trail |
| `boss_spawn`, `beam_*`, `card_throw`, `missile_*`, `mine_tink` | MC-51, missiles, sea mines |
| `kraken_*`, `glass_*`, `whirl*`, `cannon_*`, `ghost_*`, `ray_*`, `foghorn_*`, `hermit_*`, `lamp_focus`, `warden_*`, `mother_*`, `shrimp_*`, `spur_jingle`, `leviathan_*`, `stomach_gurgle`, `queen_*`, `puffer_*`, `octo_*`, `shell_crack`, `rock_crumble`, `hull_groan` | bosses and the other creatures |

Creatures make wet and mechanical noises only, no voices (the `spot_*` calls are croaks, clicks and hisses).
