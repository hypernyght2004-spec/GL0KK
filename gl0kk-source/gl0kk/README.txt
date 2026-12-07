GL0KK - game launcher for foxhound
==================================

One file: GL0KK.exe. It belongs in the Foxhound folder, next to victory.exe
(where Foxhound.exe is too). It replaces Foxhound.exe and the Foxhound Monitor:

  Home         PLAY, progress while preparing (shaders, pipelines), your setup at a
               glance, the recent sessions with FPS, quick profiles
               (Stream 30+, Best looks, Max FPS). Enter = Play.
  Live         FPS (as on the screen), frame time, stutter, bottleneck, CPU, GPU, VRAM,
               RAM, FPS graph, messages; in-game overlay; marking (Ctrl+Alt+M); reports.
               Before the start: how much RAM is free and which programs use the most.
  Graphics     Resolution, upscaling (AMD FSR 4 / DLSS), frame generation (AMD FSR 3 /
               DLSS / Lossless Scaling), frame rate, display, light, water, textures,
               VRAM, tree fix.
  Controls     Mouse and keyboard: PC layout, sensitivity, every key.
  Saves        The 4 profiles with play time and FPS; select; new save
               (the old one goes to the archive, nothing is deleted).
  System       Priority, keep objects, reserve, FG saves CPU, direct constants
               (Radeon RX 9000: on by default, measured 24 -> 30 fps), log, folders,
               key layout, desktop shortcut, more switches.
  F1 in game   Pause menu: back, restart, open launcher, quit,
               overlay and priority at once.

Settings: the same as Foxhound.exe's (%LOCALAPPDATA%\foxhound\launcher.ini), so the two
never run at once. Reports and history: as the Foxhound Monitor's
(%LOCALAPPDATA%\foxhound\monitor). If the Monitor runs separately, it records and GL0KK does not.

Build: py -3 gl0kk\build.py  (Windows' C# compiler, nothing to install)
Test:  GL0KK.exe --selftest <file>   (the settings logic, nothing is saved)
Image: GL0KK.exe --snapshot <png> --page start|live|grafik|controls|saves|system|prepare|menu|ram
