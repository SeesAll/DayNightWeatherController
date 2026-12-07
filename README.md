# DayNightWeatherController

A lightweight Rust uMod/Oxide plugin for reliable server-wide day/night scheduling and weather control.

## Features

- Always-day and always-night modes
- Custom day and player-visible night durations, including configurable dusk and dawn boundaries
- Vanilla time passthrough
- Clear, Overcast, RainHeavy, RainMild, Storm, Fog, or Vanilla weather modes
- Precise one-second cycle-rate corrections
- Live phase timing and completed-cycle diagnostics
- Automatic config migration and merge support
- Safe restoration of vanilla time progression and weather on unload
- Permission-protected `/envstatus` diagnostics
- Personal time commands for native Rust admins

## Personal time for Rust admins

Version 0.7.1 restores these chat commands for native Rust admins with auth level 1 or 2. Each command changes the invoking admin's view and leaves the shared server clock running.

| Chat command | Personal view |
|---|---|
| `/day` | Noon |
| `/night` | Midnight |
| `/time <0-24>` | The requested hour, with `24` treated as midnight |
| `/realtime` or `/resettime` | The server's current time |

Administrators can also use the F1 console:

```text
admintime 12
admintime -1
```

The first command enables personal daylight; the second returns to the server's real time. Other players and the server clock are unaffected.

For convenient spectating, administrators can create local keybinds:

```text
bind f8 "admintime 12"
bind f9 "admintime -1"
writecfg
```

These binds are stored on the administrator's own Rust client and do not grant anything to regular players.

## Time modes

| Mode | Name | Behavior |
|---|---|---|
| `1` | DAY | Locks the shared server time to `LockedHour` |
| `2` | NIGHT | Locks the shared server time to midnight |
| `3` | CUSTOM | Runs a shared cycle using the configured day and night durations |
| `4` | VANILLA | Allows Rust to control time normally |

## Weather modes

| Mode | Behavior |
|---|---|
| `Clear` | Forces clear weather |
| `Overcast` | Forces overcast weather |
| `RainHeavy` | Forces heavy rain |
| `RainMild` | Forces mild rain |
| `Storm` | Forces storm weather |
| `Fog` | Forces fog |
| `Vanilla` | Allows Rust to control weather naturally |

## Commands

| Command | Description |
|---|---|
| `/envstatus` | Shows the active strategy, modes, current phase, configured durations, measured phase durations, and effective cycle rate |
| `dnwc.status` | Shows the same diagnostics from the server console or RCON |

## Permission

`/envstatus` requires:

```text
daynightweathercontroller.adminoverride
```

Example grants:

```text
oxide.grant group admin daynightweathercontroller.adminoverride
oxide.grant group moderator daynightweathercontroller.adminoverride
```

The legacy permission name is retained so existing configurations and grants continue to work.

## Configuration

```json
{
  "EnvironmentControl": {
    "Enabled": true
  },
  "TimeControl": {
    "Mode (1=DAY, 2=NIGHT, 3=CUSTOM, 4=VANILLA)": 3,
    "DayLengthMinutes (Custom Only)": 117,
    "NightLengthMinutes (Custom Only)": 3,
    "NightStartsAtHour (Custom Only, includes dusk)": 18.5,
    "DayStartsAtHour (Custom Only, includes dawn)": 8.0,
    "LockedHour (DAY/NIGHT Only, Recommended Day=12.0, Night=0.0)": 12.0
  },
  "WeatherControl": {
    "Mode (Clear, Overcast, RainHeavy, RainMild, Storm, Fog, Vanilla)": "Vanilla"
  },
  "Permissions": {
    "UseAdminOverridePermission": "daynightweathercontroller.adminoverride"
  }
}
```

### Configuration reference

| Setting | Description |
|---|---|
| `EnvironmentControl.Enabled` | Enables or disables time-control logic |
| `TimeControl.Mode` | Selects DAY, NIGHT, CUSTOM, or VANILLA |
| `TimeControl.DayLengthMinutes` | Desired duration of the configured daytime window in CUSTOM mode |
| `TimeControl.NightLengthMinutes` | Desired duration of the entire player-visible night window in CUSTOM mode, including dusk and dawn |
| `TimeControl.NightStartsAtHour` | Hour at which the accelerated player-visible night window begins |
| `TimeControl.DayStartsAtHour` | Hour at which the normal daytime window resumes |
| `TimeControl.LockedHour` | Shared hour used by DAY mode; NIGHT mode always uses midnight |
| `WeatherControl.Mode` | Selects forced or vanilla weather |
| `Permissions.UseAdminOverridePermission` | Legacy permission key used by `/envstatus` |

## Installation

1. Place `DayNightWeatherController.cs` in the server's `oxide/plugins` directory.
2. Load or reload the plugin.
3. Edit `oxide/config/DayNightWeatherController.json` as required.
4. Reload the plugin after configuration changes.

Existing configuration values are migrated and preserved when the plugin adds defaults.
The legacy `Rain` value is automatically migrated to Rust's current `RainHeavy` preset.

## Changelog

See [CHANGELOG.md](CHANGELOG.md).

## License

This project is released under the MIT License. See [LICENSE](LICENSE).
