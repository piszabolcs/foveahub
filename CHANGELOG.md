# Changelog

Format: [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), versioning: [SemVer](https://semver.org/).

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