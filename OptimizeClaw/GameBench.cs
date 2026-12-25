using System;
using System.Collections.Generic;
using System.Reflection;
using Unity.Profiling;
using UnityEngine;

namespace OptimizeClaw
{
    public sealed class BenchItem
    {
        public string Id = "";
        public string Label = "";
        public float Ms = 0f;
        public float SharePct = 0f;
    }

    // 只读观测：接入游戏自带的 Bench 子系统计时与 Unity ProfilerRecorder 帧分解。
    // 不写任何游戏模拟数据；关闭 nativeBench 或卸载模组时精确还原 bench_enabled 原值并释放 Recorder。
    public static class GameBench
    {
        public static List<BenchItem> Rows = new List<BenchItem>();
        public static List<BenchItem> MusicInner = new List<BenchItem>();
        public static float MainBenchMs = 0f;
        public static float MusicBoxMs = 0f;
        public static float MainThreadMs = 0f;
        public static float RenderThreadMs = 0f;
        public static float GcAllocKb = 0f;
        private static int _recorderOkCount = -1;
        public static string RecorderInfo
        {
            get
            {
                if (_recorderOkCount < 0) return Loc.T("初始化中", "Initializing...");
                if (_recorderOkCount > 0)
                    return Loc.T("引擎帧分解采集已启用（", "Engine frame breakdown active (") + _recorderOkCount + Loc.T("/3 项）", "/3 counters)");
                return Loc.T("原生 Bench 子系统采集就绪（正式版游戏不开放引擎 ProfilerRecorder，线程细分以原生 Bench 为准）",
                             "Native Bench subsystem timers ready (ProfilerRecorder is unavailable in release builds; see native Bench timings)");
            }
        }

        // 基准测试每阶段对 GameBench 0.5s 快照的均值累加（消除单点抖动）
        public static bool PhaseAccumActive = false;
        public static double PhaseMusicSum, PhasePanelSum, PhaseLightSum, PhaseNameplateSum, PhaseMapboxSum, PhaseSpriteSum;
        public static int PhaseBenchSamples = 0;

        public static void BeginPhaseAccum()
        {
            PhaseMusicSum = 0; PhasePanelSum = 0; PhaseLightSum = 0; PhaseNameplateSum = 0; PhaseMapboxSum = 0; PhaseSpriteSum = 0;
            PhaseBenchSamples = 0;
            PhaseAccumActive = true;
        }

        public static void EndPhaseAccum(out float musicMs, out float panelMs, out float lightMs, out float npMs, out float mapboxMs, out float spriteMs)
        {
            PhaseAccumActive = false;
            float n = Mathf.Max(1, PhaseBenchSamples);
            musicMs = (float)(PhaseMusicSum / n);
            panelMs = (float)(PhasePanelSum / n);
            lightMs = (float)(PhaseLightSum / n);
            npMs = (float)(PhaseNameplateSum / n);
            mapboxMs = (float)(PhaseMapboxSum / n);
            spriteMs = (float)(PhaseSpriteSum / n);
        }

        private static void AccumulatePhase()
        {
            if (!PhaseAccumActive || Rows.Count == 0) return;
            float m = 0f, p = 0f, l = 0f, n = 0f, mb = 0f, sp = 0f;
            for (int i = 0; i < Rows.Count; i++)
            {
                var r = Rows[i];
                if (r.Id == "music_box") m = r.Ms;
                else if (r.Id == "update_panel") p = r.Ms;
                else if (r.Id == "light_renderer") l = r.Ms;
                else if (r.Id == "nameplates") n = r.Ms;
                else if (r.Id == "mapbox_update_1") mb = r.Ms;
                else if (r.Id == "update_sprite_constructor") sp = r.Ms;
            }
            PhaseMusicSum += m; PhasePanelSum += p; PhaseLightSum += l; PhaseNameplateSum += n; PhaseMapboxSum += mb; PhaseSpriteSum += sp;
            PhaseBenchSamples++;
        }

        private static FieldInfo _fiBenchEnabled;
        private static MethodInfo _miGetAvg;
        private static bool _resolved, _hasOrig, _origBenchEnabled;
        private static bool _recInit;
        private static ProfilerRecorder _recMain, _recRender, _recGc;
        private static float _nextSample = -1f;

