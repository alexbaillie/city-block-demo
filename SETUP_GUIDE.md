# City Block Demo — Setup Guide (Windows)

Goal: a third-person character you can walk up and down a city street with **keyboard + mouse** or an **Xbox 360 controller**.

Total time: about **2–4 hours**, and roughly half of that is waiting for downloads.

| Part | What | Time |
|---|---|---|
| 1 | Install Git | 5 min |
| 2 | Install Unity Hub + Unity 6 | 30–60 min (download) |
| 3 | Create the Unity project | 5–10 min |
| 4 | Pull this repo into the project | 5 min |
| 5 | Import the free Starter Assets character | 10–15 min |
| 6 | Build the city and press Play | 2 min |
| 7 | Plug in the Xbox 360 controller | 5 min |
| 8 | Save your work to GitHub | 2 min |

Before you start: you need about **25 GB free disk space** and a reasonably modern PC (any GPU from the last ~8 years is fine for this demo).

## Quick way: let a script do most of it

`tools/setup-windows.ps1` does Parts 1-8 for you and checks that everything works. It stops and asks before installing anything, and it pauses for the two things only you can do: signing in to Unity, and adding Starter Assets from the Asset Store.

Open **PowerShell** (Windows key, type *PowerShell*, Enter) and run these two lines:

```powershell
irm https://raw.githubusercontent.com/alexbaillie/city-block-demo/main/tools/setup-windows.ps1 -OutFile $env:TEMP\city-setup.ps1
```

```powershell
powershell -ExecutionPolicy Bypass -File $env:TEMP\city-setup.ps1
```

If a step fails, fix what it says and run the second line again: finished steps are skipped. Logs are in `C:\UnityProjects\CityBlockDemo-setup-logs`. The manual steps below do the same thing by hand.


---

## Part 1 — Install Git

1. Go to **git-scm.com** → *Download for Windows* → run the installer.
2. Click **Next** through every screen; the defaults are fine.
3. This also installs **Git Bash** (a terminal) and **Git Credential Manager** (handles GitHub logins in your browser).

---

## Part 2 — Install Unity

1. Go to **unity.com/download** → download **Unity Hub** → install and open it.
2. Sign in, or create a free **Unity ID**.
3. When asked about a license, choose **Unity Personal** (free while you earn under $200k a year).
   - If it doesn't ask: Hub → gear icon (Preferences) → **Licenses** → **Add** → *Get a free personal license*.
4. Hub → **Installs** → **Install Editor** → pick the **Unity 6** version marked **LTS / Recommended**.
5. On the *Add modules* screen tick:
   - ✅ **Microsoft Visual Studio Community** (the code editor; skip it if you already have Visual Studio)
   - ✅ **Windows Build Support (IL2CPP)** (optional; lets you build a standalone .exe later)
6. Click **Install** and wait. If Visual Studio's own installer pops up, make sure **"Game development with Unity"** is ticked.

---

## Part 3 — Create the project

1. Hub → **Projects** → **New project**.
2. Pick the **Universal 3D** template (it may say *3D (URP)*). Download it if it asks.
3. **Project name:** `CityBlockDemo`
   **Location:** e.g. `C:\UnityProjects` (avoid OneDrive-synced folders like Documents or Desktop)
4. Untick *Unity Cloud / Version Control* if offered. We're using GitHub instead.
5. Click **Create project**. The first open takes a few minutes.
6. Once the editor is open, **close Unity** before Part 4.

---

## Part 4 — Pull this repo into the project

