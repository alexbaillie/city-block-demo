# City Block Demo

A first step towards an open-world action-adventure game in **Unity 6 (URP)**: a third-person character walking up and down a simple city street, with keyboard + mouse or an Xbox controller.

👉 **Start here: [SETUP_GUIDE.md](SETUP_GUIDE.md)**: step-by-step setup for Windows, from installing Unity to pressing Play.

## What's in this repo

| Path | What it does |
|---|---|
| `Assets/CityDemo/Editor/CityBlockBuilder.cs` | Adds a **City Demo** menu to the Unity editor. One click builds the city block (roads, sidewalks, buildings, street lights, trees, parked cars, invisible boundary walls), adds the Starter Assets player and camera, and saves the scene. |
| `Assets/CityDemo/Scripts/GamepadStatusHUD.cs` | On-screen help panel (F1) listing the controls and any connected controllers, with live stick values. |
| `Assets/CityDemo/Scripts/PlayerSafetyNet.cs` | Respawns the player at the start point if they fall out of the world, or when you press **R** / **Back**. |
| `Assets/CityDemo/Editor/CityDemoAutomation.cs`, `Assets/CityDemo/Tests/` | Automation steps and a play-mode test used by the setup script. |
| `tools/setup-windows.ps1` | One-shot Windows setup: installs, builds the scene, tests it and presses Play (see the guide). |
| `.gitignore`, `.gitattributes` | Keep Unity's generated folders out of git and handle line endings. |

The character, animations, camera and input bindings come from Unity's free **Starter Assets – Third Person** package (installed in step 5 of the guide).

## Map layout

```
                 N (+Z)
        ┌──────────┬────┬──────────┐
        │ buildings│    │buildings │
        │          │ M  │          │
        │          │ A  │          │
   ─────┴──────────┤ I  ├──────────┴─────   cross street (x = −60 … 60)
   W               │ N  │              E
   ─────┬──────────┤    ├──────────┬─────
        │          │ S  │  ● spawn │
        │          │ T  │          │
        │ buildings│    │buildings │
        └──────────┴────┴──────────┘
                 S (−Z)   main street: z = −100 … 100
```
