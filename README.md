# Survival Horror Learning

> **Hey, quick favor before you dive in!** Please give this README a read before you start working or changing anything. It covers setup, how we use Git, and working in your own scene so nobody's work gets overwritten. It only takes a few minutes and will save us all some headaches. Thanks!

A first-person survival horror prototype built in Unity. You explore a level while a creature (the Enforcer) wanders, hunts you, knocks you down, and can smash through walls to reach you. Health works like classic Resident Evil: a hidden number shown only as FINE, CAUTION or DANGER.

## First-Time Setup

### 1. Install the tools

- **GitHub Desktop:** https://desktop.github.com/download/ (sign in with your GitHub account after installing)
- **Unity Hub:** https://unity.com/download, then install editor version **6000.3.19f1** from Unity Hub > Installs

### 2. Make sure Git LFS is set up

This project stores models, textures and other big files with Git LFS. GitHub Desktop already includes Git LFS, but it's worth checking once.

Open any terminal (Command Prompt, PowerShell, or Terminal on Mac) and run:

```
git lfs install
```

- If it prints `Git LFS initialized`, you're good.
- If it says `git` or `git-lfs` is not recognized, install Git from https://git-scm.com/downloads (it includes Git LFS), reopen the terminal, and run the command again.

You only need to do this once per computer.

### 3. Clone the project in GitHub Desktop

1. Open GitHub Desktop and go to **File > Clone repository**.
2. Pick **zane-adams/paleforge-dev** from the GitHub.com tab, or use the URL tab and paste `https://github.com/zane-adams/paleforge-dev.git`.
3. Choose where to save it on your computer (the Local path) and click **Clone**.

If you don't see the repo, ask Zane to add you as a collaborator.

### 4. Open it in Unity

1. Open Unity Hub and go to **Projects > Add > Add project from disk**.
2. Select the cloned folder (the one that contains `Assets`, `Packages` and `ProjectSettings`).
3. Open it with **6000.3.19f1**. If Unity Hub asks to install that version, let it.
4. The first open takes a few minutes while Unity rebuilds the `Library` folder. That's normal.
5. Open `Assets/Scenes/SampleScene.unity` and press Play to check everything works.
6. Before you change anything, make your own scene (see **Work in Your Own Scene** below).

### Missing models or errors after cloning?

If someone clones without LFS, their FBX and image files will be tiny text "pointer" files instead of real models, and Unity will show errors or missing meshes. To fix it, open a terminal in the project folder and run:

```
git lfs install
git lfs pull
```

Then reopen the project in Unity.

## Work in Your Own Scene (Important)

**Do not build or test in `SampleScene.unity` directly.** Unity scene files don't merge well, so if two people change the same scene, one person's work usually gets lost. Everyone should work in their own copy.

To make your own scene:

1. In Unity, open `Assets/Scenes/SampleScene.unity`.
2. Go to **File > Save As**.
3. Save it in `Assets/Scenes` with your name, for example `Bryan_Scene.unity`.
4. Check the Hierarchy window: the top item should now show your scene's name. You are now working in your copy, and `SampleScene` is untouched.

Tips:

- If you change the level layout, rebake the NavMesh in your scene so the creature can walk it. It saves into a folder named after your scene, so it won't affect anyone else.
- Prefabs are shared by every scene. Editing a prefab (like `Player.prefab`) changes it for everyone, so tell the team before you do.
- When something in your scene is ready to be part of the main game, talk to the team first. One person should update `SampleScene` at a time.

## Daily Git Workflow (GitHub Desktop)

Always start from the latest version of the project. Most Git problems come from working on an old copy.

### Before you start working: Pull

1. Save everything in Unity (Ctrl+S). Closing Unity before a big pull is even safer.
2. Open GitHub Desktop and check the top bar shows **paleforge-dev** as the Current repository and **main** as the Current branch.
3. Click **Fetch origin**. This checks GitHub for new changes.
4. If the button changes to **Pull origin**, click it to download your teammates' changes.
5. Open (or switch back to) Unity. It will reload the new files.

Do this every time you sit down to work, and again right before you commit.

### When you finish something: Commit

A commit is a saved snapshot of your changes on your computer.

1. Save everything in Unity (Ctrl+S).
2. In GitHub Desktop, the **Changes** tab on the left lists every file you changed.
3. Look through the list. Uncheck anything you didn't mean to change (especially `SampleScene.unity` or prefabs you only opened). Keep the `.meta` files that go with your new or moved files.
4. At the bottom left, type a short summary of what you did, like `Add flashlight pickup script`.
5. Click **Commit to main**.

### Share it: Push

Committing only saves it on your computer. Pushing uploads it to GitHub so the team gets it.

1. Click **Fetch origin** first. If it shows **Pull origin**, pull before pushing.
2. Click **Push origin** at the top.

If GitHub Desktop says your push was rejected, someone pushed before you. Pull first, then push again.

### If you get a merge conflict

GitHub Desktop will list the conflicted files. Don't guess, especially for scene or prefab files. Stop and message the team so you can decide together whose version to keep.

## Project Info

