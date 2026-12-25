using System;
using System.IO;
using UnityEngine;

namespace OptimizeClaw
{
    [Serializable]
    public sealed class StatusSnapshot
    {
        public string time = "";
        public string version = "1.2.0";
        public string preset = "";
        public string language = "zh";
        public int patchesOk;
        public int patchesFail;
        public bool gameLoaded;
        public string worldName = "";
        public bool paused;
        public bool loading;
        public int aliveUnits;
        public float year;
        public float avgFps;
        public float avgFrameMs;
        public float p95FrameMs;
        public float p99FrameMs;
        public float simMsPerFrame;
        public float simMsPerTick;
        public float simShareOfFramePct;
        public int effAiStride;
        public int effDecisionStride;
        public int adaptiveStride;
        public long aiCheckedTotal;
        public long aiSkippedTotal;
        public float aiSkipWindowPct;
        public string jobStatus = "";
        public int jobTunedCount;
        public bool saveGuardActive;
        public int saveGuardBlocked;
        public bool benchmarkRunning;
        public string benchmarkStatus = "";
        public string profilerStatus = "";
        public bool windowOpen;
        public string lastSelfTest = "";
        public float mainThreadMs;
        public float renderThreadMs;
        public float gcAllocKb;
        public int vSync;
        public int targetFps;
        public long audioSkippedTotal;
        public float musicBoxMs;
        public string topSystems = "";
    }

    public class OptimizeHost : MonoBehaviour
    {
        public static OptimizeHost Instance = null;
        public static bool WindowOpen = false;

        private bool _shutDown = false;
        private float _nextTriggerCheck = 0f;
        private float _nextStatusWrite = 0f;
        private float _nextSmartGc = 0f;
        private float _profAutoInstallAt = 0f;
        private bool _profInstalled = false;
        private float _autoSelfTestAt = -1f;
        private bool _autoSelfTestDone = false;
        private int _f10LastFrame = -1;

        public static void Bootstrap()
        {
            if (Instance != null) return;
            var go = new GameObject("OptimizeClawHost");
            UnityEngine.Object.DontDestroyOnLoad(go);
            Instance = go.AddComponent<OptimizeHost>();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            DontDestroyOnLoad(gameObject);

            try
            {
                OptConfig.Load();
                RuntimeState.AiStrideAdaptive = OptConfig.S.aiStrideBase;
                DebugCleaner.InitResolve();
                Metrics.Init();
                PatchHub.Install();
                OptConfig.ApplyFpsCap();

                OptimizePanel.InitRects();

                _profAutoInstallAt = Time.realtimeSinceStartup + 8f;
                _autoSelfTestAt = Time.realtimeSinceStartup + 16f;
                Debug.Log("[OptimizeClaw] Host 初始化完成 · 预设=" + OptConfig.S.preset + " · 数据目录=" + OptConfig.RootDir);
            }
            catch (Exception ex)
            {
                Debug.LogError("[OptimizeClaw] Awake 异常：" + ex.Message + "\n" + ex.StackTrace);
            }
        }