                private static readonly string[,] Subs =
        {
            { "mapbox_update_1", "世界模拟(mapbox_update_1)" },
            { "update_sprite_constructor", "精灵构造(update_sprite_constructor)" },
            { "nameplates", "名称牌(nameplates)" },
            { "light_renderer", "光照渲染(light_renderer)" },
            { "music_box", "音乐音效(music_box)" },
            { "update_panel", "统计面板(update_panel)" },
            { "quality_changer", "画质自适应(quality_changer)" },
            { "update_controls", "玩家输入(update_controls)" },
            { "zone_camera", "区块镜头(zone_camera)" },
            { "move_camera", "镜头移动(move_camera)" },
            { "battle_keeper", "战斗管理(battle_keeper)" },
            { "zone_selection_effect", "选区特效" },
            { "unit_select_effect", "选中单位特效" },
            { "auto_save", "自动存档检查" },
            { "send_to_sql", "历史库写库" },
            { "update_shake", "镜头震动" },
            { "update_finish", "收尾检查" },
            { "end_checks", "末段检查(end_checks)" },
            { "auto_tester", "自动测试(auto_tester)" }
        };
private static readonly string[,] MusicSubs =
        {
            { "countZonesUnits", "统计区域单位声源" },
            { "countSpecialTiles", "统计特殊地块声源" },
            { "checkUnitsParams", "单位音效参数" },
            { "update_fmod_params", "FMOD主参数" },
            { "check_volume", "音量/VCA检查" },
            { "check_environment", "环境音效检查" }
        };

