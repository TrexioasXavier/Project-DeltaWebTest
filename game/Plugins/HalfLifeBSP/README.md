# Half-Life BSP Loader

Loads Half-Life 1 maps (`.bsp`, version 30; Blue Shift's lump order is detected) into Elintria scenes,
and runs them in Play mode.

## Setting up

1. Install the plugin: **Window > Plugin Manager**, then install the `HalfLifeBSP` folder from the
   engine's `Packages` directory.
2. Put the game's files in the project. The default folder is `Assets/BSPContent`; you can add others
   in **BSPLoader > Settings**. The loader finds files by their Half-Life names, so the folder layout
   inside is up to you:
   - `maps/*.bsp`
   - `*.wad` texture files
   - `models/*.mdl`, with their `T.mdl` and `01.mdl` companions. Keep the multiplayer player models
     in `models/player/<name>/`. A player model is built round the middle of the body, so one copied
     over the monster model of the same name (`barney.mdl`, `scientist.mdl`) makes that monster stand
     waist-deep in the floor. The import warns when it finds one.
   - `sound/` or `sounds/`, with `sentences.txt`
   - `sprites/*.spr`
   - `graphs/*.nod`
   - `gfx/env/*` for sky images
3. Open **Window > Half-Life > BSP Loader**.

The runtime uses parts of the engine's C# API (`ElintriaSharp.dll`, which sits beside
`ElintriaEditor.exe`) that are newer than its first release. Build the ElintriaSharp project for
the configuration you run, Debug or Release. The solution now builds it with the editor. If the
Console in Play mode says "Could not load type 'Elintria.HostCommands'" (or another type), that DLL
is out of date.

## The BSPLoader window

| Tab | What it does |
| --- | --- |
| Maps | Every map, with its BSP version and lumps, counts, the WADs it needs, and what the content folders lack, with fixes. Import a map as a new scene (double-click it) or add it to the open scene. |
| Entities | The selected map's entities, with search and a group filter. For each one you get its keys, its connections in both directions, its sounds, *Load into scene*, *Find in scene* and *View model & anims*. |
| Models & Animation | A preview you can turn and zoom; sequences you can play and scrub (frame, speed, loop); body groups (heads, weapons) and skins; animation events. *Extract clip* writes an Elintria `.anim`; *Place in scene* adds the model. |
| Sounds | Every sound and every sentence, to play and to extract (to `Assets/HalfLife/Sounds`). |
| Textures | Every WAD and every texture in it, with a preview and the texture's kind (masked, liquid, animated, and so on). |
| Messages | Everything the last import could not do, with how to fix it and a link to the entity involved. |
| Settings | Content folders, import defaults (scale, lightmap gamma and brightness, what to import) and the Scene-view gizmos. |

## What an import writes

- `Assets/HalfLife/Textures/*.png`: WAD textures, shared between maps.
- `Assets/HalfLife/Maps/<map>/`:
  - `Textures/`: the textures embedded in the map;
  - `Lightmaps/`;
  - `Materials/*.elmat`;
  - `Geometry/*.obj`;
  - `<map>.hlgraph`: the AI node graph.
- `Assets/HalfLife/Models/<model>/`: model textures and materials.
- `Scenes/HalfLife/<map>.elscene`, laid out as:
  - `<map> (BSP)`, holding `BspWorld`
  - Geometry, Entities, Triggers, Spawns, Paths, Nodes, Lights, NPCs, Sounds, Effects, Logic, Items, Player

Every entity keeps all its keys in its **BspEntity** component, and the Inspector shows a summary of
each one: its class, name, direction, flags, keys, sounds, everything it fires (with multi_manager
delays) and everything that fires it. You can select any connected entity from there.

## Scene-view gizmos

- Trigger and brush volumes, coloured by group.
- Facing arrows, and the player hull at spawns.
- Connections, coloured by kind:
  - target, killtarget (dashed), master, multi_manager (with delays), scripted sequence;
  - path chains for trains and paths.
- The AI node graph.
- Labels: class and name above each entity, plus a detailed card for the selection.

By default, connections are shown for the selection and for three steps along what it fires. You can
switch to all connections, or none, in Settings.

## Play mode

