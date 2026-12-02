# PuzzleKit — Team Guide

PuzzleKit is a set of drop-in puzzles for Asylum Zero, all in `Assets/PuzzleKit`. It doesn't change any
existing scripts, prefabs or scenes. Everything is in its own folder, and its code uses the `PuzzleKit` namespace.

---

## 1. What to push (GitHub Desktop)

Push the **whole `Assets/PuzzleKit` folder** plus `Assets/PuzzleKit.meta`. Don't push only some of it: the
puzzles share scripts, models, textures and sounds, and the menus need every script to compile.

**Tick in the Changes list:**
- `Assets/PuzzleKit.meta`
- everything under `Assets/PuzzleKit/`, including every `.meta` file:
  - `Runtime/`: puzzle scripts (needed in the game)
  - `Editor/`: menu tools and import settings (needed to compile and build)
  - `Prefabs/`: **the puzzles your teammates drag into their scenes** (see step 2)
  - `Models/`, `Textures/`, `Resources/PuzzleKitSounds/`, `Resources/PuzzleKitIcons/`
  - `Generated/Materials/`: the materials the prefabs use
  - `Scenes/PuzzleKit_TestRoom.unity`: optional, a ready-made room to try every puzzle
  - `README.md`, `TEAM_GUIDE.md`

**Leave unticked:**
- `Assets/Scenes/SampleScene.unity`, and anyone else's scene or prefab you only opened
- `Assets/PuzzleKit/Scenes/AsylumZero_PuzzleWing.unity` and `PuzzleKit_DemoScene.unity`, unless the team wants them
- `ProjectSettings/` and `Packages/`. PuzzleKit doesn't need any changes there.
- Any stray `PuzzleKit` copy inside another folder (`Scenes/`, `Resources/`, `TextMesh Pro/`). There must be exactly one copy.

Then **Fetch → Pull** (if needed) **→ Commit to main → Push origin**, as in the team README.

---

## 2. Make the prefabs (once, before pushing)

1. Open `Assets/PuzzleKit/Scenes/PuzzleKit_TestRoom.unity`, or build it with **PuzzleKit → Build Puzzle Test Room**.
2. Click **PuzzleKit → Export Test Room Puzzles As Prefabs**.
3. The prefabs appear in `Assets/PuzzleKit/Prefabs/`. Push them with the rest of the folder.

---

## 3. How teammates add a puzzle anywhere in the game

1. Drag a prefab from `Assets/PuzzleKit/Prefabs/` into **their own scene**, and move it where they want it.
2. Select the part with the puzzle script (it ends in *Puzzle*, or *Key Lock*). Find **On Solved** and click **+**.
3. Drag in what the puzzle should open, and pick the function:
   - the game's door → `Door.Unlock`
   - the game's sliding door → `SlidingDoor.Open`
   - a PuzzleKit door, cabinet or safe → `HingeOpener.Open`
   - show something (a key, a message on a wall) → `GameObject.SetActive` (tick the box)
   - lights coming on → `PowerGroup.PowerOn`
4. Press Play. The game's player can use it straight away with E: prompts, the white arrow, the inventory,
   HintToast messages and the Files tab all work.

**Items:** item prefabs go into the game's inventory under their **Display Name**. A lock or slot accepts an
item if its *Required Item Id* / *Correct Item Id* matches the item's id **or** its display name (any case). So a
PuzzleKit lock can ask for a game item like `Breaker Box Key`, and the game's locks accept PuzzleKit items with the same name.

**Links between puzzles:** these are cleared in the prefabs (for example, *levers solved → show the keypad
code*), because they pointed at objects in the test room. Hook them up again in your scene with step 3.

---

## 4. The prefabs

| Prefab | What it is | Settings to change |
|---|---|---|
| `FuseBox_Puzzle` | Green fuse box with a door. Put both fuses in to solve it. | Correct Item Id on each socket (`fuse`) |
| `Item_Fuse` | A fuse to pick up. Place two of them. | Display Name |
| `Keypad_Puzzle` | Wall keypad. Opens the big on-screen keypad. | Code (`0451`), Start Powered |
| `LeverSequence_Puzzle` | Three wall levers plus scratched numbers. Pull them in order; a wrong pull resets them. The child `Text_0451` is the code it reveals. | Correct Order (`2,0,1`) |
| `RelicShelf_Puzzle` | Shelf with three pedestals: RED · GOLD · RUST. | Correct Item Id per pedestal |
| `Item_RedGem`, `Item_GoldenIdol`, `Item_RustyCanister` | The three relics. | |
| `Safe_KeyLock_Puzzle` | Safe with a keyhole. Use the key and it swings open; there's a note inside. | Required Item Id (`safe_key`) |
| `Item_SafeKey` | The safe key. Hidden until the shelf is solved in the test room. | |
| `StoneTiles_Puzzle` | 2×2 stone tiles with arrows. Turn them to match the painting. The child `Text_3_9_1_7` is the code it reveals. | Target States (`1,3,0,2`), Start State |
| `StoneTiles_PaintingClue` | The painting with the answer arrows. | |
| `NumberLock_Puzzle` | 4-wheel number lock. Opens the big on-screen lock. | Code (`3917`) |
| `LockedCabinet` | Wall cabinet. Locked until something calls `HingeOpener.Open` on its door. | Locked Message |
| `LockedExitDoor` | Door and frame. Locked until something calls `HingeOpener.Open`. | Locked Message |
| `Desk_WithDrawer` | Desk with a sliding drawer (a fuse is inside). | |
| `Note_Readable` | A readable note. Opens the game's reading screen and goes in Files. | Title, Body (`*stars*` = yellow, `---` = new page) |

