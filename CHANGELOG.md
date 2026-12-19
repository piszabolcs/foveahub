# Changelog

Format: [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), versioning: [SemVer](https://semver.org/).

## [2.2.2] - 2026-12-19

### Added
- Crash watcher: a small second FoveaHUB process starts the app again after a crash (after 5, 20 and 60 s; it gives up after 3 restarts in 10 minutes). Quitting the app or ending it in Task Manager does not bring it back.

### Fixed
- The app crashed and stayed closed when the AMD graphics driver was updated while its sensors were being read. An integrated GPU that is not shown is now read only once, for the graphics card list, when there is a dedicated one.
- The Windows "system error" box that can appear after a crash no longer has to be closed by hand before the app can start again.

## [2.2.1] - 2026-12-15

### Fixed
- A game with light GPU load (capped FPS, menus, CPU-bound scenes) was not detected as a game and switched on AI mode instead. A program that draws frames is no longer AI work unless it is on the AI program list, and a program holding at least 1.5 GB of its own video memory counts as a game even when total GPU load stays under the threshold.
- No FPS and no game detection at all: ETW sessions left behind by PresentMon processes that were killed instead of stopped (old GameOverlay and test instances) used up the 8 sessions Windows allows for the graphics kernel provider, so a new capture started but received no frames. The app now stops leftover GameOverlay/FoveaHUB sessions when it starts and ends its own session on exit.
- Frames that PresentMon writes as <unknown> (a process whose name it cannot read) get their name by process id instead of being dropped.

## [2.2.0] - 2026-12-15

### Added
- The AI card has its own settings: monitor, place on the 3×3 grid and offset, fields and the whole look (colours, font, opacity, presets). A "Which card are you editing? Game card / AI card" switch at the top of the Appearance and Fields pages. On update the AI card starts as a copy of the game card, on the main monitor.

### Fixed
- Appearance page live preview: a card larger than the preview box (e.g. the AI card) is scaled down to fit instead of being cut off, and the preview state buttons no longer overlap the title.

## [2.1.0] - 2026-12-15

### Added
- AI mode: when no game runs but a process runs a local model on the GPU (Ollama, LM Studio, llama.cpp, python…), the card switches to an AI view: GPU load / VRAM / power numbers, GPU load graph, loaded model and its GPU share, top VRAM users, memory bandwidth (memory controller load), power against the enforced limit, throttle reason, AI session time and energy (Wh); PCIe traffic and P-state as optional fields. Thresholds, the list of AI programs and the model server query are in the Game detection page; it can be switched off.
- NVIDIA extras through NVML (nvml.dll): enforced power limit, clocks event (throttle) reasons, performance state, energy counter.
- Per-process video memory and GPU load from the Windows GPU performance counters, for every vendor.
- Loaded model from Ollama (127.0.0.1:11434/api/ps) and LM Studio (127.0.0.1:1234/api/v0/models), this computer only.
- Graphics card choice on the General page (automatic or any detected GPU).

### Changed
- Sensor mapping per vendor (from the LibreHardwareMonitorLib 0.9.6 source): AMD PPT power and D3D memory, Intel Arc load and dedicated-card detection, Intel iGPU power. GPU load and VRAM fall back to the Windows counters when a card is not read.
- The tray icon is always the blue logo; the tooltip tells game, AI or idle.

### Fixed
- Intel CPUs showed no CPU clock (core sensors are named "CPU Core #n", "P-Core #n", "E-Core #n").

## [2.0.0] - 2026-12-14

### Changed
- Renamed from GameOverlay to FoveaHUB: exe, installer, program and data folders, scheduled task, repository.
- New look: dark sidebar settings window (Overview, Appearance, Fields, Game detection, Sessions, General, About) with a live preview on sample scenes.
- The in-game overlay is a card by default: big FPS / 1% LOW / FT numbers, framed frametime graph with the current value, icon rows, "used / total" memory, footer.
- New logo and tray / app icons.
- Default field order follows the card: FPS, 1% low, frametime; temperature, load, power, clock.

### Added
- Every card part can be switched off (background, border, big numbers, icons, graph, graph frame, footer); without the background the v1 outlined text is used.
- Presets: Default cyan, Monochrome, Amber, Ultra compact, Classic (v1).
- English UI next to Hungarian; follows the Windows display language, switchable live.
- Installer in English and Hungarian.

### Migration
- The installer replaces GameOverlay 1.x (same uninstall entry), stops it and removes its scheduled task and program folder.
- At first start %APPDATA%\GameOverlay is copied to %APPDATA%\FoveaHUB (the old folder stays). Position, monitors, fields, labels, colours and hotkey are kept; the look switches to the new card.
## [1.1.0] - 2026-12-14

### Added
- Monitor choice, separately while a game runs (the game's monitor or a fixed one) and without a game (primary, a fixed one, or hidden).
- Position on a 3×3 grid (corners, edge centres, centre) instead of four corners; old settings keep their corner.
- Identify button: shows each monitor's number for 2.5 s; monitors are listed by their EDID name and resolution.

### Changed
- The preview's in-game / no-game switch moved above the preview, and the preview shows the chosen grid position.

## [1.0.1] - 2026-12-10

### Fixed
- Two running instances no longer stop each other's PresentMon capture (separate ETW session per instance).
- Without FPS data, a whitelisted game that exits no longer flips between Active and Idle.
- On startup the app only adjusts a scheduled task that launches this same executable.
- Closing the About window with Esc no longer throws.
- Installer: removed the optional-tasks page (its checkbox rendered clipped); no desktop shortcut, the app lives in the tray and the Start menu.

### Added
- `--data-dir` switch: separate settings, sessions and instance (demos, development).

## [1.0.0] - 2026-12-10

### Added
- First release: automatic game detection, outlined click-through overlay, 24 configurable fields,
  frametime graph, CSV session recording with viewer, tray icon, global hotkey, scheduled-task autostart, installer.