The runtime (`csharp/`) is plain C# on Elintria's scripting API:

- **Movement:** BSP hull collision, Half-Life player movement, ladders, water.
- **Triggers:** once, multiple, relay, counter, push, hurt, teleport, changelevel, auto, camera, gravity,
  friction; plus multisource masters.
- **Logic:** multi_manager, env_global and globals.
- **Movers:** doors, buttons, trains, platforms, rotating, breakables, pushable crates.
- **Weapons:** Half-Life's fourteen in the player's hands, with view models; mounted guns
  (func_tank and its kinds); tripmines; game_player_equip and player_weaponstrip.
- **NPCs:** NPCs on the node graph, scripted_sequence and scripted_sentence, monstermaker. Monsters
  fight, take damage and die; scientists and guards talk and follow.
- **Sound and screen:** sounds and sentences, the HUD message, fade and shake.
- **Effects:** sprites, sparks, smoke, debris, blood and explosions are drawn as particles.

A level change fades the Game view to a loading screen and loads the next map's scene. If that map
has not been imported yet, it is imported at this point. The player arrives at the matching landmark
with the same velocity and view. When you press Stop, the editor goes back to the scene that Play
started in.

## The player

The import makes a **Player** where the game would start you. That is the map's first
`info_player_start`; on deathmatch, Counter-Strike and co-op maps it is the first
`info_player_deathmatch` or `info_player_coop` instead. It has a **Player Camera** at eye height and a
**Player Body** (Gordon, `models/player/gordon/gordon.mdl`, else `models/player.mdl`). In the Scene
view the body shows where you will stand.

Its script, **BspPlayer**, is Half-Life's own player movement (`pm_shared`) on the map's own collision
hulls, so stairs, crates, vents, ladders and water behave as the level designer built them.

| Key | Action |
| --- | --- |
| W A S D | Move |
| Shift | Walk (or run, with *Hold Shift To Run*) |
| Space, or the mouse wheel | Jump |
| Ctrl | Crouch (crouch-jump to clear 18 units more) |
| Mouse, or the arrow keys | Look |
| E | Use: press buttons, open doors, talk to people, take a mounted gun |
| Hold E | Turn valves, charge health or suit, drag a crate |
| Left mouse | Fire (with no weapon, a punch that breaks glass and crates) |
| Right mouse | Secondary fire |
| 1 to 5 | Weapon slots (press again for the next weapon in the slot) |
| Q | Last weapon |
| R | Reload |
| C | Switch between first and third person |
| V | Noclip |
| Esc | Free the mouse, or capture it again |

With *Wheel Jumps* off, the mouse wheel changes weapon instead.

- **Triggers and touch.** Walking into a trigger sets it off: once, multiple, push, hurt, teleport,
  gravity, friction, changelevel. A push moves the player as the game does: sideways while inside
  it, with the speed carried on when they leave. Lifts, trains and conveyors carry the player.
- **Items.** Walking over an item picks it up, unless the player can't use it: a medkit at full
  health, ammo already at its limit. It then stays where it is, as in the game. The long jump
  module works (crouch and jump while running).
- **Use.** Like Half-Life, E uses whatever the crosshair is on. Failing that, it uses the usable
  thing within 64 units that the view points at most directly, as long as it isn't behind a wall.
  `HL_Prompt` shows what E will do: "[E] Press", "Press (locked)", "Open", "Close", "Turn (hold)",
  "Charge health (hold)", "Follow me", "Wait here", "Talk", "Take the gun", "Drag (hold)".
- **Health.** Fall damage works as in the game: landings over 580 u/s hurt. The suit soaks up
  damage. Damage pushes the player away from what caused it, so a rocket at the feet throws them.
  On death the screen fades and they respawn at the start. `HL_Health` shows health and suit,
  `HL_Speed` shows speed, and `HL_Ammo` shows the weapon and its ammo.
- **Bodies.** Monsters block the player as walls do. The player can stand on them and push crates
  by walking into them.
- **Unsticking.** A player put inside a wall is nudged out to the nearest free spot.
- **Level changes.** Health, suit, the long jump module, weapons and ammo all carry over.

### Weapons