        public static void SyncEnable()
        {
            try
            {
                if (!_resolved)
                {
                    _resolved = true;
                    _fiBenchEnabled = typeof(Bench).GetField("bench_enabled", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                    _miGetAvg = typeof(Bench).GetMethod("getBenchResultAsDouble", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic,
                        null, new Type[] { typeof(string), typeof(string), typeof(bool) }, null);
                    if (_fiBenchEnabled != null && _fiBenchEnabled.FieldType == typeof(bool))
                    {
                        _origBenchEnabled = (bool)_fiBenchEnabled.GetValue(null);
                        _hasOrig = true;
                    }
                }
                if (!_hasOrig || _fiBenchEnabled == null) return;
                bool want = OptConfig.S.nativeBench;
                bool cur = (bool)_fiBenchEnabled.GetValue(null);
                if (want && !cur) _fiBenchEnabled.SetValue(null, true);
                else if (!want && cur && cur != _origBenchEnabled) _fiBenchEnabled.SetValue(null, _origBenchEnabled);
            }
            catch { }
        }

        public static void RestoreBench()
        {
            try
            {
                if (_hasOrig && _fiBenchEnabled != null) _fiBenchEnabled.SetValue(null, _origBenchEnabled);
            }
            catch { }
            try { if (_recMain.Valid) _recMain.Dispose(); } catch { }
            try { if (_recRender.Valid) _recRender.Dispose(); } catch { }
            try { if (_recGc.Valid) _recGc.Dispose(); } catch { }
            _recInit = false;
            _recorderOkCount = -1;
        }

        public static void Tick()
        {
            float now = Time.realtimeSinceStartup;
            if (now < _nextSample) return;
            _nextSample = now + 0.5f;
            try { SyncEnable(); } catch { }
            try { SampleRecorders(); } catch { }
            try { SampleBench(); } catch { }
        }

        private static void InitRecorders()
        {
            _recInit = true;
            int okCount = 0;
            try
            {
                _recMain = new ProfilerRecorder(ProfilerCategory.Internal, "Main Thread", 30, ProfilerRecorderOptions.StartImmediately);
                if (_recMain.Valid) okCount++;
            }
            catch { }
            try
            {
                _recRender = new ProfilerRecorder(ProfilerCategory.Internal, "Render Thread", 30, ProfilerRecorderOptions.StartImmediately);
                if (_recRender.Valid) okCount++;
            }
            catch { }
            try
            {
                _recGc = new ProfilerRecorder(ProfilerCategory.Memory, "GC Alloc In Frame", 30, ProfilerRecorderOptions.StartImmediately);
                if (!_recGc.Valid) { try { _recGc.Dispose(); } catch { } }
            }
            catch { }
            if (!_recGc.Valid)
            {
                try
                {
                    _recGc = new ProfilerRecorder(ProfilerCategory.Memory, "GC Allocated In Frame", 30, ProfilerRecorderOptions.StartImmediately);
                }
                catch { }
            }
            if (_recGc.Valid) okCount++;
            _recorderOkCount = okCount;
        }

        private static void SampleRecorders()
        {
            if (!_recInit) InitRecorders();
            try
            {
                if (_recMain.Valid) MainThreadMs = ConvertTimeMs(_recMain);
                if (_recRender.Valid) RenderThreadMs = ConvertTimeMs(_recRender);
                if (_recGc.Valid)
                {
                    double v = _recGc.LastValueAsDouble;
                    string ut = _recGc.UnitType.ToString();
                    if (ut.IndexOf("Byte", StringComparison.OrdinalIgnoreCase) >= 0 || v > 4096.0) v /= 1024.0;
                    GcAllocKb = Mathf.Clamp((float)v, 0f, 1024f * 1024f);
                }
            }
            catch { }
        }

        private static float ConvertTimeMs(ProfilerRecorder r)
        {
            double v = r.LastValueAsDouble;
            string ut = r.UnitType.ToString();
            if (ut == "TimeNanoseconds") v /= 1000000.0;
            else if (ut == "TimeMicroseconds") v /= 1000.0;
            else if (ut != "TimeMilliseconds") { if (v > 10000.0) v /= 1000000.0; }
            return Mathf.Clamp((float)v, 0f, 10000f);
        }

        private static void SampleBench()
        {
            Rows.Clear();
            MusicInner.Clear();
            MainBenchMs = 0f;
            MusicBoxMs = 0f;
            if (!_hasOrig || _fiBenchEnabled == null || _miGetAvg == null) return;
            bool enabled = false;
            try { enabled = (bool)_fiBenchEnabled.GetValue(null); } catch { }
            if (!enabled) return;

            double mainSec = ReadAvgSec("game_total", "main");
            var list = new List<BenchItem>();
            float mainMs = mainSec > 0 ? (float)(mainSec * 1000.0) : 0f;
            for (int i = 0; i < Subs.GetLength(0); i++)
            {
                string id = Subs[i, 0];
                double sec = ReadAvgSec(id, "game_total");
                if (sec < 0) continue;
                float ms = (float)(sec * 1000.0);
                if (ms < 0f || ms > 5000f) continue;
                list.Add(new BenchItem { Id = id, Label = Subs[i, 1], Ms = ms });
            }
            MainBenchMs = mainMs > 0.01f ? mainMs : 0f;
            float denom = mainMs > 0.01f ? mainMs : (MainThreadMs > 0.01f ? MainThreadMs : Metrics.AvgFrameMs);
            foreach (var item in list)
            {
                item.SharePct = denom > 0.01f ? item.Ms * 100f / denom : 0f;
                if (item.Id == "music_box") MusicBoxMs = item.Ms;
            }
            list.Sort((a, b) => b.Ms.CompareTo(a.Ms));
            Rows = list;

            var mlist = new List<BenchItem>();
            for (int i = 0; i < MusicSubs.GetLength(0); i++)
            {
                double sec = ReadAvgSec(MusicSubs[i, 0], "music_box");
                if (sec < 0) continue;
                float ms = (float)(sec * 1000.0);
                if (ms < 0f || ms > 1000f) continue;
                mlist.Add(new BenchItem { Id = MusicSubs[i, 0], Label = MusicSubs[i, 1], Ms = ms });
            }
            mlist.Sort((a, b) => b.Ms.CompareTo(a.Ms));
            MusicInner = mlist;
            AccumulatePhase();
        }

        private static double ReadAvgSec(string id, string group)
        {
            try
            {
                object v = _miGetAvg.Invoke(null, new object[] { id, group, true });
                if (v is double)
                {
                    double d = (double)v;
                    if (double.IsNaN(d) || double.IsInfinity(d) || d < 0) return -1;
                    return d;
                }
            }
            catch { }
            return -1;
        }

        public static string ShortSummary(int maxCount)
        {
            var sb = new System.Text.StringBuilder();
            int n = 0;
            for (int i = 0; i < Rows.Count && n < maxCount; i++)
            {
                if (Rows[i].Ms <= 0.005f) continue;
                if (n > 0) sb.Append("; ");
                sb.Append(Rows[i].Id).Append("=").Append(Rows[i].Ms.ToString("0.00")).Append("ms");
                n++;
            }
            return sb.ToString();
        }

        public static string MusicInnerSummary()
        {
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < MusicInner.Count && i < 4; i++)
            {
                if (i > 0) sb.Append(" · ");
                sb.Append(Loc.MusicSubLabel(MusicInner[i].Id, MusicInner[i].Label)).Append(" ").Append(MusicInner[i].Ms.ToString("0.00")).Append("ms");
            }
            return sb.ToString();
        }
    }
}
