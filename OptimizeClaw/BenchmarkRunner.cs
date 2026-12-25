using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEngine;

namespace OptimizeClaw
{
    [Serializable]
    public sealed class PhaseStat
    {
        public string label = "";
        public float wallSec;
        public int frames;
        public float avgFps;
        public float avgFrameMs;
        public float p95FrameMs;
        public float p99FrameMs;
        public float simMsPerFrame;
        public long simTicks;
        public float simMsPerTick;
        public float aiSkipPct;
        public int gc0, gc1, gc2;
        public long memMbStart, memMbEnd;
        public int aliveUnits;
        public float musicBoxMs;
        public float panelMs;
        public float lightRendererMs;
        public float nameplatesMs;
        public float simBoxMs;
        public float spriteMs;
    }

    [Serializable]
    public sealed class BenchReportData
    {
        public string time = "";
        public string worldName = "";
        public string saveSlot = "";
        public string speedId = "";
        public float speedMultiplier = 1f;
        public float phaseSeconds = 10f;
        public int aliveUnitsStart;
        public int citiesStart;
        public int warsStart;
        public string bProfileSummary = "";
        public string bPresetKey = "";
        public bool bAdaptive;
        public int bAiStrideBase;
        public int bJobSkipB3;
        public bool bNameplate;
        public string bMinimapText = "";
        public bool bAudio;
        public PhaseStat a1;
        public PhaseStat b;
        public PhaseStat a2;
        public float vanillaAvgFps;
        public float optFpsGainPct;
        public float vanillaAvgFrameMs;
        public float optAvgFrameMs;
        public float frameMsChangePct;
        public float vanillaSimMsPerFrame;
        public float optSimMsPerFrame;
        public float simMsFrameChangePct;
        public float vanillaMsPerTick;
        public float optMsPerTick;
        public float simMsTickChangePct;
        public float avgAiSkipPct;
        public string stabilityNote = "";
    }

    public static class BenchmarkRunner
    {
        public static bool VanillaOverride = false;
        public static bool Running = false;
        public static string StatusText = "Idle";
        public static string LastError = "";
        public static BenchReportData LastReport = null;
        public static string ReportPath = "";

        private static string _saveSlot = "save2";
        private static float _phaseSeconds = 10f;
        private static string _speedId = "x5";
        private static bool _quitWhenDone = false;

        private static int _stage = 0; // 0 空闲, 1 读档中, 2 环境稳定, 3 阶段测量, 4 收尾
        private static int _phaseIndex = 0;
        private static float _stageDeadline;
        private static float _warmEnd;
        private static float _phaseEnd;
        private static float _measureStart;
        private static bool _measuring = false;
        private static readonly List<float> _frames = new List<float>(4096);

        private static PhaseStat _s0, _s1, _s2;
        private static long _aiChk0, _aiSkip0;
        private static int _gc00, _gc10, _gc20;
        private static long _memStart;

        private static bool _origRunInBg;
        private static bool _origCfgPaused;
        private static bool _origMapPaused;
        private static WorldTimeScaleAsset _origSpeed;
        private static WorldTimeScaleAsset _benchSpeedAsset;
        private static MapStats _mapStatsBefore;
        private static string _worldNameBefore = "";
        private static float _loadStartTime;
        private static string _mapStatsObjLoadedName = "";

        private static Vector3 _lockCamPos;
        private static bool _camLockActive;
        private static float _lockCamOrtho;
        private static FieldInfo _targetZoomField;

        public static void StartFromUi(string saveSlot, float phaseSeconds, string speedId, bool quitWhenDone)
        {
            Start(new Dictionary<string, string>
            {
                { "save", string.IsNullOrEmpty(saveSlot) ? "current" : saveSlot },
                { "seconds", ((int)phaseSeconds).ToString() },
                { "speed", string.IsNullOrEmpty(speedId) ? "x5" : speedId },
                { "quit", quitWhenDone ? "1" : "0" }
            });
        }

