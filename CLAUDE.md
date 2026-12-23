# CLAUDE.md — City Block Demo

## What this is
A first step towards an open-world, third-person action-adventure game (in the spirit of GTA, Watch Dogs and Hitman). The current goal is deliberately tiny: a character walking up and down a simple city street with keyboard + mouse **and an Xbox 360 controller**. No weapons, missions or other features yet.

- Engine: **Unity 6 LTS**, **URP** (Universal 3D template). Scripts are C#.
- Character, animations, follow camera and input bindings come from Unity's free **Starter Assets – Third Person** package (Unity's new Input System, plus Cinemachine).
- The owner is new to Unity and game development. Explain Unity-editor steps click by click, and keep the answer in chat short.

## Machines and workflow
- The owner works on **two Windows machines** (a desktop PC and a laptop) and syncs them through GitHub: `alexbaillie/city-block-demo`, branch `main`, no pull requests.
- Each machine has its own clone, and **that clone is the Unity project folder** (it contains `Assets/`, `Packages/`, `ProjectSettings/`).
- Before switching machines: commit and push. After switching: `git pull` *before* opening Unity.
- Don't put the project in a OneDrive-synced folder (Windows often syncs `Documents` and `Desktop`). Use something like `C:\UnityProjects\city-block-demo`.
- `Library/`, `Temp/`, `Logs/` and `UserSettings/` are machine-local and git-ignored; Unity rebuilds them. Always commit `.meta` files.

## Repo layout
- `Assets/CityDemo/Editor/CityBlockBuilder.cs`: the **City Demo** editor menu. *Build Demo Scene (one click)* creates a new scene, builds the city block from primitives (roads, sidewalks, buildings, lights, trees, parked cars, invisible boundary walls), adds the Starter Assets player and camera at `PlayerSpawn`, and saves `Assets/Scenes/CityBlock.unity`. Materials are saved in `Assets/CityDemo/Materials/`.
- `Assets/CityDemo/Scripts/GamepadStatusHUD.cs`: the F1 help panel with live controller and stick readout.
- `Assets/CityDemo/Scripts/PlayerSafetyNet.cs`: respawns the player when they fall or press R / Back.
- `Assets/CityDemo/Editor/CityDemoAutomation.cs`: batch-mode steps for the setup script (install packages, switch to URP, convert Starter Assets materials to URP/Lit, build and check the scene, open and press Play). Prints `[CityDemo] PASS/FAIL` lines.
- `Assets/CityDemo/Tests/`: play-mode smoke test (player stands, walks, respawns). Run from Window > General > Test Runner, or `-runTests -testPlatform PlayMode -assemblyNames CityDemo.Tests`.
- `tools/setup-windows.ps1`: one-shot Windows setup (winget installs, Unity 6 LTS via Hub CLI, project creation, repo merge, packages, URP, Starter Assets pause, build, test, Play, controller check, commit and push). Pauses for Unity sign-in and the Asset Store import. Logs in `C:\UnityProjects\CityBlockDemo-setup-logs`.
- `SETUP_GUIDE.md`: the owner-facing, step-by-step setup guide. Keep it in sync when setup changes.

## Status (keep this updated)
- [x] Scripts written and compile-checked against Unity reference assemblies, but **not yet run inside the Unity editor**.
- [x] `tools/setup-windows.ps1`, `CityDemoAutomation.cs` and the play-mode test written; PowerShell parse-checked and C# compile-checked (against 2021-era reference assemblies), **not yet run on Windows**.
- [ ] Git, Unity Hub and Unity 6 LTS installed on the desktop PC
- [ ] Unity project created and this repo merged into it (SETUP_GUIDE Part 4), first full commit pushed
- [ ] Starter Assets imported, *Build Demo Scene* run, walked around in Play mode
- [ ] Xbox 360 controller verified in Play mode (wired)
- [ ] Laptop: clone and open the pushed project
- Next ideas: Mixamo character swap, pedestrians and traffic, entering vehicles, a bigger map.

## Setup notes for a local Claude session on Windows
- You can install with winget: `winget install --id Git.Git -e` and `winget install --id Unity.UnityHub -e`. Ask before installing anything.
- Installing the Unity editor itself, signing in with a Unity ID, activating the Personal license and importing Starter Assets (Asset Store → *Add to My Assets* → Package Manager → *My Assets*) all need the owner in the GUI. Walk them through those steps.
- Once the project has been created and pushed from one machine, the other machine only needs Git, Unity Hub and the **same** Unity editor version (see `ProjectSettings/ProjectVersion.txt`). Starter Assets come down with `git pull`.
- To see compile errors without asking for screenshots, read `%LOCALAPPDATA%\Unity\Editor\Editor.log`.
- To compile-check from the command line (with Unity closed): `"<Unity.exe path>" -batchmode -quit -projectPath . -logFile -`, then look for `error CS` in the output.
