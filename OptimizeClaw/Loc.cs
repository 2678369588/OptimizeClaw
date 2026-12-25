using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;

namespace OptimizeClaw
{
    /// <summary>
    /// 中英文界面层（zh / en）。
    /// 内部规范值永不翻译：OptSettings.preset 恒为 "均衡"/"原版基准"/"极限减压"，
    /// SelfTestRow.Result 恒为 "通过"/"失败"/"跳过"；本类只负责显示文本与导出文案。
    /// 语言持久化在 config.json 的 language 字段（默认 zh）。
    /// </summary>
    public static class Loc
    {
        public static bool IsEn
        {
            get { return OptConfig.S != null && OptConfig.S.language == "en"; }
        }

        public static string Code { get { return IsEn ? "en" : "zh"; } }

        public static string T(string zh, string en)
        {
            return IsEn ? en : zh;
        }

        public static void SetLanguage(string code, bool persist)
        {
            string c = (code ?? "").Trim().ToLowerInvariant();
            string norm = (c == "en" || c == "english") ? "en" : "zh";
            OptConfig.S.language = norm;
            if (persist) OptConfig.Save();
            try { JobTuner.Sync(); } catch { }
            // 已跑过自检时立即按新语言重跑一次，避免列表残留旧语言（自检各项均恢复原状态）
            if (SelfTester.LastRows != null && SelfTester.LastRows.Count > 0)
            {
                try { SelfTester.RunAll(); } catch { }
            }
        }

        public static string PresetName(string canonical)
        {
            if (canonical == "原版基准") return T("原版基准", "Vanilla Baseline");
            if (canonical == "极限减压") return T("极限减压", "Max Relief");
            if (canonical == "均衡") return T("均衡", "Balanced");
            return canonical ?? "";
        }

        public static string OnOffZh(bool on) { return on ? T("开启", "On") : T("关闭", "Off"); }
        public static string OnOffShort(bool on) { return on ? T("开", "ON") : T("关", "OFF"); }
        public static string YesNo(bool v) { return v ? T("是", "Yes") : T("否", "No"); }

        public static string ResultTag(string canonicalResult)
        {
            if (canonicalResult == "通过") return T("通过", "PASS");
            if (canonicalResult == "失败") return T("失败", "FAIL");
            return T("跳过", "SKIP");
        }

        public static string AdaptiveNoteText()
        {
            switch (RuntimeState.AdaptiveNoteKind)
            {
                case 1: return T("模拟占比高且 FPS 偏低，上调至 ", "High sim share & low FPS: stride raised to ") + RuntimeState.AiStrideAdaptive;
                case 2: return T("帧率有余量，回落至 ", "FPS headroom available: stride lowered to ") + RuntimeState.AiStrideAdaptive;
                default: return T("初始步幅 ", "Initial stride ") + RuntimeState.AiStrideAdaptive;
            }
        }

        public static string PhaseLabel(string storedLabel)
        {
            if (string.IsNullOrEmpty(storedLabel)) return "";
            if (storedLabel.StartsWith("A1")) return T("A1 原版基准", "A1 Vanilla");
            if (storedLabel.StartsWith("B")) return T("B 性能钳优化", "B OptimizeClaw");
            if (storedLabel.StartsWith("A2")) return T("A2 原版基准（复测）", "A2 Vanilla (Repeat)");
            return storedLabel;
        }

        public static string ProfLabel(string label)
        {
            if (IsEn && !string.IsNullOrEmpty(label) && label.StartsWith("史钳."))
                return "ChronicleClaw." + label.Substring(3);
            return label;
        }

        private static readonly Dictionary<string, string> BenchLabelsEn = new Dictionary<string, string>
        {
            { "mapbox_update_1", "World Sim (mapbox_update_1)" },
            { "update_sprite_constructor", "Sprite Setup (update_sprite_constructor)" },
            { "nameplates", "Nameplates (nameplates)" },
            { "light_renderer", "Lighting (light_renderer)" },
            { "music_box", "Music & SFX (music_box)" },
            { "update_panel", "Stats Panel (update_panel)" },
            { "quality_changer", "Quality Scaler (quality_changer)" },
            { "update_controls", "Player Input (update_controls)" },
            { "zone_camera", "Zone Camera (zone_camera)" },
            { "move_camera", "Camera Move (move_camera)" },
            { "battle_keeper", "Battle Keeper (battle_keeper)" },
            { "zone_selection_effect", "Zone Selection FX" },
            { "unit_select_effect", "Unit Select FX" },
            { "auto_save", "Autosave Check" },
            { "send_to_sql", "History DB Write" },
            { "update_shake", "Camera Shake" },
            { "update_finish", "End-of-Frame Checks" },
            { "end_checks", "Final Checks (end_checks)" },
            { "auto_tester", "Auto Tester (auto_tester)" }
        };

        public static string BenchSubLabel(string id, string zhFallback)
        {
            if (IsEn && id != null)
            {
                string en;
                if (BenchLabelsEn.TryGetValue(id, out en)) return en;
            }
            return zhFallback;
        }

