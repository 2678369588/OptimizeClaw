using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Threading;
using HarmonyLib;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace OptimizeClaw
{
    public sealed class PatchReportRow
    {
        public string label;
        public string target;
        public bool ok;
        public string detail;
    }

    public static class PatchHub
    {
        public const string HarmonyId = "claw.optimize";
        public static Harmony HarmonyInst;
        public static readonly List<PatchReportRow> Reports = new List<PatchReportRow>();
        public static int OkCount, FailCount;

        public static FieldInfo FindField(Type t, string name)
        {
            for (Type cur = t; cur != null; cur = cur.BaseType)
            {
                var f = cur.GetField(name, BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                if (f != null) return f;
            }
            return null;
        }

        private static MethodInfo ExactMethod(Type t, string name, Type[] args)
        {
            try
            {
                if (args != null)
                    return t.GetMethod(name, BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic, null, args, null);
                foreach (var m in t.GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
                    if (m.Name == name) return m;
            }
            catch { }
            return null;
        }

        public static void Install()
        {
            Reports.Clear();
            OkCount = 0; FailCount = 0;
            HarmonyInst = new Harmony(HarmonyId);

            TryPatch("模拟帧计时（上）", typeof(MapBox), "checkMainSimulationUpdate",
                new Type[0], "SimFramePre", null);
            TryPatch("模拟帧计时（下）", typeof(MapBox), "checkMainSimulationUpdate",
                new Type[0], null, "SimFramePost");
            TryPatch("模拟 tick 计数", typeof(MapBox), "updateSimulation",
                new Type[] { typeof(float) }, "SimTickPre", null);

            TryPatch("屏幕外闲置 AI 错峰", typeof(Actor), "b6_updateAI",
                new Type[] { typeof(float) }, "AiPrefix", null);
            TryPatch("屏幕外决策错峰", typeof(Actor), "b6_0_updateDecision",
                new Type[] { typeof(float) }, "DecisionPrefix", null);
            TryPatch("名称牌静态节流", typeof(NameplateManager), "update",
                new Type[0], "NameplatePrefix", null);
            TryPatch("小地图刷新限频", typeof(MapBox), "redrawMiniMap",
                new Type[] { typeof(bool) }, "MinimapPrefix", null);

            // 音频表现层轮询减负（只挂 0 参数纯声音表现叶子方法，绝不碰 MusicBox.update 主体与音乐调度）
            TryPatch("音频音量/VCA轮询限频", typeof(MusicBox), "checkVolumes",
                new Type[0], "CheckVolumesPrefix", null);
            TryPatch("音频FMOD主参数轮询限频", typeof(MusicBox), "updateMainFmodParams",
                new Type[0], "MainFmodPrefix", null);
            TryPatch("区域单位声源计数限频", typeof(MusicBox), "countUnitsInZones",
                new Type[0], "CountUnitsPrefix", null);
            TryPatch("特殊地块声源计数限频", typeof(MusicBox), "countSpecialTilesInChunks",
                new Type[0], "CountSpecialPrefix", null);
            TryPatch("滚轮防穿透 zoomInWheel", typeof(MoveCamera), "zoomInWheel",
                new Type[] { typeof(HotkeyAsset) }, "WheelGuard", null);
            TryPatch("滚轮防穿透 zoomOutWheel", typeof(MoveCamera), "zoomOutWheel",
                new Type[] { typeof(HotkeyAsset) }, "WheelGuard", null);

            // 存档写盘保护：仅 SaveGuard.Active 时拦截（基准测试期间自动开启）
            PatchGroupByName(typeof(AutoSaveManager), new[] { "update", "autoSave", "checkClearSaves" }, "SaveGuardVoid", "自动存档写盘保护");
            PatchGroupByName(typeof(SaveManager), new[]
            {
                "saveWorldToDirectory", "saveMapData", "saveToCurrentPath",
                "saveMetaIn", "saveStatsIn", "saveImagePreview", "deleteSavePath"
            }, "SaveGuardVoid", "存档写盘保护");

            int p = 0, f = 0;
            foreach (var r in Reports) { if (r.ok) p++; else f++; }
            OkCount = p; FailCount = f;
            Debug.Log("[OptimizeClaw] 补丁安装完成：通过 " + OkCount + " / 失败 " + FailCount); foreach (var r in Reports) if (!r.ok) Debug.LogWarning("[OptimizeClaw] 补丁失败明细: " + r.label + " " + r.target + " -> " + r.detail);
        }

        private static void TryPatch(string label, Type type, string name, Type[] args, string prefix, string postfix)
        {
            var row = new PatchReportRow { label = label, target = (type != null ? type.Name : "null") + "." + name };
            Reports.Add(row);
            try
            {
                MethodInfo orig = ExactMethod(type, name, args);
                if (orig == null && args.Length == 0) orig = ExactMethod(type, name, null);
                if (orig == null) { row.detail = "方法不存在（版本不匹配？）"; return; }
                MethodInfo pre = prefix != null
                    ? (typeof(CoreHooks).GetMethod(prefix, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic) ??
                       typeof(AudioGate).GetMethod(prefix, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
                    : null;
                MethodInfo post = postfix != null
                    ? (typeof(CoreHooks).GetMethod(postfix, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic) ??
                       typeof(AudioGate).GetMethod(postfix, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
                    : null;
                if ((prefix != null && pre == null) || (postfix != null && post == null))
                {
                    row.detail = "找不到回调方法（拒绝挂空补丁）：prefix=" + prefix + " postfix=" + postfix;
                    Debug.LogWarning("[OptimizeClaw] 补丁跳过 " + row.target + "：" + row.detail);
                    return;
                }
                HarmonyInst.Patch(orig,
                    pre != null ? new HarmonyMethod(pre) : null,
                    post != null ? new HarmonyMethod(post) : null);
                row.ok = true;
                row.detail = orig.FullDescriptionSafe();
            }
            catch (Exception ex)
            {
                row.detail = ex.Message;
                Debug.LogWarning("[OptimizeClaw] 补丁失败 " + row.target + "：" + ex.Message);
            }
        }

        private static void PatchGroupByName(Type type, string[] names, string prefixName, string label)
        {
            int ok = 0;
            foreach (string n in names)
            {
                try
                {
                    foreach (var m in type.GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
                    {
                        if (m.Name != n) continue;
                        var pre = typeof(CoreHooks).GetMethod(prefixName, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                        HarmonyInst.Patch(m, new HarmonyMethod(pre));
                        ok++;
                    }
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("[OptimizeClaw] 存档保护补丁失败 " + n + "：" + ex.Message);
                }
            }
            Reports.Add(new PatchReportRow
            {
                label = label,
                target = type.Name + " (" + names.Length + " 类写盘方法)",
                ok = ok > 0,
                detail = ok > 0 ? ("已挂接 " + ok + " 个重载") : "未找到任何方法"
            });
        }

        public static void UnpatchAll()
        {
            try
            {
                if (HarmonyInst != null) HarmonyInst.UnpatchSelf();
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[OptimizeClaw] UnpatchSelf 异常：" + ex.Message);
            }
        }
    }

    internal static class PatchExt
    {
        public static string FullDescriptionSafe(this MethodBase m)
        {
            try { return m.DeclaringType.Name + "::" + m.Name + "(" + m.GetParameters().Length + "参)"; }
            catch { return m.Name; }
        }
    }

    public static class SaveGuard
    {
        public static bool Active = false;
        public static string Reason = "";
        public static int BlockedCount = 0;
    }

    public static class CoreHooks
    {
        private static int _aiErr, _decErr, _npErr, _miniErr;

        // ---- 模拟计时 ----
        public static void SimFramePre(out long __state)
        {
            __state = Stopwatch.GetTimestamp();
        }

        public static void SimFramePost(long __state)
        {
            try
            {
                long now = Stopwatch.GetTimestamp();
                double ms = (now - __state) * 1000.0 / Stopwatch.Frequency;
                Metrics.RecordSimFrameMs(ms);
            }
            catch { }
        }

        public static void SimTickPre()
        {
            try { Metrics.RecordSimTick(); } catch { }
        }

        // ---- AI 错峰 ----
        public static bool AiPrefix(Actor __instance)
        {
            int stride = OptConfig.EffAiStride;
            if (stride <= 1) return true;
            try
            {
                if (!CanThrottle(__instance, stride)) return true;
                unchecked { Metrics.AiCheckedTotal++; }
                if (OnStrideSlot(__instance, stride))
                {
                    unchecked { Metrics.AiSkippedTotal++; }
                    return false;
                }
                return true;
            }
            catch
            {
                unchecked { _aiErr++; }
                if (_aiErr > 25)
                {
                    _aiErr = -1000000;
                    OptConfig.S.aiThrottle = false;
                    Debug.LogError("[OptimizeClaw] AI 错峰异常超过阈值，已自动熔断关闭该功能（原游戏逻辑正常放行）");
                }
                return true;
            }
        }

        public static bool DecisionPrefix(Actor __instance)
        {
            int stride = OptConfig.EffDecisionStride;
            if (stride <= 1) return true;
            try
            {
                if (SkipNow(__instance, stride)) return false;
                return true;
            }
            catch
            {
                unchecked { _decErr++; }
                if (_decErr > 25)
                {
                    _decErr = -1000000;
                    OptConfig.S.decisionThrottle = false;
                    Debug.LogError("[OptimizeClaw] 决策错峰异常超过阈值，已自动熔断关闭");
                }
                return true;
            }
        }

        private static bool SkipNow(Actor a, int stride)
        {
            if (!CanThrottle(a, stride)) return false;
            return OnStrideSlot(a, stride);
        }

        private static bool OnStrideSlot(Actor a, int stride)
        {
            long rawId = a.getID();
            long absId = rawId < 0 ? -rawId : rawId;
            long t = Metrics.SimTick % 0x40000000L;
            if (t < 0) t = -t;
            return (absId % stride) != (t % stride);
        }

        // 仅供自检调用的纯判定：true 表示「允许被错峰跳过」
        public static bool CanThrottle(Actor a, int stride)
        {
            if (a == null || stride <= 1) return false;
            try
            {
                // 与原版早退一致的集合：遇到这些情况直接让原版方法自己处理，不插手
                if (GameRefs.UpdateDone(a) || GameRefs.BehSkip(a)) return false;
                if (a.is_unconscious) return false;
                if (GameRefs.Possessed(a)) return false;
                if (a.asset == null || !a.asset.has_ai_system) return false;

                // 屏幕内一律全速
                if (GameRefs.Visible(a)) return false;
                // 战斗、移动、外力、滞空、磁石抓取
                if (GameRefs.AttackTarget(a) || GameRefs.Forces(a)) return false;
                if (a.is_moving) return false;
                if (a.position_height != 0f) return false;
                if (GameRefs.AttackedBy(a) != null) return false;
                if (GameRefs.IsInMagnet(a)) return false;
                if (GameRefs.InCombatTask(GameRefs.Ai(a))) return false;

                // 最爱、镜头跟随、玩家操控
                if (a.isFavorite()) return false;
                if (MoveCamera.getFocusUnit() == a) return false;
                if (a.isCameraFollowingUnit()) return false;
                if (ControllableUnit.count() > 0 && ControllableUnit.isControllingUnit(a)) return false;

                // 国王默认全速
                if (OptConfig.S.exemptKings && a.isKing()) return false;
                return true;
            }
            catch { return false; }
        }

        // ---- 名称牌：只有画面完全静止且鼠标不悬停时才隔帧刷新 ----
        private static Vector3 _npCamPos, _npMouse;
        private static float _npOrtho;
        private static bool _npInit;
        private static bool _npFlip;

        public static bool NameplatePrefix(NameplateManager __instance)
        {
            if (!OptConfig.EffNameplateThrottle)
            {
                _npInit = false;
                return true;
            }
            try
            {
                Camera cam = GameRefs.MainCam();
                if (cam == null) return true;

                Vector3 cp = cam.transform.position;
                float ortho = cam.orthographicSize;
                Vector3 mp = Vector3.zero;
                bool mpOk = true;
                try { mp = Input.mousePosition; } catch { mpOk = false; }

                bool hovered = false;
                try { hovered = __instance.cursor_over_text != null; } catch { }

                bool sameCam = _npInit &&
                    (cp - _npCamPos).sqrMagnitude < 0.000001f &&
                    Mathf.Abs(ortho - _npOrtho) < 0.0001f;
                bool sameMouse = !mpOk || (mp - _npMouse).sqrMagnitude < 0.25f;

                if (sameCam && sameMouse && !hovered && _npFlip)
                {
                    _npFlip = !_npFlip;
                    return false; // 静态画面的偶数帧跳过一次 UI 布局
                }

                _npCamPos = cp; _npOrtho = ortho; _npMouse = mp;
                _npInit = true;
                _npFlip = !_npFlip;
                return true;
            }
            catch
            {
                unchecked { _npErr++; }
                if (_npErr > 25) OptConfig.S.nameplateThrottle = false;
                return true;
            }
        }

        // ---- 小地图：pForceAll=true 的强制刷新绝不跳过；普通刷新按 Hz 限频，脏地块留在 HashSet 里下次合并重绘 ----
        private static float _lastMini = -10f;

        public static bool MinimapPrefix(bool __0)
        {
            float interval = OptConfig.EffMinimapInterval;
            if (interval <= 0f || __0) return true;
            try
            {
                float now = Time.unscaledTime;
                if (now - _lastMini < interval) return false;
                _lastMini = now;
                return true;
            }
            catch
            {
                unchecked { _miniErr++; }
                if (_miniErr > 25) OptConfig.S.minimapThrottle = false;
                return true;
            }
        }

        // ---- 滚轮防穿透：鼠标落在性能钳窗口/按钮上时，不让滚轮缩放地图 ----
        public static bool WheelGuard()
        {
            try { return !OptimizePanel.PointerOverUi; }
            catch { return true; }
        }

        // ---- 存档写盘保护 ----
        public static bool SaveGuardVoid()
        {
            if (SaveGuard.Active) unchecked { SaveGuard.BlockedCount++; }
            return !SaveGuard.Active;
        }
    }

    // 音频表现层轮询减负门控：只减少 FMOD 音量查询、缩放音效参数、区域声源计数的重复轮询。
    // 不跳过音乐播放、MusicBoxIdle、flags 清理或任何游戏模拟；关闭开关后下一帧立即放行原版逻辑。
    public static class AudioGate
    {
        private static float _nextVol = -1f, _nextFmod = -1f, _nextUnits = -1f, _nextTiles = -1f;
        public static long SkippedTotal = 0;
        private static int _err;

        // 纯时间门判定（也供自检直接测试：传入时间秒数，无副作用）
        public static bool ShouldRun(ref float nextAt, float now, float interval)
        {
            if (nextAt < 0f || now >= nextAt)
            {
                nextAt = now + interval;
                return true;
            }
            return false;
        }

        private static bool Gate(ref float nextAt, float interval)
        {
            if (!OptConfig.EffAudioThrottle) return true;
            float now = Time.realtimeSinceStartup;
            if (ShouldRun(ref nextAt, now, interval)) return true;
            unchecked { SkippedTotal++; }
            return false;
        }

        public static bool CheckVolumesPrefix()
        {
            try { return Gate(ref _nextVol, 0.2f); } catch { Err(); return true; }
        }
        public static bool MainFmodPrefix()
        {
            try { return Gate(ref _nextFmod, 0.1f); } catch { Err(); return true; }
        }
        public static bool CountUnitsPrefix()
        {
            try { return Gate(ref _nextUnits, 0.25f); } catch { Err(); return true; }
        }
        public static bool CountSpecialPrefix()
        {
            try { return Gate(ref _nextTiles, 0.25f); } catch { Err(); return true; }
        }

        private static void Err()
        {
            unchecked { _err++; }
            if (_err > 25)
            {
                _err = -1000000;
                OptConfig.S.audioThrottle = false;
                Debug.LogError("[OptimizeClaw] 音频节流异常超过阈值，已自动熔断关闭该功能（原游戏逻辑正常放行）");
            }
        }
    }

    public static class JobTuner
    {
        // 只允许动这一项经过 IL 核实的纯周期扫描任务；绝不碰计时器、移动、寻路、冻结、任务校验。
        private const string AllowedJobId = "b3_findEnemyTarget";

        private static readonly Dictionary<object, int> _orig = new Dictionary<object, int>();
        private static readonly HashSet<object> _seen = new HashSet<object>();
        private static FieldInfo _batchesField;
        private static FieldInfo _jobsPostField;
        private static readonly Dictionary<Type, FieldInfo> _idFieldByType = new Dictionary<Type, FieldInfo>();
        private static readonly Dictionary<Type, FieldInfo> _skipFieldByType = new Dictionary<Type, FieldInfo>();

        private static FieldInfo IdFieldOf(Type t)
        {
            if (t == null) return null;
            FieldInfo f;
            if (_idFieldByType.TryGetValue(t, out f) && f != null) return f;
            f = PatchHub.FindField(t, "id");
            _idFieldByType[t] = f;
            return f;
        }

        private static FieldInfo SkipFieldOf(object job)
        {
            if (job == null) return null;
            Type t = job.GetType();
            FieldInfo f;
            if (_skipFieldByType.TryGetValue(t, out f) && f != null) return f;
            f = PatchHub.FindField(t, "random_tick_skips");
            _skipFieldByType[t] = f;
            return f;
        }
        private static float _nextScan;
        public static int TunedCount = 0;
        public static string StatusKey = "init";
        public static int StatusParam = 0;
        public static int StatusCount = 0;
        public static string StatusExtra = "";
        public static string StatusText
        {
            get
            {
                switch (StatusKey)
                {
                    case "disabled": return Loc.T("未启用", "Disabled");
                    case "waiting": return Loc.T("等待世界加载", "Waiting for world");
                    case "nobatch": return Loc.T("未找到 _batches_active", "_batches_active not found");
                    case "tuned": return Loc.T("b3 索敌休眠上限 → ", "b3 target-scan skip → ") + StatusParam +
                                          Loc.T("（原生 5），覆盖任务 ", " (vanilla 5), jobs tuned: ") + StatusCount + Loc.T(" 个", "");
                    case "restored": return Loc.T("已精确还原原生 random_tick_skips", "Restored vanilla random_tick_skips");
                    case "error": return Loc.T("Job 调度异常：", "Job scheduler error: ") + StatusExtra;
                    case "restoredAll": return Loc.T("已全部还原", "All restored");
                    default: return Loc.T("未开始", "Not started");
                }
            }
        }

        public static void Tick(bool force)
        {
            if (!force && Time.unscaledTime < _nextScan) return;
            _nextScan = Time.unscaledTime + 1.5f;
            Sync();
        }

        public static void Sync()
        {
            SyncInternal(OptConfig.EffJobSkipB3);
        }

        private static void SyncInternal(int desired)
        {
            TunedCount = 0;
            try
            {
                var am = MapBox.instance != null ? MapBox.instance.units : null;
                if (am == null)
                {
                    if (_orig.Count > 0 && (desired < 0 || _orig.Count > 0)) { /* 世界已切换时旧批次不再活跃 */ }
                    StatusKey = desired < 0 ? "disabled" : "waiting";
                    return;
                }
                object jm = am.getJobManager();
                if (jm == null) return;
                if (_batchesField == null) _batchesField = PatchHub.FindField(jm.GetType(), "_batches_active");
                if (_batchesField == null) { StatusKey = "nobatch"; return; }

                var batches = _batchesField.GetValue(jm) as System.Collections.IEnumerable;
                if (batches == null) return;

                _seen.Clear();
                foreach (object batch in batches)
                {
                    if (batch == null) continue;
                    if (_jobsPostField == null) _jobsPostField = PatchHub.FindField(batch.GetType(), "jobs_post");
                    var jobs = _jobsPostField != null ? _jobsPostField.GetValue(batch) as System.Collections.IEnumerable : null;
                    if (jobs == null) continue;

                    foreach (object job in jobs)
                    {
                        if (job == null) continue;
                        var t = job.GetType();
                        var fid = IdFieldOf(t);
                        var fskip = SkipFieldOf(job);
                        if (fid == null || fskip == null) continue;
                        if (!AllowedJobId.Equals(fid.GetValue(job) as string)) continue;

                        _seen.Add(job);
                        if (!_orig.ContainsKey(job)) _orig[job] = (int)fskip.GetValue(job);

                        if (desired > 0)
                        {
                            if ((int)fskip.GetValue(job) != desired) fskip.SetValue(job, desired);
                            TunedCount++;
                        }
                        else
                        {
                            int orig = _orig[job];
                            if ((int)fskip.GetValue(job) != orig) fskip.SetValue(job, orig);
                        }
                    }
                }

                // 批次已销毁/不再活跃的 Job：先恢复原值，再从跟踪表移除（防止跨世界残留）
                var deadKeys = new List<object>();
                foreach (var kv in _orig)
                {
                    if (!_seen.Contains(kv.Key))
                    {
                        try
                        {
                            var fskip = SkipFieldOf(kv.Key);
                            if (fskip != null) fskip.SetValue(kv.Key, kv.Value);
                        }
                        catch { }
                        deadKeys.Add(kv.Key);
                    }
                }
                foreach (var k in deadKeys) _orig.Remove(k);

                if (desired > 0)
                {
                    StatusKey = "tuned"; StatusParam = desired; StatusCount = TunedCount;
                }
                else
                {
                    StatusKey = "restored";
                }
            }
            catch (Exception ex)
            {
                StatusKey = "error"; StatusExtra = ex.Message;
            }
        }

        // 自检用：返回原生值映射快照并执行一次恢复校验，不改变当前最终启用状态
        public static string VerifyApplyAndRestore(out bool pass)
        {
            pass = false;
            try
            {
                SyncInternal(19);
                int origCount = _orig.Count;
                SyncInternal(-1); // 恢复原值
                bool restoredOk = origCount > 0;
                if (restoredOk)
                {
                    // 抽样检查 _seen 中当前活跃 job 已回到 orig
                    foreach (var kv in _orig)
                    {
                        var fskip = SkipFieldOf(kv.Key);
                        if (fskip != null && (int)fskip.GetValue(kv.Key) != kv.Value) { restoredOk = false; break; }
                    }
                }
                SyncInternal(OptConfig.EffJobSkipB3);
                pass = restoredOk;
                return (pass ? Loc.T("通过", "PASS") : Loc.T("未验证到活跃批次", "no active batches verified")) +
                       Loc.T("（跟踪 b3 任务 ", " (tracking ") + origCount +
                       Loc.T(" 个；当前期望休眠参数 ", " b3 jobs; expected skip = ") + OptConfig.EffJobSkipB3 + ")";
            }
            catch (Exception ex)
            {
                Sync();
                pass = false;
                return Loc.T("异常：", "Error: ") + ex.Message;
            }
        }

        public static void RestoreAll()
        {
            try
            {
                foreach (var kv in _orig)
                {
                    var fskip = SkipFieldOf(kv.Key);
                    if (fskip != null) fskip.SetValue(kv.Key, kv.Value);
                }
                _orig.Clear();
                TunedCount = 0;
                StatusKey = "restoredAll";
            }
            catch { }
        }
    }

    public static class DebugCleaner
    {
        // 只清理纯视觉调试线与 AI 计时器开关，绝不碰 System* 游戏逻辑开关和默认开启项
        private static readonly string[] Names =
        {
            "BenchAiEnabled",
            "ArrowsUnitsAttackTargets", "ArrowUnitsBehActorTarget", "ArrowsUnitsPaths",
            "ArrowsUnitsNavigationTargets", "ArrowsUnitsHeight", "ArrowsOnlyForCursorCities",
            "CursorUnitAttackRange", "CursorUnitAttackChunks", "CursorCityZoneRange",
            "CursorEnemyFinderChunks", "CursorChunk", "CityZones", "ChunkBounds",
            "ChunksDirty", "DebugZones", "TargetedBy", "DrawCitizenJobIcons",
            "DrawCitizenJobIconsAll"
        };

        private static readonly HashSet<DebugOption> _wasOn = new HashSet<DebugOption>();
        private static readonly List<DebugOption> _resolved = new List<DebugOption>();
        private static float _nextCheck;

        public static void InitResolve()
        {
            _resolved.Clear();
            foreach (string n in Names)
            {
                try
                {
                    object v = Enum.Parse(typeof(DebugOption), n, false);
                    _resolved.Add((DebugOption)v);
                }
                catch { }
            }
        }

        public static void Tick()
        {
            if (Time.unscaledTime < _nextCheck) return;
            _nextCheck = Time.unscaledTime + 3f;
            Sync();
        }

        public static void Sync()
        {
            try
            {
                if (!OptConfig.EffDebugCleanup)
                {
                    RestoreAll();
                    return;
                }
                foreach (var opt in _resolved)
                {
                    try
                    {
                        if (DebugConfig.isOn(opt))
                        {
                            _wasOn.Add(opt);
                            DebugConfig.setOption(opt, false, false);
                        }
                    }
                    catch { }
                }
            }
            catch { }
        }

        public static void RestoreAll()
        {
            foreach (var opt in _wasOn)
            {
                try { DebugConfig.setOption(opt, true, false); } catch { }
            }
            _wasOn.Clear();
        }

        public static int RestorableCount { get { return _wasOn.Count; } }
    }

    public static class SmartGc
    {
        private static long _lastMem;
        private static float _lastCollect = -100f;
        public static int LastActionKind = 0; // 0=尚未触发, 1=自动低峰回收, 2=手动完整 GC
        public static long LastBeforeMb, LastAfterMb;
        public static string LastAction
        {
            get
            {
                if (LastActionKind == 1)
                    return Loc.T("暂停期低峰回收 gen0/gen1（", "Idle-pause GC gen0/gen1 (") + LastBeforeMb + " MB → " + LastAfterMb + " MB)";
                if (LastActionKind == 2)
                    return Loc.T("手动完整 GC：", "Manual full GC: ") + LastBeforeMb + " MB → " + LastAfterMb + " MB";
                return Loc.T("尚未触发（仅在暂停时按需进行）", "Not triggered yet (only runs on demand while paused)");
            }
        }

        public static void Tick()
        {
            if (!OptConfig.EffSmartGc || BenchmarkRunner.Running) return;
            float now = Time.unscaledTime;
            if (now - _lastCollect < 3f) return;
            _lastCollect = now;

            long mem = GC.GetTotalMemory(false);
            bool paused = false;
            try
            {
                paused = Config.paused || GameRefs.GetMapPaused(MapBox.instance);
                if (SmoothLoader.isLoading()) paused = false;
            }
            catch { paused = false; }

            if (!paused)
            {
                _lastMem = mem;
                return;
            }
            if (_lastMem <= 0) _lastMem = mem;
            if (mem - _lastMem > 32L * 1024 * 1024 && now - _lastCollectFull > 20f)
            {
                _lastCollectFull = now;
                _lastCollect = now;
                GC.Collect(1, GCCollectionMode.Optimized, false);
                _lastMem = GC.GetTotalMemory(false);
                LastActionKind = 1;
                LastBeforeMb = mem / (1024 * 1024);
                LastAfterMb = _lastMem / (1024 * 1024);
            }
        }

        private static float _lastCollectFull = -100f;

        public static void FullCollectNow()
        {
            long before = GC.GetTotalMemory(false);
            GC.Collect();
            long after = GC.GetTotalMemory(false);
            _lastMem = after;
            LastActionKind = 2;
            LastBeforeMb = before / (1024 * 1024);
            LastAfterMb = after / (1024 * 1024);
        }
    }
}
