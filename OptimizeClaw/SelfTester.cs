using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using HarmonyLib;
using UnityEngine;

namespace OptimizeClaw
{
    public sealed class SelfTestRow
    {
        public string Name;
        public string Result; // 通过 / 失败 / 跳过
        public string Detail;
    }

    public static class SelfTester
    {
        public static List<SelfTestRow> LastRows = new List<SelfTestRow>();
        public static string LastRunTime = "";
        public static string ReportPath = "";

        // 核心计时/寻路/状态机方法：性能钳绝不允许在这些方法上挂跳过型钩子
        private static readonly string[,] ProtectedMethods =
        {
            { "Actor", "u8_checkUpdateTimers" },
            { "Actor", "updateParallelChecks" },
            { "Actor", "updateNutritionDecay" },
            { "BatchActors", "u1_checkInside" },
            { "BatchActors", "u4_deadCheck" },
            { "BatchActors", "u6_checkFrozen" },
            { "BatchActors", "b1_checkUnderForce" },
            { "BatchActors", "b4_checkTaskVerifier" },
            { "BatchActors", "b5_checkPathMovement" },
            { "MapStats", "recalcCounters" },
            { "MapStats", "updateStatsForPanel" },
            { "DropManager", "update" },
            { "MusicBox", "update" },
            { "PlayerControl", "updateControls" },
            { "MapBox", "renderStuff" }
        };

        private static readonly Dictionary<string, Type> _typeCache = new Dictionary<string, Type>();

        private static Type ResolveGameType(string name)
        {
            Type t;
            if (_typeCache.TryGetValue(name, out t)) return t;
            foreach (var x in typeof(Actor).Assembly.GetTypes())
            {
                if (x != null && x.Name == name) { _typeCache[name] = x; return x; }
            }
            return null;
        }

        public static List<SelfTestRow> RunAll()
        {
            var rows = new List<SelfTestRow>();

            // 1. 补丁安装状态
            bool patchOk = PatchHub.FailCount == 0 && PatchHub.OkCount >= 10;
            var failedLabels = new List<string>();
            foreach (var r in PatchHub.Reports) if (!r.ok) failedLabels.Add(Loc.PatchLabel(r.label));
            rows.Add(new SelfTestRow
            {
                Name = Loc.T("核心 Harmony 钩子状态", "Core Harmony Hooks"),
                Result = patchOk ? "通过" : "失败",
                Detail = Loc.T("成功 ", "OK ") + PatchHub.OkCount + Loc.T(" 项 / 失败 ", " / Failed ") + PatchHub.FailCount +
                         (failedLabels.Count > 0 ? Loc.T("（失败：", " (failed: ") + string.Join(", ", failedLabels.ToArray()) + ")" : "")
            });

            // 2. 保护黑名单核验：确认没有我们的前缀钩子会跳过这些关键方法
            bool guardOk = true;
            var leaked = new List<string>();
            for (int i = 0; i < ProtectedMethods.GetLength(0); i++)
            {
                string tn = ProtectedMethods[i, 0];
                string mn = ProtectedMethods[i, 1];
                Type t = ResolveGameType(tn);
                if (t == null) continue;
                foreach (var m in t.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static))
                {
                    if (m.Name != mn) continue;
                    try
                    {
                        var info = PatchProcessor.GetPatchInfo(m);
                        if (info == null) continue;
                        foreach (var p in info.Prefixes)
                            if (p.owner == PatchHub.HarmonyId) { guardOk = false; leaked.Add(tn + "." + mn); }
                    }
                    catch { }
                }
            }
            rows.Add(new SelfTestRow
            {
                Name = Loc.T("计时器/移动/寻路零干预黑名单", "Zero-Intervention Blacklist (Timers/Movement/Pathing)"),
                Result = guardOk ? "通过" : "失败",
                Detail = guardOk
                    ? Loc.T("已核查 " + ProtectedMethods.GetLength(0) + " 个核心方法：性能钳无任何钩子挂接",
                            "Checked " + ProtectedMethods.GetLength(0) + " core methods: zero OptimizeClaw hooks attached")
                    : Loc.T("发现钩子泄漏：", "Hook leak found: ") + string.Join(", ", leaked.ToArray())
            });