        private void Update()
        {
            try
            {
                float dt = Time.unscaledDeltaTime;
                Metrics.OnFrame(dt);
                BenchmarkRunner.OnFrame(dt);
                BenchmarkRunner.Tick();
                OptConfig.TickSave();
                ModProfiler.Tick();
                try { GameBench.Tick(); } catch { }

                JobTuner.Tick(false);
                DebugCleaner.Tick();
                Metrics.AdaptiveStep();

                float now = Time.realtimeSinceStartup;
                if (now >= _nextSmartGc)
                {
                    _nextSmartGc = now + 1f;
                    SmartGc.Tick();
                }

                if (!_profInstalled && now >= _profAutoInstallAt)
                {
                    _profInstalled = true;
                    ModProfiler.EnsureInstalled();
                }
                if (!_autoSelfTestDone && _autoSelfTestAt > 0f && now >= _autoSelfTestAt)
                {
                    _autoSelfTestDone = true;
                    try { SelfTester.RunAll(); } catch (Exception ex) { Debug.LogWarning(ex); }
                }

                OptimizePanel.TickPointer();
                PollTriggers();

                if (now >= _nextStatusWrite)
                {
                    _nextStatusWrite = now + 2f;
                    WriteStatus();
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[OptimizeClaw] Update 异常：" + ex.Message);
            }
        }

        private void LateUpdate()
        {
            try { BenchmarkRunner.PinCamera(); } catch { }
        }

        private void OnGUI()
        {
            try
            {
                var e = Event.current;
                if (e != null && e.type == EventType.KeyDown && e.keyCode == KeyCode.F10 && Time.frameCount != _f10LastFrame)
                {
                    _f10LastFrame = Time.frameCount;
                    WindowOpen = !WindowOpen;
                    e.Use();
                }
                OptimizePanel.OnGui();
            }
            catch (Exception ex)
            {
                if (Time.frameCount % 300 == 0)
                    Debug.LogWarning("[OptimizeClaw] OnGUI 异常：" + ex.Message);
            }
        }

        private void PollTriggers()
        {
            float now = Time.realtimeSinceStartup;
            if (now < _nextTriggerCheck) return;
            _nextTriggerCheck = now + 1.2f;

            TryTrigger("_bench.on", delegate(string content)
            {
                if (BenchmarkRunner.Running) return;
                try { File.Delete(Path.Combine(OptConfig.RootDir, "_bench.done")); } catch { }
                BenchmarkRunner.ParseAndStartFile(content);
            });

            TryTrigger("_selftest.on", delegate(string content)
            {
                SelfTester.RunAll();
                try { File.WriteAllText(Path.Combine(OptConfig.RootDir, "_selftest.done"), DateTime.Now.ToString("HH:mm:ss") + " done"); } catch { }
            });

            TryTrigger("_prof.on", delegate(string content)
            {
                float sec = 10f;
                if (!string.IsNullOrEmpty(content))
                {
                    foreach (var tok in content.Split(new[] { ' ', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        int eq = tok.IndexOf('=');
                        if (eq > 0 && tok.Substring(0, eq) == "seconds")
                            float.TryParse(tok.Substring(eq + 1), out sec);
                    }
                }
                sec = Mathf.Clamp(sec, 3f, 60f);
                ModProfiler.StartWindow(sec, "manual");
            });

            TryTrigger("_panel.on", delegate(string content)
            {
                int t = 0;
                if (!string.IsNullOrEmpty(content)) int.TryParse(content.Trim(), out t);
                WindowOpen = true;
                OptimizePanel.OpenTab(t);
            });

            TryTrigger("_preset.on", delegate(string content)
            {
                string p = (content ?? "").Trim();
                if (p != "原版基准" && p != "极限减压") p = "均衡";
                OptConfig.ApplyPreset(p);
                try { File.WriteAllText(Path.Combine(OptConfig.RootDir, "_preset.done"), p); } catch { }
            });

            TryTrigger("_lang.on", delegate(string content)
            {
                Loc.SetLanguage((content ?? "").Trim(), true);
                try { File.WriteAllText(Path.Combine(OptConfig.RootDir, "_lang.done"), OptConfig.S.language); } catch { }
            });
        }

        private static void TryTrigger(string fileName, Action<string> action)
        {
            try
            {
                string p = Path.Combine(OptConfig.RootDir, fileName);
                if (!File.Exists(p)) return;
                string content = "";
                using (var fs = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var sr = new StreamReader(fs))
                    content = sr.ReadToEnd();
                try { File.Delete(p); } catch { }
                action(content);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[OptimizeClaw] 触发器处理失败 " + fileName + "：" + ex.Message);
            }
        }

        public static int AliveCountSafe()
        {
            try { return MapBox.instance != null && MapBox.instance.units != null && MapBox.instance.units.units_only_alive != null ? MapBox.instance.units.units_only_alive.Count : 0; }
            catch { return 0; }
        }

        public static string WorldNameSafe()
        {
            try { var st = GameRefs.Stats(); return st != null ? st.name : ""; }
            catch { return ""; }
        }

        public static float YearSafe()
        {
            try
            {
                var st = GameRefs.Stats();
                return st != null ? Mathf.Max((float)st.history_current_year, (float)(st.world_time / 60.0)) : -1f;
            }
            catch { return -1f; }
        }

        private void WriteStatus()
        {
            try
            {
                bool loaded = false, paused = false, loading = false;
                try { loaded = Config.game_loaded; paused = Config.paused; loading = SmoothLoader.isLoading(); } catch { }

                string selfTestSummary = "";
                if (SelfTester.LastRows != null && SelfTester.LastRows.Count > 0)
                {
                    int pass = 0, fail = 0, skip = 0;
                    foreach (var r in SelfTester.LastRows)
                    {
                        if (r.Result == "通过") pass++;
                        else if (r.Result == "失败") fail++;
                        else skip++;
                    }
                    selfTestSummary = "通过 " + pass + " / 失败 " + fail + " / 跳过 " + skip;
                }

                string profStatus = ModProfiler.Active ? ("采样中 " + ModProfiler.RemainingSeconds.ToString("0.0") + "s") : ("已挂接 " + ModProfiler.PatchedMethodsCount + " 方法，空闲");
                var s = new StatusSnapshot
                {
                    time = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                    preset = OptConfig.S.preset,
                    language = OptConfig.S.language,
                    patchesOk = PatchHub.OkCount,
                    patchesFail = PatchHub.FailCount,
                    gameLoaded = loaded,
                    worldName = WorldNameSafe(),
                    paused = paused,
                    loading = loading,
                    aliveUnits = AliveCountSafe(),
                    year = YearSafe(),
                    avgFps = Metrics.AvgFps,
                    avgFrameMs = Metrics.AvgFrameMs,
                    p95FrameMs = Metrics.P95FrameMs,
                    p99FrameMs = Metrics.P99FrameMs,
                    simMsPerFrame = Metrics.SimMsPerFrame,
                    simMsPerTick = Metrics.SimMsPerTick,
                    simShareOfFramePct = Metrics.SimShareOfFrame * 100f,
                    effAiStride = OptConfig.EffAiStride,
                    effDecisionStride = OptConfig.EffDecisionStride,
                    adaptiveStride = RuntimeState.AiStrideAdaptive,
                    aiCheckedTotal = Metrics.AiCheckedTotal,
                    aiSkippedTotal = Metrics.AiSkippedTotal,
                    aiSkipWindowPct = Metrics.AiSkipPercentWindow,
                    jobStatus = JobTuner.StatusText,
                    jobTunedCount = JobTuner.TunedCount,
                    saveGuardActive = SaveGuard.Active,
                    saveGuardBlocked = SaveGuard.BlockedCount,
                    benchmarkRunning = BenchmarkRunner.Running,
                    benchmarkStatus = BenchmarkRunner.StatusText,
                    profilerStatus = profStatus,
                    windowOpen = WindowOpen,
                    lastSelfTest = selfTestSummary,
                    mainThreadMs = GameBench.MainThreadMs,
                    renderThreadMs = GameBench.RenderThreadMs,
                    gcAllocKb = GameBench.GcAllocKb,
                    vSync = QualitySettings.vSyncCount,
                    targetFps = Application.targetFrameRate,
                    audioSkippedTotal = AudioGate.SkippedTotal,
                    musicBoxMs = GameBench.MusicBoxMs,
                    topSystems = GameBench.ShortSummary(6)
                };
                string path = Path.Combine(OptConfig.RootDir, "status.json");
                string tmp = path + ".tmp";
                File.WriteAllText(tmp, JsonUtility.ToJson(s, true));
                File.Copy(tmp, path, true);
                File.Delete(tmp);
            }
            catch { }
        }

        public void OnApplicationQuit()
        {
            Shutdown();
        }

        private void OnDestroy()
        {
            Shutdown();
        }

        public static void ShutdownAll()
        {
            if (Instance != null) Instance.Shutdown();
        }

        private void Shutdown()
        {
            if (_shutDown) return;
            _shutDown = true;
            try
            {
                BenchmarkRunner.AbortForShutdown();
                OptConfig.Save();
                OptConfig.RestoreSystemSettings();
                JobTuner.RestoreAll();
                DebugCleaner.RestoreAll();
                GameBench.RestoreBench();
                PatchHub.UnpatchAll();
                Debug.Log("[OptimizeClaw] 已卸载补丁并恢复全部游戏参数");
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[OptimizeClaw] Shutdown 异常：" + ex.Message);
            }
        }
    }
}