The player carries Half-Life's weapons, with the game's ammo limits, damage, spread and rates of
fire. Each one shows its own view model and animations. On import, each `v_*.mdl` in the content
becomes a hidden "View Model" child of the Player Camera.

| Slot | Weapons |
| --- | --- |
| 1 | Crowbar |
| 2 | 9mm pistol (secondary: faster, less accurate), .357 magnum |
| 3 | MP5 (secondary: a contact grenade), shotgun (secondary: both barrels; reloads a shell at a time), crossbow (a bolt that sticks in walls) |
| 4 | RPG (follows its laser dot; secondary toggles the laser), tau cannon (secondary: hold to charge, which kicks the player back), gluon gun (a beam while held), hivehand (homing hornets; secondary: fast ones; regrows its ammo) |
| 5 | Hand grenades (hold to cook the three-second fuse, release to throw), satchel charges (throw, then fire again to set them off with the radio; secondary throws another), tripmines (on the wall in front; the beam arms after 2.5 s), snarks |

- **Starting out.** A single-player map starts empty-handed, as the game does. A multiplayer map
  (one with deathmatch spawns) gives the crowbar, the pistol and 68 rounds, unless its
  `game_player_equip` says otherwise.
- **Shots.** Bullets hurt what they hit, whether monster, breakable, shootable button or door, mine
  or the player. They draw blood (red, or yellow for aliens) or throw sparks, and the guns are loud
  enough for monsters to hear.
- **Explosions.** Explosions hurt everything nearby that they can reach, less with distance, and
  set off charges and mines close by.
- **Drops.** Dead soldiers drop their guns, and breakables leave what their `spawnobject` names.

### Monsters and people

Every monster class has the game's health, size and attacks:

- **Fighting.** A hostile monster that sees the player, or hears them shoot, chases them through
  the node graph. Then it claws, bites, zaps or shoots: zombies slash, headcrabs leap,
  houndeyes blast, bullsquids spit, vortigaunts zap, soldiers fire bursts, alien grunts send
  hornets.
- **Turrets.** Turrets deploy and fire, and fold away again once the player has gone.
- **Barnacles.** A barnacle pulls the player up its tongue and chews until one of them dies.
- **Hurt and death.** Hurt monsters flinch and cry out. At no health they play a death animation and
  stay as a corpse; a big enough blast bursts them.
- **Spawn flags.** Prisoner, Wait Till Seen, Wait For Script, Gag and Fade Corpse work as in the
  game.
- **On the floor.** Monsters stand on the floor in the Scene view and in Play, wherever the map put
  them, whether a little above it or partly in it. The importer settles them as the game does when
  they spawn: lifted a unit, then dropped onto the world or a solid brush. In Play they step up and
  down stairs and fall off edges, and they fall when their floor goes from under them (a panel that
  breaks, a lift that moves away). Turrets, barnacles, fliers and swimmers stay where the map put
  them.
- **Scientists and guards.** Scientists and guards say hello when the player comes close. E makes
  them follow ("Follow me"), and E again makes them wait. They use the map's `UseSentence` and
  `UnUseSentence` where it has them.
  - Before the disaster (spawnflag 256) they're too busy to follow.
  - A following scientist patches up a badly hurt player.
  - Guards shoot hostile monsters. Shoot a guard once and he warns the player; shoot him again and
    he turns on them.
- **Map logic.** `TriggerCondition` fires `TriggerTarget` when the monster:
  - sees the player;
  - is hurt;
  - drops to half health;
  - dies;
  - hears the player.

  A monster that walks into a trigger with the Monsters flag sets it off, opens doors without a
  name, and is hurt by trigger_hurt.

### In the map