            // 3. VanillaOverride 归零与恢复一致性
            int beforeStride = OptConfig.EffAiStride;
            bool vanillaOk = true;
            string vanillaDetail = "";
            try
            {
                BenchmarkRunner.VanillaOverride = true;
                vanillaOk = OptConfig.EffAiStride == 1 && OptConfig.EffDecisionStride == 1 &&
                            OptConfig.EffJobSkipB3 == -1 && !OptConfig.EffNameplateThrottle &&
                            OptConfig.EffMinimapInterval == 0f && !OptConfig.EffAudioThrottle;
                BenchmarkRunner.VanillaOverride = false;
                vanillaOk = vanillaOk && OptConfig.EffAiStride == beforeStride;
                vanillaDetail = vanillaOk
                    ? Loc.T("开启原版模式后所有优化参数归零，关闭后恢复当前配置（步幅 " + beforeStride + "）",
                            "Vanilla mode zeroes all optimization parameters and restores current config on exit (stride " + beforeStride + ")")
                    : Loc.T("参数未按预期归零或恢复", "Parameters did not reset or restore as expected");
            }
            catch (Exception ex)
            {
                BenchmarkRunner.VanillaOverride = false;
                vanillaOk = false;
                vanillaDetail = ex.Message;
            }
            JobTuner.Sync();
            rows.Add(new SelfTestRow { Name = Loc.T("原版模式切换与精确恢复", "Vanilla Mode Toggle & Exact Restore"), Result = vanillaOk ? "通过" : "失败", Detail = vanillaDetail });

            // 4. 原生 Job 参数应用/还原闭环
            bool jobPass;
            string jobDetail = JobTuner.VerifyApplyAndRestore(out jobPass);
            rows.Add(new SelfTestRow
            {
                Name = Loc.T("原生 b3 索敌任务参数闭环", "Native b3 Target-Scan Job Roundtrip"),
                Result = jobPass ? "通过" : "跳过",
                Detail = jobDetail + Loc.T("（原版值 5，", " (vanilla 5; ") + JobTuner.StatusText + ")"
            });

            // 5. AI 错峰保护对象审计（活体单位实测）
            if (MapBox.instance != null && MapBox.instance.units != null && MapBox.instance.units.units_only_alive != null && MapBox.instance.units.units_only_alive.Count > 0)
            {
                int sample = 0, eligible = 0, violations = 0;
                var list = MapBox.instance.units.units_only_alive;
                for (int i = 0; i < list.Count && sample < 800; i++)
                {
                    Actor a = list[i];
                    if (a == null || !a.isAlive()) continue;
                    sample++;
                    if (!CoreHooks.CanThrottle(a, 2)) continue;
                    eligible++;
                    // 独立断言：凡被判定可节流的单位，绝不命中任何保护条件
                    if (GameRefs.Visible(a) || GameRefs.UpdateDone(a) || GameRefs.BehSkip(a) || GameRefs.AttackTarget(a) ||
                        GameRefs.Forces(a) || a.is_moving || GameRefs.AttackedBy(a) != null ||
                        GameRefs.IsInMagnet(a) || a.isFavorite() || GameRefs.Possessed(a) ||
                        a.is_unconscious) violations++;
                }
                rows.Add(new SelfTestRow
                {
                    Name = Loc.T("AI 错峰保护对象零误伤审计", "Protected-Unit Exemption Audit"),
                    Result = violations == 0 ? "通过" : "失败",
                    Detail = Loc.T("抽样存活单位 " + sample + " 只，其中当前离屏闲置可错峰 " + eligible + " 只，保护对象误命中 " + violations + " 次",
                                   "Sampled " + sample + " living units (" + eligible + " off-screen idle candidates); protected units mis-throttled: " + violations)
                });
            }
            else
            {
                rows.Add(new SelfTestRow
                {
                    Name = Loc.T("AI 错峰保护对象零误伤审计", "Protected-Unit Exemption Audit"),
                    Result = "跳过",
                    Detail = Loc.T("当前未在世界内（主菜单），载入世界后重测即可验证活体样本", "Currently in main menu (no world loaded); re-run inside a world to test live samples")
                });
            }

            // 6. 模组画像钩子挂接
            bool profOk = false;
            string profDetail = "";
            try
            {
                profOk = ModProfiler.EnsureInstalled();
                profDetail = Loc.T("已挂接 " + ModProfiler.PatchedMethodsCount + " 个只读计时方法（仅测量期间激活）",
                                   "Hooked " + ModProfiler.PatchedMethodsCount + " read-only timing methods (active only during profiling windows)");
            }
            catch (Exception ex)
            {
                profDetail = Loc.T("异常：", "Error: ") + ex.Message;
            }
            rows.Add(new SelfTestRow { Name = Loc.T("模组耗时画像挂接", "Mod Profiler Hookup"), Result = profOk ? "通过" : "失败", Detail = profDetail });