- **Unity version:** 6000.3.19f1 (Unity 6.3). Open the project with this exact version in Unity Hub.
- **Render pipeline:** URP (settings in `Assets/Settings`, the PC renderer is the main one).
- **Main scene:** `Assets/Scenes/SampleScene.unity` (don't edit it directly, use your own copy)
- **Key packages:** Input System, AI Navigation (NavMesh), TextMesh Pro, Cinemachine.

Don't commit `Library/`, `Temp/`, `Logs/`, `obj/` or `UserSettings/`. Unity rebuilds them and `.gitignore` already skips them. Always commit the `.meta` files that sit next to assets, or references break for everyone else.

## Controls

| Action | Keyboard / Mouse | Gamepad |
|---|---|---|
| Move | WASD | |
| Look | Mouse | |
| Jump | Space | |
| Crouch (toggle by default) | Ctrl | Right stick down |
| Interact | E | West button |
| Show health monitor | Tab (hold) | |
| Retry after death | Enter | |

Bindings live in `Assets/Input/PlayerInput.inputactions` (action map `OnFoot`).

## Folder Layout

```
Assets/
  Scenes/          SampleScene + its baked NavMesh data
  Scripts/
    Player/        Everything on the player object
    AI/            Creature behaviour
    Interactables/ Things the player can use (Keypad)
    Interactable.cs, InputManager.cs, BreakableWall.cs
  Editor/          Editor-only tools (animator builder)
  Input/           Input actions + auto-generated PlayerInput.cs
  Prefabs/         Player prefab
  Models/          Our own models (Enforcer, chair) and materials
  Animations/      Door open/close clips, creature animator controllers
  Imported/        Third-party asset packs (Monstr, Kevin Iglesias Giant, Unity tutorial files)
  Settings/        URP and post-processing settings
  TextMesh Pro/    TMP fonts and shaders (don't edit)
```

Rule of thumb: our own work goes in `Scripts`, `Models`, `Prefabs`, `Animations`. Store packs go in `Imported` and should be left untouched.

## How the Code Fits Together

```
            InputManager  (reads keys/mouse)
             |        |
       PlayerMotor  PlayerLook ---- camera effects
             |
  PlayerInteract --> Interactable (Keypad opens a door)

  CreatureAI --hit--> PlayerKnockdown + PlayerHealth
       |                               |
   BreakableWall              HealthHUD / PlayerDeath
```

Most systems talk through **C# events** on `PlayerHealth` (`Damaged`, `Died`, `Revived`, etc.), so scripts don't need to know about each other directly.

### Player (`Scripts/Player`)

| Script | What it does |
|---|---|
| `InputManager` | Creates the input actions and forwards them: movement to `PlayerMotor`, mouse to `PlayerLook`, jump and crouch buttons. Crouch can be toggle or hold. |
| `PlayerMotor` | Moves the `CharacterController`: walking, gravity, jumping, and smooth crouching. Won't let you stand up under a ceiling. |
| `PlayerLook` | Mouse look plus all the camera "feel": head bob, idle breathing, strafe tilt, landing dip, and a wobbly unsteady walk when in DANGER. |
| `PlayerInteract` | Casts a ray from the camera. If it hits an `Interactable`, shows its prompt and calls it when you press E. |
| `PlayerUI` | Displays the interaction prompt text (TextMesh Pro). |
| `PlayerHealth` | Hidden health value, FINE / CAUTION / DANGER states, damage, heal, revive. Fires events other scripts listen to. Right-click the component in Play mode to test damage/heal. |
| `PlayerKnockdown` | First-person knockdown when the creature hits you: fall, lie on the floor, get up. Three styles (hit from front, side, behind), all tuned with curves in the Inspector. Turns off player input while down. |
| `PlayerDeath` | On death: screen darkens, "YOU DIED", press Enter to respawn. Resets creatures and rebuilds broken walls. |
| `HealthHUD` | Builds a heart-monitor panel at runtime showing your condition. Appears while holding Tab or right after taking damage. |
| `EcgGraph` | Draws the animated heartbeat line used by `HealthHUD`. |

### Creature (`Scripts/AI/CreatureAI.cs`)

Uses a NavMeshAgent and a simple **state machine**:

- **Wander:** roams near its spawn point.
- **Chase:** sees you (vision cone + line of sight, or you're very close) and paths to you.
- **Attack:** in range, plays an attack animation. If the hit lands you get knocked down and take damage.
- **WaitForPlayer:** stares at you while you're down, then chases again.
- **Investigate / Search:** goes to your last known position or a noise (`HearNoise()`), then searches around.
- **SmashWall:** if a `BreakableWall` blocks a much shorter route to you, it breaks through.
- **InspectWall:** sometimes walks over to check behind a wall you're hiding near.

All numbers (speeds, ranges, damage, timings) are exposed in the Inspector.

### World

| Script | What it does |
|---|---|
| `Interactable` | Base class for anything usable. Has a `promptMessage`. Subclasses override `Interact()`. |
| `Keypad` | Example interactable: toggles a door's Animator `isOpen` bool. |
| `BreakableWall` | A wall or crate the creature can smash. Blocks the NavMesh until broken, then shatters into chunks. `Restore()` rebuilds it on respawn. |

### Editor Tool (`Editor/CreatureAnimatorBuilder.cs`)

Menu: **Tools > Creature > Build Locomotion Animator**. Drag in idle, walk and attack clips and it builds a creature Animator Controller with the right parameters (`MoveX`, `MoveZ`, `AnimSpeed`, `Attack`, `AttackIndex`). Attack order must match the `Attacks` list on `CreatureAI`.

## Common Tasks

- **Add a new usable object:** make a script that inherits `Interactable`, override `Interact()`, set `promptMessage`, and put the object on the layer the player's interact mask checks.
- **Add a breakable wall:** add `BreakableWall` to a wall with a collider. It sets up the NavMesh obstacle for you. Rebake the NavMesh if the level layout changed.
- **Change creature behaviour:** tweak values on the `CreatureAI` component first before touching code.
- **Deal damage from something new:** call `GetComponent<PlayerHealth>().TakeDamage(amount)` on the player.

## Team Conventions (starting point)

- Pull before you start and before you push. Always work on the latest version.
- Commit small and often, with clear messages.
- Work in your own scene, never directly in `SampleScene.unity`.
- Put new scripts in the matching `Scripts/` subfolder.
