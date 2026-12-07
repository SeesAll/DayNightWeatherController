
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;

namespace Oxide.Plugins
{
    [Info("DayNightWeatherController", "SeesAll", "0.7.2")]
    [Description("Controls day/night cycles and weather with smart runtime strategies.")]
    public class DayNightWeatherController : RustPlugin
    {
        private PluginConfig config;
        private RuntimeStrategy runtimeStrategy = RuntimeStrategy.TrueWorldControl;
        private Timer worldControlTimer;
        private Timer weatherVerifyTimer;

        private TOD_Time controlledTime;
        private bool originalProgressTime;
        private bool originalUseTimeCurve;
        private float originalDayLengthInMinutes;

        private CyclePhase currentPhase = CyclePhase.Unknown;
        private double phaseStartedAt;
        private double nextPhaseAt;
        private double lastPhaseObservedAt;
        private DateTime phaseStartDate;
        private DateTime lastWrittenDate;
        private bool observedFirstPhaseBoundary;
        private double lastCompletedDaySeconds = -1d;
        private double lastCompletedNightSeconds = -1d;
        private Climate controlledClimate;
        private WeatherPreset originalWeatherOverrides;
        private WeatherPreset originalForcedWeather;
        private WeatherPreset appliedForcedWeather;
        private WeatherPreset appliedWeatherOverrides;
        private bool warnedMissingWeatherPreset;

        private const string DefaultAdminOverridePermission = "daynightweathercontroller.adminoverride";
        private const float WorldControlIntervalSeconds = 1f;
        private const float CustomCycleIntervalSeconds = 0.25f;
        private const float WeatherVerifyIntervalSeconds = 180f;

        private enum RuntimeStrategy
        {
            TrueWorldControl,
            NoControl
        }

        private enum CyclePhase
        {
            Unknown,
            Day,
            Night
        }

        private class PluginConfig
        {
            [JsonProperty(PropertyName = "EnvironmentControl")]
            public EnvironmentControlSettings EnvironmentControl = new EnvironmentControlSettings();

            [JsonProperty(PropertyName = "TimeControl")]
            public TimeControlSettings TimeControl = new TimeControlSettings();

            [JsonProperty(PropertyName = "WeatherControl")]
            public WeatherControlSettings WeatherControl = new WeatherControlSettings();

            [JsonProperty(PropertyName = "Permissions")]
            public PermissionSettings Permissions = new PermissionSettings();
        }

        private class EnvironmentControlSettings
        {
            [JsonProperty(PropertyName = "Enabled")]
            public bool Enabled = true;
        }

        private class TimeControlSettings
        {
            [JsonProperty(PropertyName = "Mode (1=DAY, 2=NIGHT, 3=CUSTOM, 4=VANILLA)")]
            public int Mode = 1;

            [JsonProperty(PropertyName = "DayLengthMinutes (Custom Only)")]
            public int DayLengthMinutes = 55;

            [JsonProperty(PropertyName = "NightLengthMinutes (Custom Only)")]
            public int NightLengthMinutes = 5;

            [JsonProperty(PropertyName = "NightStartsAtHour (Custom Only, includes dusk)")]
            public float NightStartsAtHour = 18.5f;

            [JsonProperty(PropertyName = "DayStartsAtHour (Custom Only, includes dawn)")]
            public float DayStartsAtHour = 8f;

            [JsonProperty(PropertyName = "LockedHour (DAY Only, Recommended=12.0)")]
            public float LockedHour = 12f;
        }

        private class WeatherControlSettings
        {
            [JsonProperty(PropertyName = "Mode (Clear, Overcast, RainHeavy, RainMild, Storm, Fog, Vanilla)")]
            public string Mode = "Clear";
        }

        private class PermissionSettings
        {
            [JsonProperty(PropertyName = "UseAdminOverridePermission")]
            public string UseAdminOverridePermission = DefaultAdminOverridePermission;
        }

        protected override void LoadDefaultConfig()
        {
            config = CreateDefaultConfig();
        }