Open the project folder in File Explorer (`C:\UnityProjects\CityBlockDemo`), right-click an empty area → **Open Git Bash here** (on Windows 11 it's under *Show more options*). Then run these one at a time.


```bash
git init -b main
```

```bash
git remote add origin https://github.com/alexbaillie/city-block-demo.git
```

```bash
git pull origin main
```

```bash
git branch -u origin/main
```

You should now have `SETUP_GUIDE.md`, `.gitignore` and an `Assets/CityDemo` folder inside your project. Open the project in Unity Hub again.

---

## Part 5 — Import the Starter Assets character (free, by Unity)

This gives you the character model, walk/run/jump animations, the third-person camera and the input setup (keyboard, mouse **and** gamepad).

1. In a web browser go to **assetstore.unity.com** and search **"Starter Assets Third Person"**. Pick the one published by **Unity Technologies**.
2. Click **Add to My Assets** (it's free; sign in with the same Unity ID).
3. Back in Unity: **Window → Package Manager** → in the left sidebar choose **My Assets** → select **Starter Assets** → **Download**, then **Import** → **Import** (everything ticked).
4. Popups you may see:
   - *"Install dependencies?"* (Input System / Cinemachine) → **Install / Yes**.
   - *"This project is using the new input system… enable the backends?"* → **Yes**. Unity restarts itself; that's normal.
5. Wait for the progress bar in the bottom-right to finish.

---

## Part 6 — Build the city and play

1. In the top menu bar there is now a **City Demo** menu (it comes from `Assets/CityDemo/Editor/CityBlockBuilder.cs`).
2. Click **City Demo → Build Demo Scene (one click)**.
   - It builds the street, sidewalks, buildings, street lights, trees and parked cars, adds the Starter Assets player and camera, and saves everything as `Assets/Scenes/CityBlock.unity`.
3. Press **Play** (▶ at the top centre of the editor).
4. Click inside the Game view so it captures your mouse.

| Action | Keyboard / mouse | Xbox 360 controller |
|---|---|---|
| Move | W A S D | Left stick |
| Look / turn camera | Mouse | Right stick |
| Jump | Space | A |
| Sprint | Left Shift | *(see note)* |
| Respawn at start | R | Back |
| Show/hide help panel | F1 | — |
| Get your mouse back | Esc | — |

Press ▶ again to stop. **Anything you change while Play mode is running is thrown away when you stop**, which is a classic Unity gotcha.

*Sprint on the controller depends on the Starter Assets version. To see or change it, open `Assets/StarterAssets/InputSystem/StarterAssets.inputactions` and look at the **Sprint** action.*

Other menu items, if you want them:
- **City Demo → 1b. Build City Block (random layout)** rebuilds the buildings with different heights and widths.
- **City Demo → 3. Move Player To Spawn** puts the player back at the start in the editor.
- **Edit → Undo** undoes a rebuild.

---

## Part 7 — Xbox 360 controller

**Wired controller:** plug it into a USB port. Windows 10/11 installs the driver by itself within a few seconds. The ring of lights on the controller should stop spinning and light up one quadrant.

**Wireless controller:** needs the **Xbox 360 Wireless Receiver for Windows** (a USB dongle). Bluetooth won't work because 360 controllers don't have it.

Check it works:
1. Press the Windows key, type **joy.cpl** and press Enter. *Controller (Xbox 360 For Windows)* should be listed. Select it → **Properties** to see the sticks and buttons react.
2. In Unity, press Play. The help panel in the top-left says **Controller: Xbox Controller** and shows live stick numbers when you move them.

If the panel says *No controller detected*:
- Unplug the controller, plug it back in, and press Play again.
- Try a different USB port, preferably one directly on the PC rather than a hub.
- Check it shows up in **joy.cpl**. If it doesn't, it's a Windows/driver issue, not a Unity one.

---

## Part 8 — Save your work to GitHub

After any session where you change things, run these in Git Bash (in the project folder). The first push opens a browser window to log in to GitHub.

```bash
git add -A
```

```bash
git commit -m "Describe what you changed"
```

```bash
git push
```

The `.gitignore` already keeps Unity's huge generated folders (`Library`, `Temp`, `Logs`…) out of GitHub. Your first commit includes the Starter Assets and Unity's project settings, so it will be a bit bigger.

---

## Part 9 — Your second computer (laptop)

Do Parts 1–8 on **one** machine first and push. The second machine is quicker:

1. Install **Git** and **Unity Hub** (Parts 1–2). Install the **same Unity version**. It's written in `ProjectSettings/ProjectVersion.txt` on GitHub.
2. In Git Bash, in a folder **outside OneDrive** (e.g. `C:\UnityProjects`), run:

   ```bash
   git clone https://github.com/alexbaillie/city-block-demo.git
   ```

3. Unity Hub → **Projects** → **Add** → *Add project from disk* → pick the `city-block-demo` folder. The first open takes a while.

No need to import Starter Assets again, because they come down with the clone.

**Switching between computers:** always `git push` before you leave one machine, and `git pull` **before** opening Unity on the other.

---

## Troubleshooting

**There's no "City Demo" menu.**
Unity hasn't compiled the scripts, usually because of an error. Open **Window → General → Console** and look for red messages. Copy them into the chat and I'll fix them.

**The dialog says it couldn't find the Starter Assets character.**
Part 5 didn't finish importing. Check that `Assets/StarterAssets` exists in the Project window, then run **City Demo → 2. Add Player (Starter Assets)**.

**The player stands still or keyboard input does nothing.**
**Edit → Project Settings → Player → Other Settings → Active Input Handling** should be **Input System Package (New)** or **Both**. If you change it, Unity restarts.

**The camera doesn't follow the player.**
In the Hierarchy, select **PlayerFollowCamera** and check its **Follow** (or **Tracking Target**) field points at **PlayerArmature → PlayerCameraRoot**. Also check that there's exactly one camera tagged *MainCamera*.

**Everything is pink.**
The project isn't using URP. Make sure you created it from the **Universal 3D** template, then run **City Demo → Build Demo Scene** again.

**The character falls through the floor.**
Press **R** to respawn. If it keeps happening, tell me. The street and sidewalks all have colliders, so it shouldn't.

---

## What's next (when you're ready)

- Swap the grey mannequin for a real-looking character from **Mixamo** (free).
- Animated pedestrians and cars driving along the street.
- Enter and exit vehicles.
- A bigger map with more blocks, and an interior you can walk into.