        private static readonly Dictionary<string, string> MusicLabelsEn = new Dictionary<string, string>
        {
            { "countZonesUnits", "Zone unit sources" },
            { "countSpecialTiles", "Special tile sources" },
            { "checkUnitsParams", "Unit SFX params" },
            { "update_fmod_params", "Main FMOD params" },
            { "check_volume", "Volume / VCA check" },
            { "check_environment", "Ambience check" }
        };

        public static string MusicSubLabel(string id, string zhFallback)
        {
            if (IsEn && id != null)
            {
                string en;
                if (MusicLabelsEn.TryGetValue(id, out en)) return en;
            }
            return zhFallback;
        }

        private static readonly Dictionary<string, string> PatchLabelsEn = new Dictionary<string, string>
        {
            { "模拟帧计时（上）", "Sim frame timing (pre)" },
            { "模拟帧计时（下）", "Sim frame timing (post)" },
            { "模拟 tick 计数", "Sim tick counter" },
            { "屏幕外闲置 AI 错峰", "Off-screen idle AI throttle" },
            { "屏幕外决策错峰", "Off-screen decision throttle" },
            { "名称牌静态节流", "Static nameplate throttle" },
            { "小地图刷新限频", "Minimap redraw throttle" },
            { "音频音量/VCA轮询限频", "Audio volume/VCA poll throttle" },
            { "音频FMOD主参数轮询限频", "Audio FMOD main param throttle" },
            { "区域单位声源计数限频", "Zone unit audio count throttle" },
            { "特殊地块声源计数限频", "Special tile audio count throttle" },
            { "滚轮防穿透 zoomInWheel", "Scroll zoom guard zoomInWheel" },
            { "滚轮防穿透 zoomOutWheel", "Scroll zoom guard zoomOutWheel" },
            { "自动存档写盘保护", "Autosave write guard" },
            { "存档写盘保护", "Save write guard" }
        };

        public static string PatchLabel(string label)
        {
            if (IsEn && label != null)
            {
                string en;
                if (PatchLabelsEn.TryGetValue(label, out en)) return en;
            }
            return label;
        }

        public static string PatchTarget(string target)
        {
            if (IsEn && target != null)
                return target.Replace(" 类写盘方法)", " save-write method groups)");
            return target;
        }

        public static string PatchDetail(string detail)
        {
            if (IsEn && !string.IsNullOrEmpty(detail))
            {
                string r = detail;
                r = r.Replace("方法不存在（版本不匹配？）", "Method not found (game version mismatch?)");
                r = r.Replace("找不到回调方法（拒绝挂空补丁）：", "Callback not found (empty patch refused): ");
                r = r.Replace("已挂接 ", "Hooked ");
                r = r.Replace(" 个重载", " overloads");
                r = r.Replace("未找到任何方法", "No matching methods found");
                r = Regex.Replace(r, @"(\d+)参", "$1 args");
                return r;
            }
            return detail;
        }

        public static string PctSigned(float v)
        {
            return (v >= 0 ? "+" : "") + v.ToString("0.0") + "%";
        }

        public static string PctDownUp(float changePct)
        {
            // changePct 为负表示耗时减少
            float improvement = -changePct;
            return (improvement >= 0 ? T("降低 ", "down ") : T("增加 ", "up ")) + Mathf.Abs(improvement).ToString("0.0") + "%";
        }

        public static string FormatBenchSummary(string worldName, string speedId, float vanFps, float optFps, float fpsGainPct,
                                                float vanSimFrame, float optSimFrame, float simFrameChangePct)
        {
            return T("世界 ", "World ") + worldName + (IsEn ? " (" : "（") + speedId + (IsEn ? "): FPS " : "）：FPS ") +
                   vanFps.ToString("0.0") + " → " + optFps.ToString("0.0") + " (" + PctSigned(fpsGainPct) + ")" +
                   T("，模拟耗时/帧 ", ", sim ms/frame ") + vanSimFrame.ToString("0.00") + " → " +
                   optSimFrame.ToString("0.00") + " ms (" + PctDownUp(simFrameChangePct) + ")";
        }

        public static string BenchSummaryText(LastBenchCache c)
        {
            if (c == null) return "";
            if (c.vanillaFps > 0f && c.vanillaSimMsFrame > 0f)
            {
                float gainPct = c.vanillaFps > 0f ? (c.optFps / c.vanillaFps - 1f) * 100f : 0f;
                float chgPct = c.vanillaSimMsFrame > 0f ? (c.optSimMsFrame / c.vanillaSimMsFrame - 1f) * 100f : 0f;
                return FormatBenchSummary(c.worldName, c.speedId, c.vanillaFps, c.optFps, gainPct, c.vanillaSimMsFrame, c.optSimMsFrame, chgPct);
            }
            return c.summaryMarkdown ?? "";
        }
    }
}