        protected override void LoadConfig()
        {
            base.LoadConfig();

            try
            {
                var raw = Config.ReadObject<Dictionary<string, object>>();
                config = MigrateConfig(raw);
            }
            catch (Exception ex)
            {
                PrintWarning($"Config could not be used. Time and weather will run in VANILLA mode until the config is corrected and the plugin is reloaded. Reason: {ex.Message}");
                config = CreateDefaultConfig();
                config.TimeControl.Mode = 4;
                config.WeatherControl.Mode = "Vanilla";
            }
        }

        protected override void SaveConfig() => Config.WriteObject(config, true);

        private PluginConfig CreateDefaultConfig()
        {
            return new PluginConfig();
        }

        private PluginConfig MigrateConfig(Dictionary<string, object> raw)
        {
            var migrated = CreateDefaultConfig();

            if (raw == null)
                throw new JsonException("The config must contain a JSON object.");

            migrated.TimeControl.Mode = 4;
            migrated.WeatherControl.Mode = "Vanilla";

            var environment = GetMap(raw, "EnvironmentControl");
            if (environment != null)
                migrated.EnvironmentControl.Enabled = GetBool(environment, "Enabled", migrated.EnvironmentControl.Enabled);

            var time = GetMap(raw, "TimeControl");
            if (time != null)
            {
                migrated.TimeControl.Mode =
                    GetInt(time, "Mode (1=DAY, 2=NIGHT, 3=CUSTOM, 4=VANILLA)",
                    GetInt(time, "Mode", migrated.TimeControl.Mode));

                migrated.TimeControl.DayLengthMinutes =
                    GetInt(time, "DayLengthMinutes (Custom Only)",
                    GetInt(time, "DayLengthMinutes", migrated.TimeControl.DayLengthMinutes));

                migrated.TimeControl.NightLengthMinutes =
                    GetInt(time, "NightLengthMinutes (Custom Only)",
                    GetInt(time, "NightLengthMinutes", migrated.TimeControl.NightLengthMinutes));

                migrated.TimeControl.NightStartsAtHour =
                    GetFloat(time, "NightStartsAtHour (Custom Only, includes dusk)",
                    GetFloat(time, "NightStartsAtHour", migrated.TimeControl.NightStartsAtHour));

                migrated.TimeControl.DayStartsAtHour =
                    GetFloat(time, "DayStartsAtHour (Custom Only, includes dawn)",
                    GetFloat(time, "DayStartsAtHour", migrated.TimeControl.DayStartsAtHour));

                migrated.TimeControl.LockedHour =
                    GetFloat(time, "LockedHour (DAY Only, Recommended=12.0)",
                    GetFloat(time, "LockedHour (DAY/NIGHT Only, Recommended Day=12.0, Night=0.0)",
                    GetFloat(time, "LockedHour", migrated.TimeControl.LockedHour)));
            }

            var weather = GetMap(raw, "WeatherControl");
            if (weather != null)
            {
                migrated.WeatherControl.Mode =
                    GetString(weather, "Mode (Clear, Overcast, RainHeavy, RainMild, Storm, Fog, Vanilla)",
                    GetString(weather, "Mode (Clear, Overcast, Rain, Storm, Fog, Vanilla)",
                    GetString(weather, "Mode (Clear, Rain, Storm, Fog, Overcast, Vanilla)",
                    GetString(weather, "Mode", migrated.WeatherControl.Mode))));
            }

            var permissionsMap = GetMap(raw, "Permissions");
            if (permissionsMap != null)
            {
                migrated.Permissions.UseAdminOverridePermission =
                    GetString(permissionsMap, "UseAdminOverridePermission", migrated.Permissions.UseAdminOverridePermission);
            }

            NormalizeConfig(migrated);
            return migrated;
        }

