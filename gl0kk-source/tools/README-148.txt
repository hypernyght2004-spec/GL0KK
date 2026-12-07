GL0KK
=====

What is this?
  GL0KK starts your own copy of the game on the PC: a launcher (GL0KK.exe) and the GL0KK
  engine. GAME FILES ARE NOT INCLUDED: you need your own copy of the game (the folder with
  its .exe).

What you need
  - Windows 11 or 10 (64-bit), a CPU with AVX2, an SSD
  - 32 GB of RAM recommended; let Windows manage the page file (the default)
  - a graphics card with 12 GB or more (best: AMD Radeon RX 9000 for FSR 4, or an NVIDIA
    GeForce RTX for DLSS)
  - your own copy of the game, in the version GL0KK supports (the same one as the person
    you got this package from)

Install
  1. Make a folder, e.g. C:\Games\GL0KK, and unpack the ZIP into it. Keep all its files and
     folders together.
  2. Start GL0KK.exe. On the first start, pick the game's folder (the one with its .exe).
     GL0KK puts a "GL0KK" shortcut on the desktop.
  3. PLAY. The very first start prepares the shaders and pipelines once, in GL0KK's window
     (on a fast PC about 10 minutes); the game opens when they are ready. Later starts take
     seconds. The first load of the game world then makes about 23,000 more pipelines once:
     its loading screen stays a few minutes longer, with GL0KK's bar at the top. If that
     first start ends early, just start again: what was prepared is kept.
  Your saves from GL0KK 1.3 are copied for the engine at its first start; the old ones stay.

In the game
  F1            GL0KK's menu: back to the game, restart, the launcher, quit; the overlay
                at the top left; the keys
  F7            First-person view
  Caps Lock     Focus (both sticks at once)
  [ and ]       Mouse speed (click into the game first, so that it takes the mouse)
  Alt+Enter     Window or full screen

NVIDIA cards
  - DLSS: GL0KK asks once for the folder of NVIDIA's Streamline SDK (NVIDIA's licence does not
    let it be shipped here).
  - If the game ends right after the loading screen: open PowerShell as Administrator and
    run, in GL0KK's folder:  engine\nvidia\GL0KK-Engine.exe nv-profile --mb 2048
    (--mb 1024 on cards with 8 to 10 GB). That gives the driver's shader memory more room.

Classic renderer
  System -> Renderer -> "Classic" starts the game with the renderer of GL0KK 1.3, in case the
  engine makes trouble on your PC.

New in GL0KK 1.4.6
  - Radeon RX 7000 and older Radeon cards: AMD FSR is now FSR 3.1 there, as the Graphics
    page says. FSR 4 costs an RX 7000 about 11 % of its frame rate (measured by VGLALALA
    on an RX 7900 XTX). For FSR 4 anyway: a line GL0KK_FSR_VERSION=4 under System, More
    switches. Radeon RX 9000 keeps FSR 4.
  - The GL0KK engine no longer sends the graphics card the command lists in which the game
    recorded nothing for it (about 40 a frame in the city). That helps where the graphics
    card is the limit; on our test PC, where the CPU is the limit in the city, the frame
    rate stayed the same. After an idea by VGLALALA (GPL-3.0). A line
    GL0KK_SKIP_EMPTY_LISTS=0 under System, More switches turns it off.
  - Controls -> "DualSense effects": the adaptive triggers, the light bar and the rumble
    effects of a DualSense can be turned off (on by default). With the GL0KK engine only.
  - Quality -> "Ray tracing": Normal, Reduced or Off. Reduced sets the game's own indirect
    light and ray-tracing data one level lower: in our test it looked the same and took
    about 0.4 GB less video memory. Off takes ray tracing out: about 1.4 GB less video
    memory, but everything in shade gets much darker. Neither gave more frames on our fast
    card; both are meant for cards whose video memory runs full (8 GB). With the GL0KK
    engine only.
  - GL0KK's window can be moved: drag it by the empty part of the bar at the top, for
    example onto another screen. Where you let go, it fills that screen again.
  - Discord: while the game runs, Discord shows "Playing GL0KK Port" on your profile,
    with your frame rate and the time played, and for the others a button to GL0KK's
    Discord. It needs the Discord app open on this PC. Off: System -> "Discord status".
  - When an update brings an engine that has to prepare the shaders again, GL0KK says so
    before the start (about 5 minutes, once). 1.4.6's engine uses what 1.4.5 prepared:
    no wait this time.