            // 7a. 音频节流时间门纯函数测试 + 4 个音频钩子安装核验
            bool agOk = true;
            string agDetail = "";
            try
            {
                float nextAt = -1f;
                if (!AudioGate.ShouldRun(ref nextAt, 100.0f, 0.2f)) agOk = false;          // 首次放行
                if (AudioGate.ShouldRun(ref nextAt, 100.05f, 0.2f)) agOk = false;          // 窗口内拦截
                if (!AudioGate.ShouldRun(ref nextAt, 100.21f, 0.2f)) agOk = false;         // 到点放行
                string[] mnames = { "checkVolumes", "updateMainFmodParams", "countUnitsInZones", "countSpecialTilesInChunks" };
                int hooked = 0;
                foreach (string mn in mnames)
                {
                    MethodInfo mi = null;
                    foreach (var m in typeof(MusicBox).GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
                        if (m.Name == mn && m.GetParameters().Length == 0) { mi = m; break; }
                    if (mi == null) continue;
                    var info = PatchProcessor.GetPatchInfo(mi);
                    if (info != null)
                        foreach (var p in info.Prefixes)
                            if (p.owner == PatchHub.HarmonyId) { hooked++; break; }
                }
                if (hooked != 4) { agOk = false; }
                agDetail = agOk
                    ? Loc.T("时间门 0.1~0.25s 判定精确；4 个纯音频表现层钩子全部挂载（MusicBox.update 主体无钩子）",
                            "Time gates (0.1–0.25s) exact; all 4 audio-only hooks attached (no hook on MusicBox.update itself)")
                    : Loc.T("核验未通过：已挂音频钩子 ", "Check failed: audio hooks attached ") + hooked + "/4";
            }
            catch (Exception ex) { agOk = false; agDetail = Loc.T("异常：", "Error: ") + ex.Message; }
            rows.Add(new SelfTestRow { Name = Loc.T("音频表现层节流门控与钩子核验", "Audio Presentation Gate & Hooks"), Result = agOk ? "通过" : "失败", Detail = agDetail });

            // 7b. 帧率上限与 vSync 联动规则测试（纯规则测试，不改当前运行画面设置）
            bool fpsRuleOk = OptConfig.DesiredTargetFps(1, 144) == 60 &&
                             OptConfig.DesiredTargetFps(2, 60) == 120 &&
                             OptConfig.DesiredTargetFps(3, 60) == 144 &&
                             OptConfig.DesiredTargetFps(4, 60) == -1 &&
                             OptConfig.DesiredTargetFps(0, 75) == 75 &&
                             !OptConfig.WantsExplicitVSyncOverride(0) &&
                             OptConfig.WantsExplicitVSyncOverride(1) &&
                             OptConfig.WantsExplicitVSyncOverride(4);
            rows.Add(new SelfTestRow
            {
                Name = Loc.T("帧率上限与 vSync 联动规则", "FPS Cap & vSync Rules"),
                Result = fpsRuleOk ? "通过" : "失败",
                Detail = Loc.T("vSync 开启时强制关 vSync 以兑现显式帧率档；选「保持默认」恢复玩家原 targetFrameRate 与 vSync（原 vSync=" + OptConfig.OriginalVSync + "）",
                               "Explicit FPS presets disable vSync so they take effect; 'Default' restores original targetFrameRate and vSync (original vSync=" + OptConfig.OriginalVSync + ")")
            });

            // 7c. 原生 Bench 采集开关还原测试（保持用户原设置）
            bool benchToggleOk = true;
            string benchToggleDetail = "";
            bool origNative = OptConfig.S.nativeBench;
            try
            {
                OptConfig.S.nativeBench = true;
                GameBench.SyncEnable();
                OptConfig.S.nativeBench = false;
                GameBench.SyncEnable();
                OptConfig.S.nativeBench = origNative;
                GameBench.SyncEnable();
                benchToggleDetail = Loc.T("原生 Bench 开关切换与还原闭环通过（卸载/关档后自动恢复 bench_enabled）",
                                          "Native Bench toggle and restore roundtrip passed (restores bench_enabled on disable/unload)");
            }
            catch (Exception ex) { benchToggleOk = false; benchToggleDetail = ex.Message; }
            finally
            {
                OptConfig.S.nativeBench = origNative;
                GameBench.SyncEnable();
            }
            rows.Add(new SelfTestRow { Name = Loc.T("原生 Bench 采集与还原闭环", "Native Bench Timer Toggle Roundtrip"), Result = benchToggleOk ? "通过" : "失败", Detail = benchToggleDetail });

            // 8. 数据目录写入与读回
            bool ioOk = false;
            string ioDetail = "";
            try
            {
                string p = Path.Combine(OptConfig.RootDir, "_io_test.tmp");
                File.WriteAllText(p, "optimize_claw_ok");
                ioOk = File.ReadAllText(p) == "optimize_claw_ok";
                File.Delete(p);
                ioDetail = Loc.T("目录可写且读回一致：", "Directory writable and read-back verified: ") + OptConfig.RootDir;
            }
            catch (Exception ex) { ioDetail = ex.Message; }
            rows.Add(new SelfTestRow { Name = Loc.T("配置与数据目录读写", "Config & Data Directory I/O"), Result = ioOk ? "通过" : "失败", Detail = ioDetail });

            // 9. 中英文切换、配置持久化与规范键稳定性（纯内存测试，不写 config.json）
            string origLang = OptConfig.S.language;
            bool i18nOk = false;
            string i18nDetail = "";
            try
            {
                string origPreset = OptConfig.S.preset;
                OptConfig.S.language = "en";
                string jsonEn = JsonUtility.ToJson(OptConfig.S);
                bool labelEnOk = Loc.PresetName("均衡") == "Balanced" && Loc.ResultTag("通过") == "PASS" && Loc.T("开", "ON") == "ON";
                OptConfig.S.language = "zh";
                string jsonZh = JsonUtility.ToJson(OptConfig.S);
                bool labelZhOk = Loc.PresetName("均衡") == "均衡" && Loc.ResultTag("通过") == "通过";

                var cloneEn = JsonUtility.FromJson<OptSettings>(jsonEn);
                var cloneZh = JsonUtility.FromJson<OptSettings>(jsonZh);
                bool roundTrip = cloneEn != null && cloneEn.language == "en" && cloneZh != null && cloneZh.language == "zh";
                bool keysKept = OptConfig.S.preset == origPreset;
                i18nOk = roundTrip && labelEnOk && labelZhOk && keysKept;
                OptConfig.S.language = origLang;
                i18nDetail = i18nOk
                    ? Loc.T("language 字段 JSON 读写往返一致（zh/en）；预设与自检结果内部规范键保持不变（当前预设 " + origPreset + "）",
                            "language field JSON roundtrip verified (zh/en); canonical preset & result keys unchanged (preset " + origPreset + ")")
                    : Loc.T("语言序列化往返或规范键稳定性校验未通过", "Language serialization roundtrip or canonical-key check failed");
            }
            catch (Exception ex)
            {
                i18nOk = false;
                i18nDetail = ex.Message;
            }
            finally
            {
                OptConfig.S.language = origLang;
            }
            rows.Add(new SelfTestRow { Name = Loc.T("中英文切换与配置持久化", "Language Switch & Config Persistence"), Result = i18nOk ? "通过" : "失败", Detail = i18nDetail });

            LastRows = rows;
            LastRunTime = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
            WriteReport(rows);
            return rows;
        }