        public static bool Start(Dictionary<string, string> opts)
        {
            if (Running) return false;
            string save = Opt(opts, "save", "save2");
            float seconds = ParseFloat(Opt(opts, "seconds", "10"), 10f);
            seconds = Mathf.Clamp(seconds, 5f, 60f);
            string speed = Opt(opts, "speed", "x5");
            bool quit = Opt(opts, "quit", "0") == "1";

            _saveSlot = save;
            _phaseSeconds = seconds;
            _speedId = speed;
            _quitWhenDone = quit;
            LastError = "";
            StatusText = Loc.T("准备基准环境…", "Preparing benchmark environment...");
            try { string doneP = Path.Combine(OptConfig.RootDir, "_bench.done"); if (File.Exists(doneP)) File.Delete(doneP); } catch { }
            Debug.Log("[OptimizeClaw] 基准启动：save=" + save + " seconds=" + seconds + " speed=" + speed + " quit=" + quit);

            try
            {
                _origRunInBg = Application.runInBackground;
                Application.runInBackground = true; // 后台窗口也照常渲染与模拟
                _origCfgPaused = Config.paused;
                _origMapPaused = MapBox.instance != null && GameRefs.GetMapPaused(MapBox.instance);
                _origSpeed = Config.time_scale_asset;

                // 立即上存档写盘锁，在调读档之前就拦截一切自动存档与保存
                SaveGuard.Active = true;
                SaveGuard.Reason = Loc.T("OptimizeClaw 基准测试中，禁止写入任何存档/自动存档/删档",
                                         "OptimizeClaw benchmark running: all save / autosave / delete writes are blocked");
                SaveGuard.BlockedCount = 0;
                Running = true;
                try { ModProfiler.EnsureInstalled(); if (!ModProfiler.Active) ModProfiler.StartWindow(seconds * 3f + 180f, "benchmark"); } catch { }

                _mapStatsBefore = MapBox.instance != null ? GameRefs.Stats() : null;
                _worldNameBefore = MapBox.instance != null && GameRefs.Stats() != null ? GameRefs.Stats().name : "";
                _loadStartTime = Time.realtimeSinceStartup;

                if (save == "current" && Config.game_loaded && MapBox.instance != null && GameRefs.Stats() != null)
                {
                    _mapStatsObjLoadedName = _mapStatsBefore != null ? _mapStatsBefore.name : "";
                    EnterSettle();
                    return true;
                }

                string folder = Path.Combine(Application.persistentDataPath, "saves", save);
                if (!Directory.Exists(folder) || !File.Exists(Path.Combine(folder, "map.wbox")))
                {
                    Abort(Loc.T("存档目录或 map.wbox 不存在：", "Save folder or map.wbox not found: ") + folder);
                    return false;
                }
                SaveManager sm = MapBox.instance != null ? GameRefs.SaveMgr() : UnityEngine.Object.FindObjectOfType<SaveManager>();
                if (sm == null) { Abort(Loc.T("未找到 SaveManager", "SaveManager not found")); return false; }

                // 先关掉可能挡在屏幕上的窗口
                CloseWindows();
                SaveManager.setCurrentPath(folder);
                var loadMi = typeof(SaveManager).GetMethod("loadWorld", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, new[] { typeof(string), typeof(bool) }, null); if (loadMi == null) { Abort(Loc.T("找不到 loadWorld 方法", "loadWorld method not found")); return false; } try { loadMi.Invoke(sm, new object[] { folder, false }); } catch (TargetInvocationException tiex) { throw new Exception(Loc.T("读档内部异常：", "Load error: ") + (tiex.InnerException != null ? tiex.InnerException.Message : tiex.Message)); }
                _stage = 1;
                StatusText = Loc.T("正在读取基准存档 ", "Loading benchmark save ") + save + Loc.T("（已锁定存档写盘）…", " (save writes locked)...");
                _stageDeadline = Time.realtimeSinceStartup + 120f;
                return true;
            }
            catch (Exception ex)
            {
                Abort(Loc.T("启动读档异常：", "Failed to start benchmark load: ") + ex.Message);
                return false;
            }
        }

        private static string Opt(Dictionary<string, string> d, string k, string def)
        {
            string v;
            return d != null && d.TryGetValue(k, out v) && !string.IsNullOrEmpty(v) ? v : def;
        }

        private static float ParseFloat(string s, float def)
        {
            float v;
            return float.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v) ? v : def;
        }