---

## 5. Puzzles from the Asylum Zero PDF in the test room

The test room covers the PDF's puzzle mechanics in a single room. Here's which PDF step each one comes from:

| Test room puzzle | How it plays | From the PDF |
|---|---|---|
| **Maintenance log** | A note says where the two fuses are. | Step 2: the guard's logbook pointing to what the breaker needs |
| **Fuse box** | Find two fuses (desk drawer and bookshelf) and put them in. The lights flicker on and the keypad wakes up. | Step 19: the breaker box needs a fuse. Step 12: doors and devices are dead without power |
| **Lever sequence** | The order is scratched above the levers (I · II · III). A wrong pull resets them all. Solving it reveals the keypad code. | Steps 17 and 19: the switch order scratched into the seclusion padding, then flipping the breaker switches in order |
| **Keypad (0451)** | Needs power first. It opens on screen, and the right code unlocks the wall cabinet (Golden Idol inside). | Step 4: a code-locked locker |
| **Relic shelf** | Three pedestals, filled in the order RED · GOLD · RUST. The safe key drops onto the desk. | Step 14: the specimen jars, shelved oldest to newest on a 3-slot shelf |
| **Safe** | Use the key. Inside is a note pointing to the painting. | Step 14: the head researcher's safe |
| **Stone tiles + painting** | Turn four tiles to match the painting's arrows, and the lock's numbers appear on the wall. | Step 18: a code you can only read from the right place. Here the clue is a painting; the exact balcony floor code is in the Asylum wing |
| **Number lock (3917)** | Four wheels, on screen. Opens the exit door. | Step 18: the balcony lockbox. Step 4: the locker's number lock |
| **Exit** | Walk out through the opened door to a "You escaped" note. | Steps 21–22: escaping through the gates |

**Answers for testing:** log → fuses → pull the levers in the order of their scratched numbers (I, then II, then III) → keypad **0451** → shelf
**RED, GOLD, RUST** → key → safe → tiles to match the painting → number lock **3917** → exit.

**Not in the test room** (these are in **PuzzleKit → Build Asylum Zero Puzzle Wing**, or the game already has its own version):
- **Intercom** (step 1). The game has its own: `Intercom`.
- **Mixing the solvent** (step 7). The game has its own: `ItemCombos`.
- **Yellow growth** (step 8). The game has its own: `YellowGrowth`.
- **Morgue drawers** (step 9).
- **Steam valve** (step 10). The game has its own: `SteamValve`.
- **Keycard door** (step 11). The game has its own: `KeycardReader`.
- **3-of-4 power panel** (step 12).
- **Containment fuse** (step 15).
- **Nurse call buttons** (step 16).
- **Balcony floor code** (step 18).
- **Reroute lever, Gate A timer and Gate B ending** (steps 20–22).

---

## 6. What each file does

Every script starts with a one-line comment saying what it does, and whether the test room uses it.

| Folder | Contents |
|---|---|
| `Runtime/` | The puzzle scripts. Core: `Interactable` (base for everything usable, and part of the game's interaction), `PuzzleBase` (solved/failed, events, sounds), `PuzzleBridge` (connects to the game's Inventory, HintToast, DocumentView and player freezing). Then the items/slots/locks/doors, the puzzles, the on-screen panels (`*ScreenUI`), lighting (`LightFlicker`, `LampSway`, `PowerGroup`) and the arrow helpers (`ArrowFocus`, `InteractAssist`, `InteractArrowOnLook`). `PlayerInteractor`, `PuzzleKitDemoPlayer`, `PlayerFlashlight` and `InteractionIconUI` are only for PuzzleKit's own test player; the game doesn't use them. |
| `Editor/` | The **PuzzleKit** menu: scene builders, the prefab exporter, the interact-arrow tools, lighting tools, and import settings that only affect PuzzleKit's own files. |
| `Prefabs/` | Drag-in puzzles (made in step 2). |
| `Models/` | Low-poly PS1-style OBJ models (safe, keypad, levers, fuse box, relics, furniture…). |
| `Textures/` | 128 px tileable PS1 textures (herringbone wood, tiles, metal, wallpaper…). |
| `Resources/PuzzleKitSounds/` | Default sound effects. Puzzles use these when no sound is set. |
| `Resources/PuzzleKitIcons/` | PuzzleKit's own icons (only used by its test player). |
| `Generated/` | Materials (and meshes) the builders created. The prefabs use them, so push them. |
| `Scenes/` | Test scenes made by the builders. |
