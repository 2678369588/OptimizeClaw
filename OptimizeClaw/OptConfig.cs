using System;
using System.IO;
using UnityEngine;

namespace OptimizeClaw
{
    [Serializable]
    public sealed class OptSettings
    {
        public string preset = "均衡";
        public bool adaptive = true;
        public float adaptiveTargetFps = 55f;
        public int aiStrideMin = 2;
        public int aiStrideBase = 2;
        public int aiStrideMax = 4;

        public bool aiThrottle = true;
        public bool decisionThrottle = true;
        public bool exemptKings = true;
        public bool jobSkipTuning = true;
        public int jobSkipB3 = 12;

        public bool nameplateThrottle = true;
        public bool minimapThrottle = true;
        public float minimapHz = 10f;
        public bool audioThrottle = true;
        public bool nativeBench = true;
        public bool debugCleanup = true;
        public bool smartGc = true;

        // 0=保持游戏默认, 60, 120, 144, -1 无上限（另映射为 4）
        public int fpsCapMode = 0;

        public bool showHud = false;
        public int fontSize = 14;
        // 界面语言：zh（默认）/ en；只影响显示文本，内部预设键与自检结果规范值不变
        public string language = "zh";

        // 窗口与入口按钮位置（-1 表示尚未初始化）
        public float winX = -1f, winY = -1f;
        public float btnX = -1f, btnY = -1f;
    }

    [Serializable]
    public sealed class LastBenchCache
    {
        public string summaryMarkdown = "";
        public string timeUtc = "";
        public float vanillaFps;
        public float optFps;
        public float vanillaSimMsFrame;
        public float optSimMsFrame;
        public float vanillaMsTick;
        public float optMsTick;
        public float aiSkipPercent;
        public int simTicksA;
        public int simTicksB;
        public string worldName = "";
        public string speedId = "";
    }

    public static class OptConfig
    {
        public static OptSettings S = new OptSettings();
        public static string RootDir = "";
        public static string ConfigPath = "";
        public static string BenchCachePath = "";

        public static int OriginalTargetFrameRate = -2;
        public static int OriginalVSync = -1;
        private static bool _fpsApplied;
        private static float _saveDue = -1f;
        public static LastBenchCache LastBench = new LastBenchCache();

        public static void InitDirs()
        {
            string gameRoot = null;
            try
            {
                gameRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            }
            catch { }
            if (string.IsNullOrEmpty(gameRoot)) gameRoot = Directory.GetCurrentDirectory();
            RootDir = Path.Combine(gameRoot, "OptimizeClaw");
            Directory.CreateDirectory(RootDir);
            ConfigPath = Path.Combine(RootDir, "config.json");
            BenchCachePath = Path.Combine(RootDir, "last_benchmark.json");
        }

        public static void Load()
        {
            InitDirs();
            try
            {
                if (File.Exists(ConfigPath))
                    JsonUtility.FromJsonOverwrite(File.ReadAllText(ConfigPath), S);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[OptimizeClaw] 配置读取失败，使用默认值：" + ex.Message);
            }
            Clamp();
            if (OriginalTargetFrameRate == -2)
            {
                OriginalTargetFrameRate = Application.targetFrameRate;
                OriginalVSync = QualitySettings.vSyncCount;
            }
            ApplyFpsCap();

            try
            {
                if (File.Exists(BenchCachePath))
                {
                    var c = JsonUtility.FromJson<LastBenchCache>(File.ReadAllText(BenchCachePath));
                    if (c != null && !string.IsNullOrEmpty(c.summaryMarkdown)) LastBench = c;
                }
            }
            catch { }
        }

