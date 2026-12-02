# PuzzleKit — icons, puzzles, PS1 textures and models

> **Teammates: start with `TEAM_GUIDE.md`.** It covers what to push, how to drop a puzzle into your scene, and which PDF puzzles are in the test room.

## v5 — made for Asylum Zero (paleforge-dev)
Copy the `PuzzleKit` folder to `Assets/PuzzleKit` and commit it with its `.meta` files.
PuzzleKit doesn't edit any of the team's scripts, prefabs or scenes: everything stays inside its own folder,
and its code lives in the `PuzzleKit` namespace, so it doesn't clash with the game's `Interactable`,
`PlayerFlashlight` and so on.

### How it fits the game
- **Interaction:** every PuzzleKit object *is* one of the game's `Interactable`s, so the game's
  `PlayerInteract` finds it, shows its prompt in `PlayerUI`, and uses it with your Interact key (E / gamepad West).
  On Play, its colliders move to the **Interactable** layer the interact ray checks.
- **Items:** PuzzleKit items go into the game's **Inventory** (Tab) under their display name, with their own look and icon.
- **Using items:** locks and slots work like the game's doors. Press E and the inventory opens with only the
  items that fit usable.
- **Item names:** the Asylum wing uses the game's names (*Industrial Cleaner, Compound Y, Solvent, Valve Handle,
  Breaker Box Key, Lab Keycard*). A Solvent made with the game's `ItemCombos` works on PuzzleKit's growth too,
  and PuzzleKit items work in the game's own locks.
- **Messages and notes:** messages use the game's `HintToast`. Notes open in the game's `DocumentView` and are
  saved in the inventory's **Files** tab (*stars* make yellow words, and `---` starts a new page).
- **Floating arrow:** the game's white `InteractArrow` (the icon in the second screenshot) floats over PuzzleKit
  items, notes, call buttons and panels. It hides when something blocks your view.
- **On-screen panels** (keypad, number lock, power panel):
  - They use the game's font.
  - They freeze the player the same way `GameMenu` does (InputManager off, PlayerInteract off, so Tab can't open the inventory over them).
  - They don't pause time, so the Inventory's "stuck pause" safety net never closes them.
- **Lighting:** new PuzzleKit scenes use the team's `Settings/SampleSceneProfile` post-processing.
  **Improve Lighting In Open Scene** won't add a second volume or a second flashlight to the game's player.

### Easier to grab and use (v8)
- **E uses what the arrow points at.** If the game's centre-of-screen ray just misses a small object, E still
  uses whatever the arrow is on, and its prompt shows. When the game's ray does hit something, the game
  handles it as usual. This is done by **InteractAssist**, which starts by itself when the game's player is in the scene.
- **Bigger hit boxes:** small pieces (keys, fuses, jars, notes, keypad keys) get an invisible hit box at least
  22 cm across. Change it with **Min Grab Size** on any piece.
- **Nothing unusable gets in the way:** pieces you can't use right now (an opened safe door, a solved lock,
  a drawer that's already open) step off the Interactable layer, so they never block what's behind them.
  Physics is unchanged.
- **Aiming:** you need to face things within about 37° to get the arrow. Change `ArrowFocus.MinFacing` (0.8)
  to make that tighter or looser.

### Interact arrows on everything
- **PuzzleKit pieces:** every piece now shows the game's white arrow when you're near and looking at it. That
  covers items, notes, doors, drawers, levers, slots, locks, keypads, number locks, valves, call buttons and panels.
  - Only the thing you're looking at shows its arrow, so it always points at what E will use.
  - Parts of one device share an arrow: one for the whole keypad, one for the whole number lock.
  - The arrow sits just above the object, but never above head height.
  - Arrows hide behind walls and closed doors.
  - To turn one off, set **Arrow Mode** to **Never** on that piece.
- **The game's own objects:** use **PuzzleKit → Interact Arrows → Add To Every Interactable In Open Scene**.
  It adds **InteractArrowOnLook** to every usable object that doesn't already show an arrow (like the plain
  `Keypad`). It skips doors, pickups, the intercom, the fuse box, the steam valve, the growth, keycard readers
  and elevator buttons, which have their own. **Add To Selected** does just the selected objects. Ctrl+Z undoes it.