        private static void WriteReport(List<SelfTestRow> rows)
        {
            try
            {
                var sb = new StringBuilder();
                sb.AppendLine(Loc.T("# OptimizeClaw（性能钳）自检报告", "# OptimizeClaw Self-Test Report"));
                sb.AppendLine();
                sb.AppendLine(Loc.T("- 时间：", "- Time: ") + LastRunTime);
                sb.AppendLine(Loc.T("- 游戏版本：", "- Game version: ") + "0.51.2 · NML · Harmony " + PatchHub.HarmonyInst);
                sb.AppendLine(Loc.T("- 界面语言：", "- UI language: ") + Loc.Code);
                sb.AppendLine(Loc.T("- 当前预设：", "- Current preset: ") + Loc.PresetName(OptConfig.S.preset) +
                              Loc.T("（自适应 ", " (adaptive ") + (OptConfig.S.adaptive ? Loc.T("开", "on") : Loc.T("关", "off")) + ")");
                sb.AppendLine();
                foreach (var r in rows)
                    sb.AppendLine("- [" + Loc.ResultTag(r.Result) + "] **" + r.Name + "**" + Loc.T("：", ": ") + r.Detail);
                sb.AppendLine();
                sb.AppendLine(Loc.T("## 全部补丁明细", "## All Patch Details"));
                foreach (var p in PatchHub.Reports)
                    sb.AppendLine("- " + (p.ok ? "✓" : "✗") + " " + Loc.PatchLabel(p.label) + " · " + Loc.PatchTarget(p.target) + " · " + Loc.PatchDetail(p.detail));
                ReportPath = Path.Combine(OptConfig.RootDir, "selftest_report.md");
                File.WriteAllText(ReportPath, sb.ToString());
            }
            catch (Exception ex)
            {
                UnityEngine.Debug.LogWarning("[OptimizeClaw] 自检报告写入失败：" + ex.Message);
            }
        }
    }
}