        public static void Clamp()
        {
            string lang = (S.language ?? "zh").Trim().ToLowerInvariant();
            S.language = (lang == "en" || lang == "english") ? "en" : "zh";
            S.fontSize = Mathf.Clamp(S.fontSize, 11, 24);
            S.aiStrideMin = Mathf.Clamp(S.aiStrideMin, 2, 6);
            S.aiStrideBase = Mathf.Clamp(S.aiStrideBase, S.aiStrideMin, 6);
            S.aiStrideMax = Mathf.Clamp(S.aiStrideMax, Mathf.Max(S.aiStrideBase, 2), 6);
            S.jobSkipB3 = Mathf.Clamp(S.jobSkipB3, 5, 40);
            S.minimapHz = Mathf.Clamp(S.minimapHz, 2f, 60f);
            S.adaptiveTargetFps = Mathf.Clamp(S.adaptiveTargetFps, 25f, 120f);
        }

        public static void Save()
        {
            Clamp();
            try
            {
                string tmp = ConfigPath + ".tmp";
                File.WriteAllText(tmp, JsonUtility.ToJson(S, true));
                File.Copy(tmp, ConfigPath, true);
                File.Delete(tmp);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[OptimizeClaw] 配置写入失败：" + ex.Message);
            }
        }

        public static void SaveBenchCache(LastBenchCache c)
        {
            LastBench = c;
            try
            {
                string tmp = BenchCachePath + ".tmp";
                File.WriteAllText(tmp, JsonUtility.ToJson(c, true));
                File.Copy(tmp, BenchCachePath, true);
                File.Delete(tmp);
            }
            catch { }
        }

        public static void MarkDirty()
        {
            _saveDue = Time.realtimeSinceStartup + 0.8f;
        }

        public static void TickSave()
        {
            if (_saveDue > 0f && Time.realtimeSinceStartup >= _saveDue)
            {
                _saveDue = -1f;
                Save();
                ApplyFpsCap();
            }
        }

        public static void ApplyPreset(string name)
        {
            if (name == "原版基准")
            {
                S.preset = "原版基准";
                S.adaptive = false;
                S.aiThrottle = false;
                S.decisionThrottle = false;
                S.jobSkipTuning = false;
                S.nameplateThrottle = false;
                S.minimapThrottle = false;
                S.audioThrottle = false;
                S.debugCleanup = false;
                S.smartGc = false;
            }
            else if (name == "极限减压")
            {
                S.preset = "极限减压";
                S.adaptive = false;
                S.aiThrottle = true;
                S.aiStrideBase = 3;
                S.decisionThrottle = true;
                S.jobSkipTuning = true;
                S.jobSkipB3 = 22;
                S.nameplateThrottle = true;
                S.minimapThrottle = true;
                S.minimapHz = 8f;
                S.audioThrottle = true;
                S.debugCleanup = true;
                S.smartGc = true;
            }
            else
            {
                S.preset = "均衡";
                S.adaptive = true;
                S.aiThrottle = true;
                S.aiStrideBase = 2;
                S.aiStrideMin = 2;
                S.aiStrideMax = 4;
                S.decisionThrottle = true;
                S.jobSkipTuning = true;
                S.jobSkipB3 = 12;
                S.nameplateThrottle = true;
                S.minimapThrottle = true;
                S.minimapHz = 10f;
                S.audioThrottle = true;
                S.debugCleanup = true;
                S.smartGc = true;
            }
            RuntimeState.AiStrideAdaptive = S.aiStrideBase;
            Save();
            JobTuner.Sync();
            DebugCleaner.Sync();
            if (name == "原版基准") DebugCleaner.RestoreAll();
        }

        // 纯规则：给定 fpsCapMode 计算目标帧率（0=游戏默认，1=60，2=120，3=144，4=无上限-1）
        public static int DesiredTargetFps(int mode, int originalFps)
        {
            switch (mode)
            {
                case 1: return 60;
                case 2: return 120;
                case 3: return 144;
                case 4: return -1;
                default: return originalFps;
            }
        }