- **Interact Arrows → Show Only The One You're Looking At** is ticked by default. Untick it to show every nearby arrow.

### Building
- **PuzzleKit → Build …** (Demo Scene, Puzzle Test Room, Asylum Zero Puzzle Wing) makes a new scene with the
  game's real **Player.prefab**: health, inventory, weapons, PS1 HUD and all. The Flash Light pickup is placed
  in it (in the Asylum wing it's in your locker).
- **PuzzleKit → Add Asylum Zero Puzzle Wing To Open Scene** (or **Add Puzzle Test Room To Open Scene**) builds
  the area inside the scene you have open, 400 m (or 300 m) from the origin.
  - Use it on **your own copy of SampleScene**, as the team README asks.
  - It doesn't change your lighting, fog, player or post-processing; everything is grouped under one object you can move or delete.
  - **PuzzleKit → Move Player To Puzzle Wing** jumps your player there. Ctrl+Z moves them back.

### Overlap with the game's own scripts
The game already has polished, close-up versions of some Asylum Zero steps. For the main game, keep using those:

| Step | Game script (use this in SampleScene) | PuzzleKit equivalent (for quick tests) |
|---|---|---|
| 1 Intercom | `Intercom` + `SlidingDoor` | Interactable + HingeOpener |
| 7 Solvent | `ItemCombos` (combine in the inventory) | MixingStation |
| 8 Growth | `YellowGrowth` | KeyLock + Dissolver |
| 10 Steam valve | `SteamValve` | SteamHazard + KeyLock + ValveSpin |
| 11 Lab door | `KeycardReader` / `Door` + `DoorLock` | KeyLock on a HingeOpener |
| 19 Breaker box | `FuseBox` | KeyLock + ItemSlot + LeverSequencePuzzle |

PuzzleKit adds the puzzles the game doesn't have yet:
- the locker number lock (3179)
- the morgue drawers (and the body that grabs you)
- the lab power panel
- the specimen jars on the shelf
- the containment fuse
- the nurse call buttons
- the balcony floor code and lockbox
- the reroute lever and Gate A's countdown
- Gate B's ending
- keypads, levers and rotating tiles you can reuse anywhere



Drag the whole `PuzzleKit` folder into `Assets/`. Its import settings only change files inside
PuzzleKit, so your other assets and your teammates' work stay as they are.

## v4 — Asylum Zero puzzle wing, better lighting, on-screen keypad and number lock

### PuzzleKit → Build Asylum Zero Puzzle Wing
This builds `Scenes/AsylumZero_PuzzleWing.unity`: every puzzle from the Asylum Zero demo route, in order,
along one long hall. Enemies and the boss are left out; notes mark where they go.

| Step | Where | Puzzle |
|---|---|---|
| 1 | Your cell | Answer the intercom and your door opens. Your ID card says staff no. 3179. |
| 2 | Guard station | The logbook says the breaker box needs a key, a fuse and the switch order. The Staff Key ring is here. |
| 3 | Orange doors | The Staff Key ring opens Lockers and Laundry. Keys go on your key ring permanently. |
| 4 | Lockers | Your locker has a 4-number lock: **3179**. Inside are the flashlight (press F) and your research journal. |
| 5–6 | Laundry, Nurse's office | Pick up the Industrial Cleaner and Compound Y. |
| 7 | Treatment room | Mixing station: put both ingredients in, then press MIX to make the Solvent. |
| 8 | Hall | Use the Solvent on the yellow growth to dissolve it. |
| 9 | Shock therapy, then Morgue | Clue chain: the treatment log says Patient 31 went to the morgue, and the intake board lists him in drawer **C-2**, which holds the crank. A wrong drawer grabs you (mash E). |
| 10 | Pipe corridor | Fit the crank on the valve to stop the steam. The Lab Keycard is inside (the boss fight goes here). |
| 11 | Lab door | The keycard opens the steel door. |
| 12 | Generator | **Power panel** (on screen): only 3 of 4 circuits can run. Containment is interlocked. Turning the freezer off powers both door sets and unseals storage. |
| 13 | Pathology | Supervisor Card. |
| 14 | Office + Specimen storage | Find E.V.'s three jars among the decoys and shelve them oldest to newest. The safe opens and gives you the Containment Override Key. |
| 15 | Observation | The override key opens the controller. Pulling the main fuse sets off alarms and unlocks the emergency exit. |
| 16 | Seclusion, Dayroom, Balcony, Hall | **Nurse call buttons**: all four lamps must be lit at the same time (30 s each). The key board opens and gives you the Breaker Box Key. |
| 17 | Seclusion | The switch order **3 1 4 2** is scratched into the padding. |
| 18 | Dayroom balcony | Floor scuffs read **582** only from the balcony rail, using a real perspective projection. That opens the lockbox, which holds the Electrical Room Key. |
| 19 | Nurses' station | **Breaker box**: key, then the lab fuse, then the switches in order. The gate panel reads INSUFFICIENT POWER. |
| 20 | Electrical room | The reroute lever kills the lights, opens the cell doors and opens Gate A. |
| 21–22 | Gates | Gate A stays open for 90 s with an on-screen countdown (its panel can reopen it). Run through Gate B: it slams behind you and the screen fades to black. |

### On-screen keypad, number lock and power panel
Using a keypad, number lock or power panel now opens a large version on screen, with the cursor freed.
- **Keypad:** click the keys, or type 0–9. Enter submits, Backspace clears, and Esc or right-click closes.
- **Number lock:** click + / −, or use Left/Right to pick a wheel and Up/Down to turn it. You can also type a number. The 3D wheels turn along with it.
- Untick `useScreenUI` on a KeypadPuzzle or ComboLockPuzzle to go back to clicking the parts in the world.

### Lighting
- Every builder now uses **trilight ambient**, fog, **soft shadows**, spotlights for key areas, and flickering bulbs (**LightFlicker**, with buzz sounds and blackouts).
- A swaying ceiling lamp (**LampSway**) and a **flashlight** on F (**PlayerFlashlight**).
- If URP is installed, a post-processing volume is added: bloom, vignette, film grain, colour grading and slight chromatic aberration.
- **PuzzleKit → Improve Lighting In Open Scene** applies the same treatment to any scene.
- **URP tips** (in your URP Asset):
  - Set Rendering Path to **Forward+** so many lights work together.
  - Enable **Additional Lights → Cast Shadows**.
  - Raise the shadow atlas to 2048 or more.
  - Check that **Post Processing** is ticked on the renderer.

## v3 — Puzzle Test Room (one click)
Use **PuzzleKit → Build Puzzle Test Room**. It saves `PuzzleKit/Scenes/PuzzleKit_TestRoom.unity`,
a bigger room styled like your PuzzleTest scene (herringbone walls, tiled wainscot, desk with a
shelf above it). It has seven chained puzzles and ends at an exit door:

1. **Read the log** on the desk. It tells you where the two fuses are: the desk drawer and the bookshelf.
2. **Fuse box** (west wall): open it and insert both fuses. The lights flicker on and the keypad wakes up.
3. **Levers** (east wall): pull them in the scratched order. The keypad code appears on the wall.
4. **Keypad**: enter the code. The wall cabinet unlocks, with the Golden Idol inside.
5. **Relic shelf** (above the desk): place RED, GOLD and RUST in that order. The safe key drops onto the desk.
6. **Safe**: use the key. A note inside points you to the painting.
7. **Stone tiles** (south wall): turn each one to match the arrows on the painting. The lock numbers appear.
8. **Number lock** by the exit door: turn the wheels to the code. The door opens, so walk out.

New in v3:
- Default sound effects for every puzzle (`Resources/PuzzleKitSounds`)
- On-screen messages
- Readable notes (**InspectNote**)
- Number-wheel lock (**ComboLockPuzzle** + **ComboWheel**)
- Rotating tiles (**RotationPuzzle** + **RotateTile**)
- **PowerGroup**: lights flicker on and things power up
- Keypads that need power
- Fuse sockets that only accept fuses
- Locked doors that tell you why they won't open
- Drawers
- 7 new textures and 12 new models: desk with drawer, chair, bookshelf, fuse box, fuse, exit door,
  number lock, painting, stone tile, wall cabinet, crate, lamp, plus an improved safe (`safe_v2`)

## 0. Demo scene (one click)
After Unity finishes importing, use the top menu: **PuzzleKit → Build Demo Scene**. It builds
and saves `PuzzleKit/Scenes/PuzzleKit_Demo.unity`, a small escape room that uses every new
texture, model, icon and puzzle, all chained together:

1. **Levers** (east wall): pull them in the order scratched above them (I, II, III). This reveals the keypad code.
2. **Keypad** (west wall): enter the code. The wall cabinet opens, with the Golden Idol inside.
3. **Shelf** (north wall): place the RED gem, GOLD idol and RUST canister in that order. The safe key appears on the desk.
4. **Safe** (corner): use the key on the dial. The safe opens with a note inside.

Controls: WASD + mouse, **E** / left click to interact, **G** to drop, **Esc** to free the cursor.
Running the menu again rebuilds the scene from scratch.

**Your own scenes:** select objects and use **PuzzleKit → Retexture Selected → (texture)** to
put the new textures on them, tiled about once per metre. Ctrl+Z undoes it.

## 1. Fix the stretched icon (first screenshot)
The white streaks are a flat icon sitting in the world. When you get close or look at it from
the side, the camera sees it edge-on and it smears into lines. The fix is to draw the icon on
the screen instead, so it always looks like the second screenshot.

1. Turn off your old icon object or renderer.
2. Add **PlayerInteractor** to the player camera.
3. Add **Interactable** (or one of the puzzle components below) to anything you want to use.
   It needs a collider.
4. To keep your existing door or hinge scripts, drag them into the Interactable's **onInteract** event.

The yellow console warning ("prompt is empty… drag your prompt TextMeshPro text") goes away
with this too: PlayerInteractor makes its own prompt if you don't assign one.

Icons are 32px pixel art (shown at 2x) in `Resources/PuzzleKitIcons`: interact, inspect, key,
locked, use and pickup. The lock icon switches to the key icon when you're holding the right key.

## 2. Puzzles
| Component | Use |
|---|---|
| **ItemSlotPuzzle** + **ItemSlot** + **PuzzleItem** | Put relics on the shelf in the right order. Made for your 3-slot shelf. |
| **KeypadPuzzle** + **KeypadButton** | A code door or safe. Hide the code somewhere in the level. |
| **LeverSequencePuzzle** + **PuzzleLever** | Pull the levers in order. A wrong pull resets all of them. |
| **KeyLock** | Locked until the player uses the matching item on it. |
| **HingeOpener** | Opens doors, safe doors, drawers or panels by swinging or sliding. Call `Open()` from a puzzle's **onSolved**. |

Every puzzle has **onSolved** and **onFailed** events, optional sounds, and an optional
`statusLight` renderer that goes green when solved and flashes red on a wrong try.

Controls: **E** / left click to interact, **G** to drop what you're holding. Gamepad works too.

### Example: the shelf
- Put a `pedestal` on each of the 3 shelf spots and add **ItemSlot**. Set `correctItemId` to
  `gem`, `idol` or `canister`.
- Place the `item_*` models around the room. Give each one a **PuzzleItem** with a matching
  `itemId`, plus a BoxCollider and a Rigidbody.
- On an empty object, add **ItemSlotPuzzle**, assign the 3 slots, and set **onSolved** to
  `HingeOpener.Open` on the safe door.

### Example: the safe
In `safe.obj`, the body, door, dial and handle are separate meshes. Make an empty object at the
door's left edge (x = -0.25), put SafeDoor under it, and add **HingeOpener** to that empty object.
Then put **KeyLock** or a keypad on the dial, with its own collider, and wire **onSolved** to
`HingeOpener.Open`.

## 3. Textures (128px, tile seamlessly, PS1 colour crush + dither)
These are in `Textures/`: wood_herringbone (a darker, softer version of your wall),
floor_tile_dirty, concrete_wall, wallpaper_faded, wood_dark, metal_safe, metal_rust and
keypad_face. They import with point filtering and no mipmaps. To give your own textures the
same settings, put them in a folder named `PS1Textures`.

## 4. Models (low-poly OBJ, flat shaded)
`safe`, `key`, `lever` (the handle is separate so it can rotate), `keypad`, `pedestal`,
`item_gem`, `item_idol` and `item_canister`. The front of each model faces -Z, so rotate it to
face the player.
