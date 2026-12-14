# Changelog

Format: [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), versioning: [SemVer](https://semver.org/).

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