        // Unity 在 vSyncCount > 0 时会忽略 targetFrameRate（锁在显示器刷新率或其约数）。
        // 只有玩家显式选择了帧率档位（1..4）时才接管 vSync；保持默认（0）不动 vSync。
        public static bool WantsExplicitVSyncOverride(int mode)
        {
            return mode >= 1 && mode <= 4;
        }

        public static void ApplyFpsCap()
        {
            try
            {
                if (OriginalTargetFrameRate == -2)
                {
                    OriginalTargetFrameRate = Application.targetFrameRate;
                    OriginalVSync = QualitySettings.vSyncCount;
                }
                int desired = DesiredTargetFps(S.fpsCapMode, OriginalTargetFrameRate);
                if (WantsExplicitVSyncOverride(S.fpsCapMode))
                {
                    if (QualitySettings.vSyncCount != 0) QualitySettings.vSyncCount = 0;
                }
                else if (OriginalVSync >= 0 && QualitySettings.vSyncCount != OriginalVSync)
                {
                    QualitySettings.vSyncCount = OriginalVSync;
                }
                if (Application.targetFrameRate != desired) Application.targetFrameRate = desired;
                _fpsApplied = true;
            }
            catch { _fpsApplied = false; }
        }

        public static void RestoreSystemSettings()
        {
            try
            {
                if (_fpsApplied && OriginalTargetFrameRate != -2)
                    Application.targetFrameRate = OriginalTargetFrameRate;
                if (OriginalVSync >= 0 && QualitySettings.vSyncCount != OriginalVSync)
                    QualitySettings.vSyncCount = OriginalVSync;
            }
            catch { }
        }

        public static string FpsCapLabel()
        {
            switch (S.fpsCapMode)
            {
                case 1: return "60";
                case 2: return "120";
                case 3: return "144";
                case 4: return Loc.T("无上限", "Unlimited");
                default: return Loc.T("保持游戏默认(", "Default (") + OriginalTargetFrameRate + ")";
            }
        }

        // ---------- 有效参数（基准测试的“原版阶段”统一归零） ----------
        public static int EffAiStride
        {
            get
            {
                if (BenchmarkRunner.VanillaOverride || !S.aiThrottle) return 1;
                if (S.adaptive) return Mathf.Clamp(RuntimeState.AiStrideAdaptive, S.aiStrideMin, S.aiStrideMax);
                return S.aiStrideBase;
            }
        }

        public static int EffDecisionStride
        {
            get
            {
                if (BenchmarkRunner.VanillaOverride || !S.decisionThrottle) return 1;
                if (S.adaptive) return Mathf.Clamp(RuntimeState.AiStrideAdaptive, S.aiStrideMin, S.aiStrideMax);
                return S.aiStrideBase;
            }
        }

        // -1 表示恢复原值、不调度
        public static int EffJobSkipB3
        {
            get { return (BenchmarkRunner.VanillaOverride || !S.jobSkipTuning) ? -1 : S.jobSkipB3; }
        }

        public static bool EffNameplateThrottle { get { return !BenchmarkRunner.VanillaOverride && S.nameplateThrottle; } }
        public static float EffMinimapInterval
        {
            get { return (BenchmarkRunner.VanillaOverride || !S.minimapThrottle) ? 0f : 1f / Mathf.Max(2f, S.minimapHz); }
        }
        public static bool EffDebugCleanup { get { return !BenchmarkRunner.VanillaOverride && S.debugCleanup; } }
        public static bool EffSmartGc { get { return !BenchmarkRunner.VanillaOverride && S.smartGc; } }
        public static bool EffAudioThrottle { get { return !BenchmarkRunner.VanillaOverride && S.audioThrottle; } }
    }

    public static class RuntimeState
    {
        public static int AiStrideAdaptive = 2;
        public static float NextAdaptiveCheck = 0f;
        public static float LastAdaptiveChangeTime = -100f;
        public static string AdaptiveNote = "初始";
        // 0=初始, 1=上调, 2=回落（用于切换语言后即时重算显示文本）
        public static int AdaptiveNoteKind = 0;
    }
}
