# Changelog

## 0.7.2

- Preserve existing config files and use vanilla time and weather when settings are invalid.
- Restore time settings only after the plugin has taken control.
- Schedule custom day and night boundaries with a monotonic clock and validate boundary hours.
- Reapply forced weather when the active override changes and restore the previous override when the plugin still controls it at unload.
- Clarify time, weather, and diagnostics settings.
- Rechecked `/night`, `/day`, and `/realtime` in-game on the ScavengersHaven TEST SERVER.

## 0.7.1
- Restored personal time chat commands for native Rust admins using the client `admintime` command.
- Verified `/night`, `/day`, and `/realtime` in-game on the ScavengersHaven TEST SERVER.

## 0.7.0
- Added configurable player-visible night boundaries so the requested night duration includes dusk and dawn rather than only astronomical darkness
- Changed cycle-rate correction from every 10 seconds to every second for substantially more accurate short nights
- Added live phase tracking and last-completed day/night duration diagnostics
- Expanded `/envstatus` and added the `dnwc.status` server-console command
- Preserved and restored the server's original time progression settings on plugin unload
- Corrected VANILLA time mode so forced weather can run without altering Rust's time progression

## 0.6.0
- Removed `/day`, `/night`, `/time`, `/realtime`, and `/resettime` because the September 2026 Rust update blocks server plugins from invoking the client-only `admintime` command
- Removed the nonfunctional `LocalVisualOverride` runtime strategy
- Changed configured DAY and NIGHT modes to use reliable server-wide world control
- Retained CUSTOM cycle control, VANILLA passthrough, weather control, config migration, and `/envstatus`
- Documented supported client-side F1 commands and keybinds for private admin visibility while spectating
- Updated weather presets to Rust's current `RainHeavy` and `RainMild` names; legacy `Rain` configs migrate to `RainHeavy`

## 0.5.3
- Attempted compatibility fixes for local admin time commands after the September 2026 Rust update; client-side testing confirmed Rust now rejects server-triggered `admintime`
- Added invariant hour formatting and command confirmation messages during compatibility testing

## 0.5.2
- Fixed LocalVisualOverride not applying to non-admin players

## 0.5.1
- Final validation build
- Replaced dynamic custom cycle helper with strongly typed `TOD_Time`
- Finalized cleanup and validation pass

## 0.5.0
- Reworked custom cycle to use TOD time progression rate instead of manually bumping hour
- Added unload cleanup for local visual overrides
- Added low-frequency weather verification for forced weather modes
- Restored vanilla time progression and weather on unload

## 0.4.0
- Added `Overcast` as a safe LocalVisualOverride weather mode
- Improved startup logging
- Tightened config safety guards
- Improved custom cycle precision
- Expanded config migration support for weather labels

## 0.3.1
- Switched to descriptive config format
- Removed redundant `AdminOverrides` section
- Added automatic config migration/merge support
- Permission is now the single gate for admin commands

## 0.3.0
- Added first true world control implementation
- Added 10-second world control timer
- Added custom cycle prototype
- Added storm/day and vanilla control paths

## 0.2.1
- Fixed client console command usage for local time overrides

## 0.2.0
- Added `/realtime` command
- Added `/resettime` alias
- Added `/envstatus`
- Expanded runtime strategy detection and weather handling

## 0.1.0
- Initial working build
- Local visual override for default PvP path
- Admin local time override commands