        private void NormalizeConfig(PluginConfig cfg)
        {
            if (cfg.TimeControl.Mode < 1 || cfg.TimeControl.Mode > 4)
                throw new JsonException($"Unknown time mode {cfg.TimeControl.Mode}. Expected 1 to 4.");

            if (cfg.TimeControl.DayLengthMinutes < 1)
                cfg.TimeControl.DayLengthMinutes = 1;

            if (cfg.TimeControl.NightLengthMinutes < 1)
                cfg.TimeControl.NightLengthMinutes = 1;

            if (cfg.TimeControl.Mode == 3)
            {
                var night = cfg.TimeControl.NightStartsAtHour;
                var day = cfg.TimeControl.DayStartsAtHour;
                var difference = Math.Abs(night - day);
                if (!(night >= 0f && night < 24f && day >= 0f && day < 24f) ||
                    difference < 0.01f || difference > 23.99f)
                    throw new JsonException("CUSTOM mode needs two distinct phase boundaries in the range 0 to less than 24 hours.");
            }

            if (cfg.TimeControl.LockedHour < 0f)
                cfg.TimeControl.LockedHour = 0f;

            if (cfg.TimeControl.LockedHour > 24f)
                cfg.TimeControl.LockedHour = 24f;

            cfg.WeatherControl.Mode = NormalizeWeatherMode(cfg.WeatherControl.Mode);

            if (string.IsNullOrWhiteSpace(cfg.Permissions.UseAdminOverridePermission))
                cfg.Permissions.UseAdminOverridePermission = DefaultAdminOverridePermission;
        }

        private string NormalizeWeatherMode(string input)
        {
            if (string.IsNullOrWhiteSpace(input))
                throw new JsonException("Weather mode is empty.");

            string mode = input.Trim();

            if (mode.Equals("clear", StringComparison.OrdinalIgnoreCase)) return "Clear";
            if (mode.Equals("overcast", StringComparison.OrdinalIgnoreCase)) return "Overcast";
            if (mode.Equals("rain", StringComparison.OrdinalIgnoreCase)) return "RainHeavy";
            if (mode.Equals("rainheavy", StringComparison.OrdinalIgnoreCase)) return "RainHeavy";
            if (mode.Equals("rainmild", StringComparison.OrdinalIgnoreCase)) return "RainMild";
            if (mode.Equals("storm", StringComparison.OrdinalIgnoreCase)) return "Storm";
            if (mode.Equals("fog", StringComparison.OrdinalIgnoreCase)) return "Fog";
            if (mode.Equals("vanilla", StringComparison.OrdinalIgnoreCase)) return "Vanilla";

            throw new JsonException($"Unknown weather mode '{input}'.");
        }

        private Dictionary<string, object> GetMap(Dictionary<string, object> root, string key)
        {
            object value;
            if (!root.TryGetValue(key, out value))
                return null;

            var dict = value as Dictionary<string, object>;
            if (dict != null)
                return dict;

            var jObject = value as Newtonsoft.Json.Linq.JObject;
            if (jObject != null)
                return jObject.ToObject<Dictionary<string, object>>();

            throw new JsonException($"{key} must be a JSON object.");
        }