        public static void ParseAndStartFile(string content)
        {
            var dict = new Dictionary<string, string>();
            if (!string.IsNullOrEmpty(content))
            {
                foreach (var token in content.Split(new[] { ' ', '\r', '\n', '\t' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    int eq = token.IndexOf('=');
                    if (eq <= 0) continue;
                    dict[token.Substring(0, eq)] = token.Substring(eq + 1);
                }
            }
            Start(dict);
        }

        public static void Tick()
        {
            if (!Running) return;
            float now = Time.realtimeSinceStartup;

            try
            {
                if (_stage == 1) // 等待 SmoothLoader 与世界数据完全就绪
                {
                    bool loadedNewMap = MapBox.instance != null && GameRefs.Stats() != null &&
                        !ReferenceEquals(GameRefs.Stats(), _mapStatsBefore) &&
                        GameRefs.Stats().name != "";
                    bool settledLoad = Config.game_loaded && !SmoothLoader.isLoading() &&
                        !SaveManager.isLoadingSaveAnimationActive();

                    if ((loadedNewMap && settledLoad && now - _loadStartTime > 6f) ||
                        (settledLoad && now - _loadStartTime > 20f))
                    {
                        _mapStatsObjLoadedName = GameRefs.Stats().name;
                        Debug.Log("[OptimizeClaw] 基准读档完成，世界名=" + _mapStatsObjLoadedName);
                        EnterSettle();
                        return;
                    }
                    StatusText = Loc.T("正在读取并生成场景（SmoothLoader）… 已等待 ", "Loading and building scene (SmoothLoader)... waited ") + ((int)(now - _loadStartTime)) + "s";
                    if (now >= _stageDeadline) Abort(Loc.T("读档超时（120 秒）", "Save load timed out (120s)"));
                    return;
                }

                if (_stage == 2) // 稳定期：预热缓存与 mod 基线
                {
                    StatusText = Loc.T("预热稳定世界与模组基线… 剩余 ", "Warming up world & mod baselines... remaining ") + Mathf.CeilToInt(Mathf.Max(0f, _stageDeadline - now)) + Loc.T(" 秒", "s");
                    KeepEnvironmentFixed();
                    if (now >= _stageDeadline) BeginPhase(0);
                    return;
                }

                if (_stage == 3)
                {
                    KeepEnvironmentFixed();
                    if (!_measuring)
                    {
                        float remainWarm = Mathf.Max(0f, _warmEnd - now);
                        StatusText = PhaseTitle(_phaseIndex) + Loc.T(" · 预热 ", " · Warmup ") + Mathf.CeilToInt(remainWarm) + Loc.T("s（数据不计入）", "s (not recorded)");
                        if (now >= _warmEnd)
                        {
                            _measuring = true;
                            _measureStart = now;
                            _frames.Clear();
                            _aiChk0 = Metrics.AiCheckedTotal;
                            _aiSkip0 = Metrics.AiSkippedTotal;
                            _gc00 = GC.CollectionCount(0); _gc10 = GC.CollectionCount(1); _gc20 = GC.CollectionCount(2);
                            _memStart = GC.GetTotalMemory(false);
                            Metrics.BenchSimMsAccum = 0; Metrics.BenchSimTicksAccum = 0;
                            Metrics.BenchAccumActive = true;
                GameBench.BeginPhaseAccum();
                        }
                        return;
                    }

                    float remain = Mathf.Max(0f, _phaseEnd - now);
                    StatusText = PhaseTitle(_phaseIndex) + Loc.T(" · 正式测量剩余 ", " · Measuring, remaining ") + remain.ToString("0.0") + Loc.T("s（帧数 ", "s (frames: ") + _frames.Count + ")";
                    if (now >= _phaseEnd) CompleteCurrentPhase();
                }
            }
            catch (Exception ex)
            {
                Abort(Loc.T("基准运行异常：", "Benchmark runtime error: ") + ex.Message);
            }
        }

        public static void OnFrame(float unscaledDt)
        {
            if (!Running || _stage != 3 || !_measuring) return;
            if (unscaledDt <= 0.0001f || unscaledDt > 0.5f) return;
            _frames.Add(unscaledDt * 1000f);
        }

        private static void EnterSettle()
        {
            _stage = 2;
            CloseWindows();
            VanillaOverride = true;
            JobTuner.Sync();
            DebugCleaner.Sync();
            CaptureCameraLock();
            KeepEnvironmentFixed(true);
            _stageDeadline = Time.realtimeSinceStartup + 8f;
        }

        private static void BeginPhase(int idx)
        {
            _phaseIndex = idx;
            _stage = 3;
            VanillaOverride = (idx != 1); // A1、A2 原版；B 使用当前性能钳配置
            JobTuner.Sync();
            DebugCleaner.Sync();
            CloseWindows();
            KeepEnvironmentFixed(true);

            // 冷却不相关的节流自适应，基准期间用固定步幅更公平、可复现
            _warmEnd = Time.realtimeSinceStartup + 1.5f;
            _phaseEnd = _warmEnd + _phaseSeconds;
            _measuring = false;
            Debug.Log("[OptimizeClaw] 开始阶段 " + PhaseTitle(idx) + " VanillaOverride=" + VanillaOverride);
        }

        private static string PhaseTitle(int idx)
        {
            if (idx == 0) return Loc.T("A1 原版基准", "A1 Vanilla");
            if (idx == 1) return Loc.T("B 性能钳优化", "B OptimizeClaw");
            return Loc.T("A2 原版基准（复测）", "A2 Vanilla (Repeat)");
        }

        private static void KeepEnvironmentFixed(bool forceSpeed = false)
        {
            try
            {
                if (MapBox.instance != null) GameRefs.SetMapPaused(MapBox.instance, false);
                if (Config.paused) Config.paused = false;

                if (_benchSpeedAsset == null && AssetManager.time_scales != null)
                {
                    _benchSpeedAsset = AssetManager.time_scales.get(_speedId);
                    if (_benchSpeedAsset == null) _benchSpeedAsset = AssetManager.time_scales.get("x5");
                }
                if (_benchSpeedAsset != null && (forceSpeed || Config.time_scale_asset != _benchSpeedAsset))
                    Config.setWorldSpeed(_benchSpeedAsset, false);

                // 每隔几秒收一次原生弹窗，防止弹窗让 checkMainSimulationUpdate 退回单 tick 慢速模式
                if (Time.frameCount % 90 == 0 && ScrollWindow.isWindowActive())
                {
                    CloseWindows();
                }
            }
            catch { }
        }

        private static void CloseWindows()
        {
            try
            {
                if (ScrollWindow.getCurrentWindow() != null) ScrollWindow.getCurrentWindow().hide("left", false);
                if (ScrollWindow.isWindowActive()) ScrollWindow.hideAllEvent(false);
            }
            catch { }
        }

        public static void PinCamera()
        {
            if (!Running || !_camLockActive) return;
            try
            {
                Camera cam = GameRefs.MainCam();
                if (cam == null) return;
                cam.transform.position = _lockCamPos;
                cam.orthographicSize = _lockCamOrtho;
                if (_targetZoomField == null && GameRefs.McInstance() != null)
                    _targetZoomField = PatchHub.FindField(GameRefs.McInstance().GetType(), "_target_zoom");
                if (_targetZoomField != null && GameRefs.McInstance() != null)
                    _targetZoomField.SetValue(GameRefs.McInstance(), _lockCamOrtho);
            }
            catch { }
        }

        private static void CaptureCameraLock()
        {
            Camera cam = GameRefs.MainCam();
            if (cam != null)
            {
                _lockCamPos = cam.transform.position;
                _lockCamOrtho = cam.orthographicSize;
                _camLockActive = true;
            }
        }

        private static void CompleteCurrentPhase()
        {
            Metrics.BenchAccumActive = false;
            float bmMusic, bmPanel, bmLight, bmNp, bmMapbox, bmSprite;
            GameBench.EndPhaseAccum(out bmMusic, out bmPanel, out bmLight, out bmNp, out bmMapbox, out bmSprite);
            float wall = Mathf.Max(0.001f, Time.realtimeSinceStartup - _measureStart);

            var st = new PhaseStat();
            st.label = PhaseTitle(_phaseIndex);
            st.wallSec = wall;
            st.frames = _frames.Count;
            st.avgFps = _frames.Count > 0 ? _frames.Count / wall : 0f;
            st.simTicks = Metrics.BenchSimTicksAccum;
            st.simMsPerTick = st.simTicks > 0 ? (float)(Metrics.BenchSimMsAccum / st.simTicks) : 0f;
            st.simMsPerFrame = _frames.Count > 0 ? (float)(Metrics.BenchSimMsAccum / _frames.Count) : 0f;

            if (_frames.Count > 0)
            {
                float sum = 0;
                for (int i = 0; i < _frames.Count; i++) sum += _frames[i];
                st.avgFrameMs = sum / _frames.Count;
                var sorted = new List<float>(_frames);
                sorted.Sort();
                st.p95FrameMs = sorted[Mathf.Clamp(Mathf.CeilToInt(sorted.Count * 0.95f) - 1, 0, sorted.Count - 1)];
                st.p99FrameMs = sorted[Mathf.Clamp(Mathf.CeilToInt(sorted.Count * 0.99f) - 1, 0, sorted.Count - 1)];
            }
            long ac = Metrics.AiCheckedTotal - _aiChk0;
            long asK = Metrics.AiSkippedTotal - _aiSkip0;
            st.aiSkipPct = ac > 0 ? asK * 100f / ac : 0f;
            st.gc0 = GC.CollectionCount(0) - _gc00;
            st.gc1 = GC.CollectionCount(1) - _gc10;
            st.gc2 = GC.CollectionCount(2) - _gc20;
            st.memMbStart = _memStart / (1024 * 1024);
            st.memMbEnd = GC.GetTotalMemory(false) / (1024 * 1024);
            st.aliveUnits = AliveCount();
            st.musicBoxMs = bmMusic; st.panelMs = bmPanel; st.lightRendererMs = bmLight; st.nameplatesMs = bmNp;
            st.simBoxMs = bmMapbox; st.spriteMs = bmSprite;

            Debug.Log("[OptimizeClaw] 阶段完成 " + st.label + " FPS=" + st.avgFps.ToString("0.0") +
                      " simMs/frame=" + st.simMsPerFrame.ToString("0.00") + " ms/tick=" + st.simMsPerTick.ToString("0.00") +
                      " ticks=" + st.simTicks + " aiSkip=" + st.aiSkipPct.ToString("0.0") + "%");

            if (_phaseIndex == 0) _s0 = st;
            else if (_phaseIndex == 1) _s1 = st;
            else _s2 = st;

            if (_phaseIndex < 2) BeginPhase(_phaseIndex + 1);
            else FinishSuccess();
        }

        private static int AliveCount()
        {
            try { return MapBox.instance != null && MapBox.instance.units != null && MapBox.instance.units.units_only_alive != null ? MapBox.instance.units.units_only_alive.Count : 0; }
            catch { return 0; }
        }

        private static int ManagerListCount(object mgr)
        {
            try
            {
                if (mgr == null) return 0;
                var f = PatchHub.FindField(mgr.GetType(), "list");
                var list = f != null ? f.GetValue(mgr) as System.Collections.ICollection : null;
                return list != null ? list.Count : 0;
            }
            catch { return 0; }
        }

        private static void FinishSuccess()
        {
            var report = new BenchReportData();
            try
            {
                report.time = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
                report.worldName = MapBox.instance != null && GameRefs.Stats() != null ? GameRefs.Stats().name : _mapStatsObjLoadedName;
                report.saveSlot = _saveSlot;
                report.speedId = _benchSpeedAsset != null ? _benchSpeedAsset.id : _speedId;
                report.speedMultiplier = _benchSpeedAsset != null ? _benchSpeedAsset.multiplier : 1f;
                report.phaseSeconds = _phaseSeconds;
                report.aliveUnitsStart = AliveCount();
                report.citiesStart = ManagerListCount(MapBox.instance.cities);
                report.warsStart = ManagerListCount(MapBox.instance.wars);
                report.a1 = _s0; report.b = _s1; report.a2 = _s2;

                report.vanillaAvgFps = (_s0.avgFps + _s2.avgFps) * 0.5f;
                report.optFpsGainPct = report.vanillaAvgFps > 0 ? (report.b.avgFps / report.vanillaAvgFps - 1f) * 100f : 0f;
                report.vanillaAvgFrameMs = (_s0.avgFrameMs + _s2.avgFrameMs) * 0.5f;
                report.optAvgFrameMs = report.b.avgFrameMs;
                report.frameMsChangePct = report.vanillaAvgFrameMs > 0 ? (report.optAvgFrameMs / report.vanillaAvgFrameMs - 1f) * 100f : 0f;

                report.vanillaSimMsPerFrame = (_s0.simMsPerFrame + _s2.simMsPerFrame) * 0.5f;
                report.optSimMsPerFrame = report.b.simMsPerFrame;
                report.simMsFrameChangePct = report.vanillaSimMsPerFrame > 0.001f ? (report.optSimMsPerFrame / report.vanillaSimMsPerFrame - 1f) * 100f : 0f;

                report.vanillaMsPerTick = (_s0.simMsPerTick + _s2.simMsPerTick) * 0.5f;
                report.optMsPerTick = report.b.simMsPerTick;
                report.simMsTickChangePct = report.vanillaMsPerTick > 0.001f ? (report.optMsPerTick / report.vanillaMsPerTick - 1f) * 100f : 0f;
                report.avgAiSkipPct = report.b.aiSkipPct;

                float drift = report.vanillaAvgFps > 0 ? Mathf.Abs(_s0.avgFps - _s2.avgFps) / report.vanillaAvgFps * 100f : 0f;
                report.bPresetKey = OptConfig.S.preset;
                report.bAdaptive = OptConfig.S.adaptive;
                report.bAiStrideBase = OptConfig.S.aiStrideBase;
                report.bJobSkipB3 = OptConfig.S.jobSkipB3;
                report.bNameplate = OptConfig.S.nameplateThrottle;
                report.bMinimapText = OptConfig.S.minimapThrottle ? OptConfig.S.minimapHz.ToString("0") + "Hz" : null;
                report.bAudio = OptConfig.S.audioThrottle;
                report.stabilityNote = GetStabilityNote(report);
            }
            catch { }

            // 先恢复环境，再读画像列表并写报告（保证退出后游戏是干净的）
            List<ProfResult> prof = null;
            if (ModProfiler.Active)
                prof = ModProfiler.StopWindow(true);

            var snapS = OptConfig.S;
            LastReport = report;
            CleanupEnvironment();

            report.bProfileSummary = GetProfileSummary(report);

            ReportPath = Path.Combine(OptConfig.RootDir, "benchmark_report.json");
            try
            {
                File.WriteAllText(ReportPath, JsonUtility.ToJson(report, true));
                File.WriteAllText(Path.Combine(OptConfig.RootDir, "benchmark_report.md"), BuildMarkdown(report, prof));
            }
            catch (Exception ex)
            {
                Debug.LogError("[OptimizeClaw] 基准报告写入失败：" + ex.Message);
            }

            var cache = new LastBenchCache
            {
                summaryMarkdown = BuildSummaryLine(report),
                timeUtc = report.time,
                vanillaFps = report.vanillaAvgFps,
                optFps = report.b != null ? report.b.avgFps : 0f,
                vanillaSimMsFrame = report.vanillaSimMsPerFrame,
                optSimMsFrame = report.optSimMsPerFrame,
                vanillaMsTick = report.vanillaMsPerTick,
                optMsTick = report.optMsPerTick,
                aiSkipPercent = report.avgAiSkipPct,
                simTicksA = report.a1 != null ? (int)report.a1.simTicks : 0,
                simTicksB = report.b != null ? (int)report.b.simTicks : 0,
                worldName = report.worldName,
                speedId = report.speedId
            };
            OptConfig.SaveBenchCache(cache);
            WriteDoneMarker("OK " + cache.summaryMarkdown);
            Debug.Log("[OptimizeClaw] 基准全部完成并恢复环境：" + cache.summaryMarkdown);

            bool quit = _quitWhenDone;
            _quitWhenDone = false;
            StatusText = Loc.T("已完成：", "Completed: ") + Loc.BenchSummaryText(OptConfig.LastBench);
            if (quit)
            {
                UnityEngine.Debug.Log("[OptimizeClaw] 按基准参数自动退出游戏");
                Application.Quit();
            }
        }

        public static void Abort(string reason)
        {
            LastError = reason;
            Running = false;
            VanillaOverride = false;
            if (ModProfiler.Active) ModProfiler.StopWindow(false);
            CleanupEnvironment();
            StatusText = Loc.T("基准已中止：", "Benchmark aborted: ") + reason;
            Debug.LogError("[OptimizeClaw] 基准中止：" + reason);
            WriteDoneMarker("ABORT " + reason);

            bool quit = _quitWhenDone;
            _quitWhenDone = false;
            if (quit)
            {
                UnityEngine.Debug.Log("[OptimizeClaw] 基准中止后按参数退出游戏");
                Application.Quit();
            }
        }

        public static void AbortForShutdown()
        {
            if (!Running) return;
            Running = false;
            VanillaOverride = false;
            CleanupEnvironment();
        }

        private static void CleanupEnvironment()
        {
            try
            {
                Metrics.BenchAccumActive = false;
                GameBench.PhaseAccumActive = false;
                VanillaOverride = false;
                _stage = 0;
                Running = false;
                _camLockActive = false;
                _lockCamPos = default(Vector3);
                SaveGuard.Active = false;
                SaveGuard.Reason = "";
                Application.runInBackground = _origRunInBg;

                if (_origSpeed != null) Config.setWorldSpeed(_origSpeed, false);
                Config.paused = _origCfgPaused;
                if (MapBox.instance != null) GameRefs.SetMapPaused(MapBox.instance, _origMapPaused);

                OptConfig.ApplyFpsCap();
                JobTuner.Sync();
                if (!OptConfig.EffDebugCleanup) DebugCleaner.RestoreAll(); else DebugCleaner.Sync();
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[OptimizeClaw] 环境恢复时异常：" + ex.Message);
            }
        }

        private static void WriteDoneMarker(string text)
        {
            try
            {
                File.WriteAllText(Path.Combine(OptConfig.RootDir, "_bench.done"), DateTime.Now.ToString("HH:mm:ss") + "\n" + text);
            }
            catch { }
        }

        public static string GetStabilityNote(BenchReportData r)
        {
            if (r == null || r.a1 == null || r.a2 == null) return "";
            float drift = r.vanillaAvgFps > 0 ? Mathf.Abs(r.a1.avgFps - r.a2.avgFps) / r.vanillaAvgFps * 100f : 0f;
            return drift <= 10f
                ? Loc.T("两次原版阶段 FPS 偏差 ", "FPS difference between the two vanilla phases: ") + drift.ToString("0.0") + Loc.T("%（≤10%，重复性良好）", "% (≤10%, good repeatability)")
                : Loc.T("注意：两次原版阶段 FPS 偏差 ", "Note: FPS difference between the two vanilla phases is ") + drift.ToString("0.0") + Loc.T("%，存在战斗/演化波动，建议再测一轮确认", "%, indicating battle/evolution variance; consider another run");
        }

        public static string GetProfileSummary(BenchReportData r)
        {
            if (r == null) return "";
            if (string.IsNullOrEmpty(r.bPresetKey)) return r.bProfileSummary ?? "";
            string np = string.IsNullOrEmpty(r.bMinimapText) ? Loc.T("关", "Off") : r.bMinimapText;
            return Loc.PresetName(r.bPresetKey) + " / " + Loc.T("自适应 ", "adaptive ") + (r.bAdaptive ? Loc.T("开", "on") : Loc.T("关", "off")) +
                   Loc.T(" / AI步幅基准 ", " / base AI stride ") + r.bAiStrideBase +
                   " / b3 " + r.bJobSkipB3 +
                   Loc.T(" / 名称牌节流 ", " / nameplate throttle ") + (r.bNameplate ? Loc.T("开", "on") : Loc.T("关", "off")) +
                   Loc.T(" / 小地图限频 ", " / minimap cap ") + np +
                   Loc.T(" / 音频减负 ", " / audio relief ") + (r.bAudio ? Loc.T("开", "on") : Loc.T("关", "off"));
        }

        private static string BuildSummaryLine(BenchReportData r)
        {
            if (r == null || r.b == null || r.a1 == null) return Loc.T("无数据", "No data");
            return Loc.FormatBenchSummary(r.worldName, r.speedId, r.vanillaAvgFps, r.b.avgFps, r.optFpsGainPct,
                                          r.vanillaSimMsPerFrame, r.optSimMsPerFrame, r.simMsFrameChangePct);
        }

        private static string PctSign(float v)
        {
            return Loc.PctSigned(v);
        }

        private static string PctAbs(float changePct)
        {
            return Loc.PctDownUp(changePct);
        }

        public static string BuildMarkdown(BenchReportData r, List<ProfResult> prof)
        {
            var sb = new StringBuilder();
            sb.AppendLine(Loc.T("# OptimizeClaw（性能钳）同图 A/B/A 基准报告", "# OptimizeClaw Same-Save A/B/A Benchmark Report"));
            sb.AppendLine();
            sb.AppendLine(Loc.T("- 测试时间：", "- Time: ") + r.time);
            sb.AppendLine(Loc.T("- 测试世界：", "- World: ") + r.worldName + Loc.T("（存档槽位 ", " (save slot ") + r.saveSlot + Loc.T("，未写入任何游戏存档）", ", no game saves written)"));
            sb.AppendLine(Loc.T("- 世界倍率：", "- World speed: ") + r.speedId + " (multiplier = " + r.speedMultiplier.ToString("0.0") + Loc.T("，测试期间锁定且结束后恢复）", ", locked during test and restored after)"));
            sb.AppendLine(Loc.T("- 每阶段正式采样：", "- Measured window per phase: ") + r.phaseSeconds.ToString("0.0") + Loc.T(" 秒（另剔除每阶段前 1.5 秒预热）", " s (first 1.5s warmup of each phase excluded)"));
            sb.AppendLine(Loc.T("- 设计：A1（原版）→ B（性能钳）→ A2（原版），原版基线取 A1 与 A2 平均，消除暖机与顺序偏差。",
                                 "- Design: A1 (vanilla) -> B (OptimizeClaw) -> A2 (vanilla); vanilla baseline averages A1 and A2 to cancel warmup and order bias."));
            sb.AppendLine(Loc.T("- 性能钳 B 配置：", "- Phase B config: ") + GetProfileSummary(r));
            sb.AppendLine(Loc.T("- 基准全程开启模组耗时画像（三阶段同等计时开销）。", "- Mod profiler timing runs throughout the benchmark (equal overhead across all three phases)."));
            sb.AppendLine();
            sb.AppendLine(Loc.T("## 核心对比（B 相对原版均值）", "## Core Comparison (B vs vanilla average)"));
            sb.AppendLine();
            sb.AppendLine(Loc.T("| 指标 | 原版均值 (A1/A2) | 性能钳 (B) | 变化 |", "| Metric | Vanilla avg (A1/A2) | OptimizeClaw (B) | Change |"));
            sb.AppendLine("|---|---:|---:|---:|");
            sb.AppendLine(Loc.T("| 平均 FPS（越高越好） | ", "| Average FPS (higher is better) | ") + r.vanillaAvgFps.ToString("0.0") + " | " + r.b.avgFps.ToString("0.0") + " | **" + PctSign(r.optFpsGainPct) + "** |");
            sb.AppendLine(Loc.T("| 平均帧耗时 ms | ", "| Average frame time (ms) | ") + r.vanillaAvgFrameMs.ToString("0.00") + " | " + r.optAvgFrameMs.ToString("0.00") + " | " + PctAbs(r.frameMsChangePct) + " |");
            sb.AppendLine(Loc.T("| 每渲染帧模拟墙钟 ms | ", "| Simulation wall time per rendered frame (ms) | ") + r.vanillaSimMsPerFrame.ToString("0.00") + " | " + r.optSimMsPerFrame.ToString("0.00") + " | " + PctAbs(r.simMsFrameChangePct) + " |");
            sb.AppendLine(Loc.T("| 每模拟步耗时 ms（单次 updateSimulation，排除帧率差异） | ", "| Time per simulation step (ms, single updateSimulation, frame-rate independent) | ") + r.vanillaMsPerTick.ToString("0.00") + " | " + r.optMsPerTick.ToString("0.00") + " | " + PctAbs(r.simMsTickChangePct) + " |");
            sb.AppendLine(Loc.T("| 模拟耗时占帧墙钟比例 | ", "| Simulation share of frame wall time | ") + (r.a1.avgFrameMs > 0 ? (r.vanillaSimMsPerFrame / r.vanillaAvgFrameMs * 100f).ToString("0.0") : "0") + "% | " + (r.b.avgFrameMs > 0 ? (r.b.simMsPerFrame / r.b.avgFrameMs * 100f).ToString("0.0") : "0") + "% | " + Loc.T("参考项", "reference") + " |");
            sb.AppendLine();
            sb.AppendLine(Loc.T("AI 错峰跳过比例（B 阶段通过候选门槛的离屏闲置单位中，被按步幅跳过的比例）：**",
                                 "AI throttle skip ratio (share of eligible off-screen idle candidates skipped in phase B): **") + r.avgAiSkipPct.ToString("0.0") + "%**。");
            sb.AppendLine(Loc.T("稳定性检验：", "Stability check: ") + GetStabilityNote(r) + Loc.T("。同期完整模拟 tick 数：A1=", ". Simulated ticks in the same wall time: A1=") + r.a1.simTicks + "，B=" + r.b.simTicks + "，A2=" + r.a2.simTicks + Loc.T("（B 在相同真实时间内推进的模拟 tick 越多，说明单位时间吞吐量越高）。", " (more ticks advanced per unit of real time means higher simulation throughput)."));
            sb.AppendLine();
            sb.AppendLine(Loc.T("## 原生主循环子系统耗时对比（游戏内置 Bench 采样均值，ms/帧）", "## Native main-loop subsystem timings (built-in Bench averages, ms/frame)"));
            sb.AppendLine();
            sb.AppendLine(Loc.T("| 子系统 | A1 原版 | B 性能钳 | A2 原版 | B 相对原版变化 |", "| Subsystem | A1 Vanilla | B OptimizeClaw | A2 Vanilla | B vs Vanilla |"));
            sb.AppendLine("|---|---:|---:|---:|---:|");
            AppendSubSysRow(sb, "mapbox_update_1", Loc.T("世界模拟 mapbox_update_1", "World Sim (mapbox_update_1)"), r.a1.simBoxMs, r.b.simBoxMs, r.a2.simBoxMs);
            AppendSubSysRow(sb, "update_sprite_constructor", Loc.T("精灵构造 update_sprite_constructor", "Sprite Setup (update_sprite_constructor)"), r.a1.spriteMs, r.b.spriteMs, r.a2.spriteMs);
            AppendSubSysRow(sb, "music_box", Loc.T("音乐音效 music_box", "Music & SFX (music_box)"), r.a1.musicBoxMs, r.b.musicBoxMs, r.a2.musicBoxMs);
            AppendSubSysRow(sb, "nameplates", Loc.T("名称牌 nameplates", "Nameplates (nameplates)"), r.a1.nameplatesMs, r.b.nameplatesMs, r.a2.nameplatesMs);
            AppendSubSysRow(sb, "light_renderer", Loc.T("光照渲染 light_renderer", "Lighting (light_renderer)"), r.a1.lightRendererMs, r.b.lightRendererMs, r.a2.lightRendererMs);
            AppendSubSysRow(sb, "update_panel", Loc.T("统计面板 update_panel", "Stats Panel (update_panel)"), r.a1.panelMs, r.b.panelMs, r.a2.panelMs);
            sb.AppendLine();
            sb.AppendLine(Loc.T("## 三阶段完整明细", "## Full Per-Phase Details"));
            sb.AppendLine();
            sb.AppendLine(Loc.T("| 阶段 | FPS | 平均帧 ms | P95 帧 ms | P99 帧 ms | 模拟 ms/帧 | 模拟 ms/tick | 模拟 tick 总数 | AI 跳过节流占比 | GC0/1/2 | 存活单位(末) |",
                                 "| Phase | FPS | Avg frame ms | P95 ms | P99 ms | Sim ms/frame | Sim ms/tick | Sim ticks | AI skip % | GC0/1/2 | Alive units (end) |"));
            sb.AppendLine("|---|---:|---:|---:|---:|---:|---:|---:|---:|---|---:|");
            AppendPhaseRow(sb, r.a1);
            AppendPhaseRow(sb, r.b);
            AppendPhaseRow(sb, r.a2);

            if (prof != null && prof.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine(Loc.T("## 基准期间模组耗时画像（观察用，解释卡顿大头来源）", "## Mod profiler during benchmark (for spotting remaining hotspots)"));
                sb.AppendLine();
                sb.AppendLine(Loc.T("| 方法 | 总耗时(ms) | 平均(ms/次) | 最大单次(ms) | 调用次数 |", "| Method | Total (ms) | Avg (ms/call) | Max (ms) | Calls |"));
                sb.AppendLine("|---|---:|---:|---:|---:|");
                for (int i = 0; i < prof.Count && i < 15; i++)
                    sb.AppendLine("| " + Loc.ProfLabel(prof[i].Label) + " | " + prof[i].TotalMs.ToString("0.0") + " | " + prof[i].AvgMs.ToString("0.000") + " | " + prof[i].MaxMs.ToString("0.00") + " | " + prof[i].Calls + " |");
            }
            sb.AppendLine();
            sb.AppendLine(Loc.T("> 保护说明：基准期间 SaveGuard 拦截了所有自动存档、保存、覆盖、删档和预览/统计写入。游戏结束后不会自动保存本局内存状态。",
                                 "> Protection: during the benchmark SaveGuard blocked all autosaves, manual saves, overwrites, deletions, and preview/stat writes. In-memory state from the benchmark is never auto-saved."));
            return sb.ToString();
        }

        private static void AppendSubSysRow(StringBuilder sb, string id, string label, float a1, float b, float a2)
        {
            float va = (a1 + a2) * 0.5f;
            string delta;
            if (Mathf.Max(va, b) < 0.1f) delta = Loc.T("绝对差 <0.1ms（噪声级）", "diff <0.1ms (noise)");
            else if (va > 0.0005f) delta = ((b / va - 1f) * 100f).ToString("+0.0;-0.0;0.0") + "%";
            else delta = "—";
            sb.AppendLine("| " + label + " | " + a1.ToString("0.000") + " | " + b.ToString("0.000") + " | " + a2.ToString("0.000") + " | " + delta + " |");
        }

        private static void AppendPhaseRow(StringBuilder sb, PhaseStat s)
        {
            if (s == null) return;
            sb.AppendLine("| " + Loc.PhaseLabel(s.label) + " | " + s.avgFps.ToString("0.0") + " | " + s.avgFrameMs.ToString("0.00") + " | " +
                          s.p95FrameMs.ToString("0.00") + " | " + s.p99FrameMs.ToString("0.00") + " | " +
                          s.simMsPerFrame.ToString("0.00") + " | " + s.simMsPerTick.ToString("0.00") + " | " +
                          s.simTicks + " | " + s.aiSkipPct.ToString("0.0") + "% | " + s.gc0 + "/" + s.gc1 + "/" + s.gc2 + " | " + s.aliveUnits + " |");
        }

        public static bool ConsumeUiTriggers()
        {
            return false;
        }
    }
}