New in GL0KK 1.4.5
  - The newest version of the GL0KK engine, for AMD and NVIDIA cards, with many fixes from
    its developers: fewer artifacts in shadows, no crash any more on entering the game
    world with a Radeon RX 6000, water and other shader fixes, no more freezes of several
    seconds while the game makes a shader, and no more stalls while it loads more of the
    world.
  - NVIDIA cards also: no more square shadows and dark patches after a restart, no more
    squares in reflections, fixes for several crashes, and the DualShock 4 light bar.
  - The first start after the update prepares the shaders and pipelines once again, on all
    cards, in GL0KK's window: about 5 minutes on a fast PC (measured: 4.5 minutes with a
    Ryzen 7 7800X3D and a Radeon RX 9070 XT); the game opens when they are ready.
  - Ultrawide monitors: Graphics -> Resolution has 3440 x 1440 (21:9) and 5120 x 1440
    (32:9). The GL0KK engine then draws the game in that size, without black bars. The
    engine knows the ultrawide picture for one version of the game only: if your copy is
    another one, GL0KK says so and sets 1440p again. 5120 x 1440 has almost as many pixels
    as 4K, so it is about as heavy on the graphics card. With the GL0KK engine only.
  - Graphics -> "Radar on ultrawide": the radar stays in the middle part of the screen
    (as on a 16:9 monitor) or goes out to the left edge. Experimental.
  - HDR: Graphics -> HDR. With HDR on in Windows (Settings -> Display -> HDR), the game
    shows HDR; with it off there, the picture stays as before. With the GL0KK engine only.
    With AMD FSR frame generation, HDR can make the HUD smear when the camera turns (a
    known issue of the engine): if you see it, turn frame generation or HDR off.
  - Save backups: after each session GL0KK copies your save into a backup folder when it
    changed; the newest 10 of each save are kept. Saves -> Backups: back up now, bring an
    earlier state back (the save as it is is backed up first), choose the folder (a
    OneDrive folder, say, to have your saves in the cloud as well), automatic on or off.
  - Saves with the GL0KK engine: the four save tiles and "New save" now look at the engine's
    saves (before, they looked at the Classic renderer's, so "New save" could go on with the
    old game). "New save" puts the engine's save into AppData\Local\GL0KK\archive; your
    settings stay. The "Folder" button opens AppData\Local\GL0KK. Play time and FPS of a
    session with the engine now count for the save it was played with (before, for save 1).
  - System -> Shortcut: besides the shortcut to GL0KK, "GL0KK Play" on the desktop starts
    the game at once.
  - Keyboard and mouse: keys for flying in the pilot's seat and for the stick puzzles.
  - DualSense: adaptive triggers and the light bar, on by themselves when one is connected;
    an effect on one trigger no longer stops the other trigger's rumble.
  - About GL0KK: System -> "About GL0KK & licence" shows who made GL0KK and its licence.
    GL0KK's name and logo stay the GL0KK Team's: changed copies must use another name
    (NOTICE.md).

New in GL0KK 1.4.4
  - PlayStation buttons: the button hints beside PLAY have a fourth choice, "PlayStation".
    The game then shows a PlayStation controller's buttons (cross, circle, square,
    triangle, L1 to R2, L3 and R3, the touchpad, Options), and GL0KK's F1 menu names them
    so too. With "Auto", the game shows them by itself when a PlayStation controller
    (DualSense or DualShock 4) is connected as it starts. With the GL0KK engine only.

New in GL0KK 1.4.3
  - NVIDIA cards: the newest version of the GL0KK engine for NVIDIA, with its developers'
    fixes, among them less memory use, HDR with a custom resolution, Ryzen processors with
    two CCDs, the mouse pointer while you look around, and RTX 50 cards. The first start
    after the update may prepare the shaders and pipelines once more.
  - AMD Radeon RX 9000: AMD's AI frame generation now runs, with fewer artifacts behind
    moving cars; GL0KK sets its frame pacing by itself, for even motion.
  - GL0KK brings AMD's newest FidelityFX files (FSR SDK 2.4.0). The engine for AMD cards
    stays the same, so AMD players do not prepare the shaders again.

New in GL0KK 1.4.2
  - The newest version of the GL0KK engine, with many fixes from its developers, among them
    for crashes of the graphics card, for sound that stutters and for stutter with DLSS frame
    generation on NVIDIA cards. The first start after the update prepares the shaders and
    pipelines once again.
  - Mouse: the camera turns directly with the mouse, 1:1 as in a PC game, without the delay
    of a controller's stick (Controls -> "Direct camera", on by default; speed with [ and ]
    in the game).
  - The mouse pointer no longer shows over the game.

New in GL0KK 1.4.1
  - The keys set under Controls and the in-game button hints (beside PLAY: Auto, Keyboard,
    Controller) now hold for the engine too. In 1.4 the engine took its own keys (Shift
    jumped) and showed controller buttons whenever a controller was connected.
  - In a car, on a boat or a bike: W and S are gas and brake, Space the handbrake.

New on 6 December 2026: GL0KK 1.4
  - The GL0KK engine: a new, much faster renderer. Measured on one PC (Ryzen 7 7800X3D,
    Radeon RX 9070 XT, 1440p, FSR Balanced, ray tracing on), the same save and the same walk
    through the city: about 45-50 real frames a second instead of about 26, about 90-100
    with frame generation; about 10 GB of RAM instead of about 19; CPU work per frame about
    2.5 ms instead of 16-20; frames over 50 ms in about 7 % of 5-second stretches instead of
    about 90 %.
  - Ray tracing stays on: no crash in 6 city test runs in a row.
  - FSR 4 upscaling on Radeon RX 9000 and AMD frame generation working; DLSS with frame
    generation on NVIDIA RTX (testers welcome).
  - Two builds of the engine, one for AMD and one for NVIDIA cards; GL0KK starts the right one.
  - As in 1.3, the shaders and pipelines are prepared in GL0KK's window; the game opens when
    they are ready, with its intro. GL0KK's overlay (top left) and its F1 menu in the game.

Known issue
  In the very first session (and after a graphics driver update) the game may crash once.
  Just start it again: everything already prepared is kept.

Licences
  GL0KK and its engine are free software under the GNU General Public License v3 (LICENSE);
  their source is in source.zip. Other parts and their licences: THIRD_PARTY_NOTICES.md.
  GL0KK's name, its logo and its credit (GL0KK by the GL0KK Team, original:
  https://github.com/hypernyght2004-spec/GL0KK) fall under additional terms: NOTICE.md.