- **Buttons and doors.** Buttons and doors with `health` open when shot rather than used, as in the
  game. Locked ones say so, play their locked sound, and speak their `locked_sentence` ("Access
  denied"); unlocked ones speak their `unlocked_sentence`.
- **Breakables.** Breakables take damage until their `health` runs out, with a hit sound for their
  material. With *Instant Crowbar* they break in one crowbar hit, and unbreakable glass never
  breaks. *Touch* breaks one that's run into, *Pressure* one that's stood on.
  `explodemagnitude` makes it explode, and `spawnobject` leaves an item.
- **Pushable crates** move when walked into, or when dragged with E held; *Breakable* ones break.
- **Ladders.** Walk into a func_ladder to grab it. Forward climbs toward where you look, at 200
  units a second (a third of that crouched): looking up climbs faster, and looking 45 degrees down
  stops you, as in the game. Strafe moves across the ladder, back at its foot steps off, and jump
  pushes you off it.
- **Trains.** A func_train starts at its first path_corner, as in the game, so the importer puts it
  there. Maps often build a train somewhere else: c1a1's falling lift is built at the bottom of its
  shaft, while its scientists stand at the top. The train leaves each corner at that corner's speed.
- **Mounted guns.** func_tank, func_tanklaser, func_tankrocket and func_tankmortar are mounted guns.
  - **Controlled by the player:** stand in the gun's func_tankcontrols and press E. The gun aims
    where the player looks and the fire button fires it. E again, or walking away, lets go.
  - **On its own:** an *Active* gun with *Target player* turns on the player itself.
- **Other entities:** monster_tripmine beams go off when anything crosses them or when shot.
  trigger_hurt deals its `dmg` per second, to monsters too, and negative damage heals. func_friction
  makes the floor slippery.

### Bunny-hopping

Landing with jump pressed takes no ground friction, so speed carries from hop to hop. Strafing in the
air while turning toward the strafe gains speed. This is Half-Life's air acceleration, with its
30-unit wish-speed cap.

- **Re-pressing jump:** as in the game, re-press jump for each hop. The mouse wheel jumps on every
  notch, which is the classic way to do it.
- **Auto Bunnyhop:** hop by holding Space.
- **Auto Strafe:** a beginner's aid. A strafe key alone pushes at the speed-optimal angle, so you don't
  have to turn the mouse in step.
- **Jump Buffer:** a press slightly before landing still counts.
- **Bhop Speed Cap:** set it to 1.7 for Half-Life multiplayer's limit.

Like the game, the gain depends on frame rate: turn at the rate your velocity swings.

### Settings (Inspector, BspPlayer)

| Setting | Default |
| --- | --- |
| Run Speed | 320 |
| Walk Speed | 150 |
| Hold Shift To Run | off |
| Jump Speed | 268 |
| Auto Bunnyhop | off |
| Wheel Jumps | on |
| Jump Buffer | 0.08 s |
| Bhop Speed Cap | 0 |
| Auto Strafe | off |
| Fall Damage | on |
| Mouse Sensitivity | 0.15 |
| Invert Mouse | off |
| Lock Cursor | on |
| View Bob | on |
| Third Person | off |
| Third Person Distance | 96 |
| Use Distance | 64 |
| Show Speedometer | on |

An imported map's scene holds:
- the HUD elements (`HL_Prompt`, `HL_Health`, `HL_Speed`, `HL_Ammo`);
- the view models;
- the "BSP Projectiles" models;
- the blood, impact and explosion emitters.

To get all of these in a scene imported earlier, import the map again. Without them, weapons still
fire but don't show, and the ammo appears after the health.

Scripts can drive the player as well as the keys, for a cutscene, a test or an AI:

- `Drive(move, look, seconds)`
- `Jump()`
- `HoldJump(on)`
- `UseOnce()`
- `HoldUse(on)`
- `Fire(primary)`
- `HoldFire(primary, on)`
- `ReloadWeapon()`
- `LookAt(point)`
- `ScriptCrouch`
- `SetThirdPerson(on)`
- `Respawn()`
- `Teleport(...)`
- `SetOption(name, value)`
- `Weapons.Give(class)`
- `Weapons.Select(class)`
- `Pickup(class, null)`
- `TakeDamage(...)`
- `Heal(amount)`

## Interact: debugging the map's logic

Select a trigger, button, door, multi_manager, relay, scripted sequence, sentence, sound, switchable
light, monstermaker or monster. The **Bsp Entity** section of the Inspector shows an **Interact**
button, and only where setting the entity off actually does something.

On a monster, Interact does what the map has it do:
- it starts the scripted sequence that directs it, and the list shows that sequence's chain;
- failing that, it fires the monster's `TriggerTarget`;
- a scientist or guard follows or stops;
- a hostile monster wakes and comes for the player. Under the button, *What happens, in
order* lists everything it will fire, at the map's own delays: multi_manager timings, `delay` keys,
and "after" for what a scripted sequence fires when its animation ends.

When you click **Interact**:

- In Play mode, the entity goes off as the player would set it off: a trigger is walked into, a button
  is pressed, and anything else is used.
- From Edit mode, Play starts first.

Each step in the list turns green, with the time it actually happened, as the game reports it. The
Console logs every firing in order (`[BSP] +0.50s multi_manager 'entrymm' fires func_door 'doors'`), and
the Scene and Game views draw a pulse along each connection as it fires.

## Commands from the editor and the AI bridge

The running game takes commands through `HostCommands` (AI bridge: `play.command {"text": ...}`):

| Command | What it does |
| --- | --- |
| `bsp.interact <entity number or name>` | The Inspector's Interact |
| `bsp.fire <name>` | Fires every entity with that targetname |
| `bsp.player.move <forward> <side> <seconds>` | Moves the player |
| `bsp.player.look <yaw/s> <pitch/s> <seconds>` | Turns the player |
| `bsp.player.jump` | Jumps |
| `bsp.player.jumphold on\|off` | Holds jump |
| `bsp.player.use` | Presses E once |
| `bsp.player.usehold on\|off` | Holds E |
| `bsp.player.set <setting> <value>` | Changes a setting, e.g. `autoBunnyhop 1`; also `god`, `notarget`, `longjump`, `health`, `armor` |
| `bsp.player.give <class> [count]` | Gives a weapon, ammo or item; `all` gives every weapon and full ammo |
| `bsp.player.weapon <class\|slot\|next\|prev\|last>` | Changes weapon |
| `bsp.player.fire [primary\|secondary]` | Clicks a fire button |
| `bsp.player.firehold primary\|secondary on\|off` | Holds a fire button |
| `bsp.player.reload` | Presses R |
| `bsp.player.lookat <x y z \| entity>` | Turns the view to a point or an entity |
| `bsp.player.goto <entity>` | Puts the player in a volume, or beside a thing |
| `bsp.npc.list [radius]` | Logs the monsters (near the player): health, state, enemy |
| `bsp.npc.hurt <entity> <amount>` | Hurts a monster |
| `bsp.npc.floor` | Logs every monster that isn't standing on the floor, and by how much |
| `bsp.player.push <vx> <vy> <vz>` | Adds velocity |
| `bsp.probe x y z` | Logs the floor below a point, and the longest level run from it |
| `bsp.player.crouch on\|off` | Crouches or stands |
| `bsp.player.view first\|third` | Switches the view |
| `bsp.player.respawn` | Back to the map's start |
| `bsp.player.teleport x y z [yaw]` | Moves the player to a point |
| `bsp.player.where` | Logs where the player is |
| `bsp.changelevel <map> <landmark>` | Changes level |

The bridge also has these commands: `halflife.status`, `halflife.import`, `halflife.entities`,
`halflife.interact` (`go`, `select`), `halflife.extract`, `halflife.sound` and `halflife.loader`.

## Extracted clips

*Extract clip* writes `Assets/HalfLife/Clips/<model>/<sequence>.anim`. This is an Elintria
AnimationClip whose curves are of type `Bone`: `localPosition`, `localRotation` and `localScale` for
each bone. Studio events become `OnStudioEvent` events with the event number and its options.

To play the clip with an Animator, use `<path>.anim#<sequence>` as the state's motion. This works on
the model it came from or on any model with the same bone names.

## Known limits

- Switchable light styles turn their lights on and off, but the baked lightmaps do not change.
- A built game draws studio models without their textures.
- The runtime reads the `.bsp` for collision, so the map file has to stay in the project.
- Monsters fight alone: no squads, cover or grenade throwing. Big scripted ones (the gargantua,
  Gonarch, the apache) only stand and fight.
- The crossbow's and magnum's zoom aren't there.
- The view models are lit as the spot where the player starts.
- Drops show as a weapon box.
- Thrown snarks and placed tripmines can't be shot (mines the map places can).