        private bool GetBool(Dictionary<string, object> map, string key, bool fallback)
        {
            object value;
            if (!map.TryGetValue(key, out value))
                return fallback;

            if (bool.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), out var result))
                return result;
            throw new JsonException($"{key} must be true or false.");
        }

        private int GetInt(Dictionary<string, object> map, string key, int fallback)
        {
            object value;
            if (!map.TryGetValue(key, out value))
                return fallback;

            if (int.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), NumberStyles.Integer,
                CultureInfo.InvariantCulture, out var result))
                return result;
            throw new JsonException($"{key} must be a whole number.");
        }

        private float GetFloat(Dictionary<string, object> map, string key, float fallback)
        {
            object value;
            if (!map.TryGetValue(key, out value))
                return fallback;

            if (float.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), NumberStyles.Float,
                CultureInfo.InvariantCulture, out var result) && !float.IsNaN(result) && !float.IsInfinity(result))
                return result;
            throw new JsonException($"{key} must be a finite number.");
        }

        private string GetString(Dictionary<string, object> map, string key, string fallback)
        {
            object value;
            if (!map.TryGetValue(key, out value))
                return fallback;

            if (value is string result)
                return result;
            throw new JsonException($"{key} must be text.");
        }

        private string GetTimeModeName(int mode)
        {
            switch (mode)
            {
                case 1: return "DAY";
                case 2: return "NIGHT";
                case 3: return "CUSTOM";
                case 4: return "VANILLA";
                default: return $"UNKNOWN({mode})";
            }
        }

        private bool IsForcedWeather()
        {
            return !string.Equals(config.WeatherControl.Mode, "Vanilla", StringComparison.OrdinalIgnoreCase);
        }

        private bool HasValidSky()
        {
            return TOD_Sky.Instance != null && TOD_Sky.Instance.Components != null && TOD_Sky.Instance.Components.Time != null;
        }

        private void Init()
        {
            config = config ?? CreateDefaultConfig();
            NormalizeConfig(config);
            RegisterConfiguredPermission();
        }

        private void OnServerInitialized()
        {
            ResolveRuntimeStrategy();

            if (runtimeStrategy == RuntimeStrategy.TrueWorldControl)
            {
                ApplyWorldControlState();
                StartWorldControlTimer();
            }

            if (IsForcedWeather())
            {
                EnsureConfiguredWeather();
                StartWeatherVerifyTimer();
            }

            LogRuntimeSummary();
        }

        private void Unload()
        {
            worldControlTimer?.Destroy();
            weatherVerifyTimer?.Destroy();

            RestoreOriginalTimeState();

            RestoreOriginalWeather();
        }

        private void ResolveRuntimeStrategy()
        {
            worldControlTimer?.Destroy();

            if (!config.EnvironmentControl.Enabled)
            {
                runtimeStrategy = RuntimeStrategy.NoControl;
                return;
            }

            if (config.TimeControl.Mode == 4)
            {
                runtimeStrategy = RuntimeStrategy.NoControl;
                return;
            }

            runtimeStrategy = RuntimeStrategy.TrueWorldControl;
        }

        private void LogRuntimeSummary()
        {
            Puts("[DayNightWeatherController]");
            Puts($"Strategy: {runtimeStrategy}");
            Puts($"Time Mode: {GetTimeModeName(config.TimeControl.Mode)}");
            Puts($"Weather Mode: {config.WeatherControl.Mode}");

            if (config.TimeControl.Mode == 3)
            {
                Puts($"Visible Night Window: {config.TimeControl.NightStartsAtHour:F2} to {config.TimeControl.DayStartsAtHour:F2}");
                Puts($"Configured Durations: Day {config.TimeControl.DayLengthMinutes}m, Night {config.TimeControl.NightLengthMinutes}m");
            }
        }

        private void StartWorldControlTimer()
        {
            worldControlTimer?.Destroy();
            float interval = config.TimeControl.Mode == 3 ? CustomCycleIntervalSeconds : WorldControlIntervalSeconds;
            worldControlTimer = timer.Every(interval, ApplyWorldControlState);
        }

        private void ApplyWorldControlState()
        {
            if (runtimeStrategy != RuntimeStrategy.TrueWorldControl || !HasValidSky())
                return;

            var timeComponent = TOD_Sky.Instance.Components.Time;

            CaptureOriginalTimeState(timeComponent);
            timeComponent.UseTimeCurve = false;
            timeComponent.ProgressTime = false;

            switch (config.TimeControl.Mode)
            {
                case 1:
                    TOD_Sky.Instance.Cycle.Hour = config.TimeControl.LockedHour;
                    ConVar.Env.time = config.TimeControl.LockedHour;
                    break;

                case 2:
                    TOD_Sky.Instance.Cycle.Hour = 0f;
                    ConVar.Env.time = 0f;
                    break;

                case 3:
                    ApplyCustomCycleState(timeComponent);
                    break;
            }
        }

        private void ApplyCustomCycleState(TOD_Time timeComponent)
        {
            var gameDate = TOD_Sky.Instance.Cycle.DateTime;
            double now = Time.realtimeSinceStartupAsDouble;
            if (currentPhase == CyclePhase.Unknown || gameDate != lastWrittenDate)
                StartCycleFrom(gameDate, now);

            while (now >= nextPhaseAt)
            {
                var nextPhase = currentPhase == CyclePhase.Day ? CyclePhase.Night : CyclePhase.Day;
                if (observedFirstPhaseBoundary && now < nextPhaseAt + PhaseDuration(nextPhase))
                {
                    double duration = now - lastPhaseObservedAt;
                    if (currentPhase == CyclePhase.Day)
                        lastCompletedDaySeconds = duration;
                    else
                        lastCompletedNightSeconds = duration;

                    Puts($"Completed {currentPhase} phase in {FormatDuration(duration)}.");
                }

                observedFirstPhaseBoundary = now < nextPhaseAt + PhaseDuration(nextPhase);
                lastPhaseObservedAt = now;
                phaseStartDate = phaseStartDate.AddHours(PhaseSpan(currentPhase));
                phaseStartedAt = nextPhaseAt;
                currentPhase = nextPhase;
                nextPhaseAt += PhaseDuration(currentPhase);
                Puts($"Entered {currentPhase} phase at server hour {phaseStartDate.TimeOfDay.TotalHours:F2}.");
            }

            double hoursPerSecond = PhaseSpan(currentPhase) / PhaseDuration(currentPhase);
            var targetDate = phaseStartDate.AddHours((now - phaseStartedAt) * hoursPerSecond);
            double elapsedHours = (targetDate - gameDate).TotalHours;
            if (elapsedHours > 0d)
                timeComponent.AddHours((float)elapsedHours, false);

            lastWrittenDate = TOD_Sky.Instance.Cycle.DateTime;
            timeComponent.DayLengthInMinutes = (float)(24d / hoursPerSecond / 60d);
        }

        private void StartCycleFrom(DateTime gameDate, double now)
        {
            var time = config.TimeControl;
            double hour = gameDate.TimeOfDay.TotalHours;
            double daySpan = PhaseSpan(CyclePhase.Day);
            double hoursFromDawn = (hour - time.DayStartsAtHour + 24d) % 24d;
            currentPhase = hoursFromDawn < daySpan ? CyclePhase.Day : CyclePhase.Night;

            double elapsedHours = currentPhase == CyclePhase.Day ? hoursFromDawn : hoursFromDawn - daySpan;
            double duration = PhaseDuration(currentPhase);
            phaseStartedAt = now - elapsedHours / PhaseSpan(currentPhase) * duration;
            phaseStartDate = gameDate.AddHours(-elapsedHours);
            nextPhaseAt = phaseStartedAt + duration;
            observedFirstPhaseBoundary = false;
        }

        private double PhaseSpan(CyclePhase phase)
        {
            var time = config.TimeControl;
            double nightSpan = (time.DayStartsAtHour - (double)time.NightStartsAtHour + 24d) % 24d;
            return phase == CyclePhase.Night ? nightSpan : 24d - nightSpan;
        }

        private double PhaseDuration(CyclePhase phase) =>
            (phase == CyclePhase.Day ? config.TimeControl.DayLengthMinutes : config.TimeControl.NightLengthMinutes) * 60d;

        private void CaptureOriginalTimeState(TOD_Time timeComponent)
        {
            if (controlledTime == timeComponent)
                return;

            RestoreOriginalTimeState();
            controlledTime = timeComponent;
            originalProgressTime = timeComponent.ProgressTime;
            originalUseTimeCurve = timeComponent.UseTimeCurve;
            originalDayLengthInMinutes = timeComponent.DayLengthInMinutes;
            currentPhase = CyclePhase.Unknown;
        }

        private void RestoreOriginalTimeState()
        {
            if (controlledTime == null)
                return;

            controlledTime.DayLengthInMinutes = originalDayLengthInMinutes;
            controlledTime.UseTimeCurve = originalUseTimeCurve;
            controlledTime.ProgressTime = originalProgressTime;
        }

        private string FormatDuration(double totalSeconds)
        {
            if (totalSeconds < 0d)
                return "not measured yet";

            TimeSpan duration = TimeSpan.FromSeconds(totalSeconds);
            return duration.TotalHours >= 1d
                ? $"{(int)duration.TotalHours}h {duration.Minutes}m {duration.Seconds}s"
                : $"{duration.Minutes}m {duration.Seconds}s";
        }

        private string BuildStatusMessage()
        {
            float serverHour = HasValidSky() ? TOD_Sky.Instance.Cycle.Hour : -1f;
            string phase = currentPhase.ToString();
            string elapsed = currentPhase == CyclePhase.Unknown
                ? "not available"
                : FormatDuration(Time.realtimeSinceStartupAsDouble - phaseStartedAt);

            string effectiveCycle = HasValidSky()
                ? TOD_Sky.Instance.Components.Time.DayLengthInMinutes.ToString("F2") + " minutes per 24 game hours"
                : "not available";

            return
                $"RuntimeStrategy: {runtimeStrategy}\n" +
                $"TimeMode: {GetTimeModeName(config.TimeControl.Mode)}\n" +
                $"WeatherMode: {config.WeatherControl.Mode}\n" +
                $"ServerHour: {serverHour:F2}\n" +
                $"CurrentPhase: {phase} (elapsed in phase: {elapsed})\n" +
                $"VisibleNightWindow: {config.TimeControl.NightStartsAtHour:F2} to {config.TimeControl.DayStartsAtHour:F2}\n" +
                $"ConfiguredDurations: Day {config.TimeControl.DayLengthMinutes}m, Night {config.TimeControl.NightLengthMinutes}m\n" +
                $"LastCompletedDay: {FormatDuration(lastCompletedDaySeconds)}\n" +
                $"LastCompletedNight: {FormatDuration(lastCompletedNightSeconds)}\n" +
                $"EffectiveCycleRate: {effectiveCycle}";
        }

        private void StartWeatherVerifyTimer()
        {
            weatherVerifyTimer?.Destroy();
            weatherVerifyTimer = timer.Every(WeatherVerifyIntervalSeconds, EnsureConfiguredWeather);
        }

        private void EnsureConfiguredWeather()
        {
            var climate = SingletonComponent<Climate>.Instance;
            if (climate == null || climate.WeatherOverrides == null || climate.WeatherPresets == null)
                return;

            var preset = Array.Find(climate.WeatherPresets, candidate =>
                candidate != null && string.Equals(candidate.name, config.WeatherControl.Mode, StringComparison.OrdinalIgnoreCase))
                ?? ConVar.Weather.GetWeatherPreset(config.WeatherControl.Mode);
            if (preset == null)
            {
                if (!warnedMissingWeatherPreset)
                    PrintWarning($"Weather preset '{config.WeatherControl.Mode}' is unavailable. Existing weather will be left in place.");
                warnedMissingWeatherPreset = true;
                return;
            }

            if (controlledClimate != climate)
            {
                RestoreOriginalWeather();
                controlledClimate = climate;
                originalForcedWeather = climate.ForcedWeather;
                originalWeatherOverrides = UnityEngine.Object.Instantiate(climate.WeatherOverrides);
            }

            if (WeatherMatches(climate, preset))
                return;

            climate.WeatherOverrides.Set(preset);
            climate.WeatherOverrides.SetVolumeCloudsConfigs(preset);
            climate.ForcedWeather = preset;
            appliedForcedWeather = preset;
            if (appliedWeatherOverrides != null)
                UnityEngine.Object.Destroy(appliedWeatherOverrides);
            appliedWeatherOverrides = UnityEngine.Object.Instantiate(climate.WeatherOverrides);
            ServerMgr.SendReplicatedVars("weather.");
        }

        private bool WeatherMatches(Climate climate, WeatherPreset preset)
        {
            var expected = appliedWeatherOverrides;
            var active = climate.WeatherOverrides;
            if (expected == null || climate.ForcedWeather != preset)
                return false;

            // Rust's report covers the core weather values. Compare the additional fields that its preset loader sets.
            return active.ToString() == expected.ToString() &&
                active.VolumeCloudsAtmosphericHaze == expected.VolumeCloudsAtmosphericHaze &&
                active.VolumeCloudsSunColorScale == expected.VolumeCloudsSunColorScale &&
                active.VolumeCloudsMoonColorScale == expected.VolumeCloudsMoonColorScale &&
                active.VolumeCloudsSkyOcclusion == expected.VolumeCloudsSkyOcclusion &&
                active.AridFogMults.Equals(expected.AridFogMults) &&
                active.TemperateFogMults.Equals(expected.TemperateFogMults) &&
                active.TundraFogMults.Equals(expected.TundraFogMults) &&
                active.ArcticFogMults.Equals(expected.ArcticFogMults) &&
                active.OverrideCloudConfig == expected.OverrideCloudConfig &&
                (active.VolumeCloudsConfigs ?? Array.Empty<VolumeCloudsConfig>())
                    .SequenceEqual(expected.VolumeCloudsConfigs ?? Array.Empty<VolumeCloudsConfig>());
        }

        private void RestoreOriginalWeather()
        {
            if (originalWeatherOverrides == null)
                return;

            if (controlledClimate != null && controlledClimate.WeatherOverrides != null &&
                WeatherMatches(controlledClimate, appliedForcedWeather))
            {
                var overrides = controlledClimate.WeatherOverrides;
                overrides.Set(originalWeatherOverrides);
                overrides.VolumeCloudsConfigs = originalWeatherOverrides.VolumeCloudsConfigs;
                overrides.OverrideCloudConfig = originalWeatherOverrides.OverrideCloudConfig;
                controlledClimate.ForcedWeather = originalForcedWeather;
                ServerMgr.SendReplicatedVars("weather.");
            }

            UnityEngine.Object.Destroy(originalWeatherOverrides);
            if (appliedWeatherOverrides != null)
                UnityEngine.Object.Destroy(appliedWeatherOverrides);
            originalWeatherOverrides = null;
            appliedForcedWeather = null;
            appliedWeatherOverrides = null;
        }

        private void RegisterConfiguredPermission()
        {
            string perm = config != null && !string.IsNullOrWhiteSpace(config.Permissions.UseAdminOverridePermission)
                ? config.Permissions.UseAdminOverridePermission
                : DefaultAdminOverridePermission;

            permission.RegisterPermission(perm, this);
        }

        private bool HasAdminOverrideAccess(BasePlayer player)
        {
            if (player == null)
                return false;

            string perm = config.Permissions.UseAdminOverridePermission;
            if (string.IsNullOrWhiteSpace(perm))
                perm = DefaultAdminOverridePermission;

            return permission.UserHasPermission(player.UserIDString, perm);
        }

        private bool RequireAdminOverrideAccess(BasePlayer player)
        {
            if (HasAdminOverrideAccess(player))
                return true;

            SendReply(player, "You do not have permission to use this command.");
            return false;
        }

        [ChatCommand("day")]
        private void CmdDay(BasePlayer player, string command, string[] args)
        {
            if (CanSetPersonalTime(player))
                SendPersonalTime(player, 12f);
        }

        [ChatCommand("night")]
        private void CmdNight(BasePlayer player, string command, string[] args)
        {
            if (CanSetPersonalTime(player))
                SendPersonalTime(player, 0f);
        }

        [ChatCommand("time")]
        private void CmdTime(BasePlayer player, string command, string[] args)
        {
            if (!CanSetPersonalTime(player))
                return;

            float hour;
            if (args == null || args.Length != 1 ||
                !float.TryParse(args[0], NumberStyles.Float, CultureInfo.InvariantCulture, out hour) ||
                float.IsNaN(hour) || hour < 0f || hour > 24f)
            {
                SendReply(player, "Usage: /time <0-24> (for example, /time 18.5).");
                return;
            }

            SendPersonalTime(player, hour == 24f ? 0f : hour);
        }

        [ChatCommand("realtime")]
        private void CmdRealtime(BasePlayer player, string command, string[] args)
        {
            if (CanSetPersonalTime(player))
                SendPersonalTime(player, -1f);
        }

        [ChatCommand("resettime")]
        private void CmdResetTime(BasePlayer player, string command, string[] args)
        {
            CmdRealtime(player, command, args);
        }

        private bool CanSetPersonalTime(BasePlayer player)
        {
            var connection = player?.net?.connection;
            if (connection == null || !player.IsConnected)
                return false;

            if (connection.authLevel >= 1)
                return true;

            SendReply(player, "Personal time commands require Rust admin access.");
            return false;
        }

        private void SendPersonalTime(BasePlayer player, float hour)
        {
            string hourArgument = hour.ToString(CultureInfo.InvariantCulture);
            player.SendConsoleCommand("admintime", hourArgument);
            SendReply(player, $"Requested personal time. If your view does not change, use F1: admintime {hourArgument}");
        }

        [ChatCommand("envstatus")]
        private void CmdEnvStatus(BasePlayer player, string command, string[] args)
        {
            if (!RequireAdminOverrideAccess(player))
                return;

            SendReply(player, BuildStatusMessage());
        }

        [ConsoleCommand("dnwc.status")]
        private void CmdConsoleStatus(ConsoleSystem.Arg arg)
        {
            if (arg.Connection != null && arg.Connection.authLevel < 2)
            {
                arg.ReplyWith("You do not have permission to use this command.");
                return;
            }

            arg.ReplyWith(BuildStatusMessage());
        }
    }
}


