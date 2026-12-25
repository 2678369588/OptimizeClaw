using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;
using HarmonyLib;
using UnityEngine;

namespace OptimizeClaw
{
    public sealed class ProfResult
    {
        public string Label;
        public string AssemblyName;
        public double TotalMs;
        public double MaxMs;
        public long Calls;
        public double AvgMs { get { return Calls > 0 ? TotalMs / Calls : 0; } }
    }

    public static class ModProfiler
    {
        private sealed class StatBox
        {
            public string Label;
            public string AssemblyName;
            public double TotalMs;
            public double MaxMs;
            public long Calls;
        }

        public static bool Active = false;
        private static float _deadline;
                private static string _tag = "manual";
        private static float _windowStartRt;
        public static float LastRealWindowSeconds = 0f;
        private static bool _installed = false;
        private static int _patchedCount = 0;
        public static string LastReportPath = "";
        public static List<ProfResult> LastResults = new List<ProfResult>();
        public static float WindowSeconds = 8f;

        private static readonly Dictionary<MethodBase, StatBox> _stats = new Dictionary<MethodBase, StatBox>();
        private static readonly object _lock = new object();

        private static readonly string[] ScanMethodNames =
        {
            "Diff", "DiffUnits", "DiffEdits", "DiffDrops", "DiffGroups", "DiffWorldLog",
            "DiffWars", "DiffDisasters", "DiffLaws", "DiffFavorites", "DiffAlliances",
            "DiffArmies", "DiffBooks", "DiffPlots", "DiffKingdomEdits", "CountGroupMembers",
            "SampleActors", "RegistryTick", "Tick"
        };

        public static int PatchedMethodsCount { get { return _patchedCount; } }

        public static bool EnsureInstalled()
        {
            if (_installed) return _patchedCount > 0;
            _installed = true;
            _patchedCount = 0;
            if (PatchHub.HarmonyInst == null) return false;

            MethodInfo pre = typeof(ModProfiler).GetMethod("ProfPre", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            MethodInfo post = typeof(ModProfiler).GetMethod("ProfPost", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            var hp = new HarmonyMethod(pre);
            var hq = new HarmonyMethod(post);

            var targets = new HashSet<MethodBase>();
            var labels = new Dictionary<MethodBase, string>();
            var assemblyNames = new Dictionary<MethodBase, string>();

            string modsRoot = null;
            try
            {
                modsRoot = Path.GetFullPath(Path.Combine(Application.dataPath, "Mods")).ToLowerInvariant();
                if (!modsRoot.EndsWith(Path.DirectorySeparatorChar.ToString())) modsRoot += Path.DirectorySeparatorChar;
            }
            catch { }

            Assembly[] assemblies;
            try { assemblies = AppDomain.CurrentDomain.GetAssemblies(); }
            catch { assemblies = new Assembly[0]; }

            var modAssemblies = new List<Assembly>();
            foreach (var asm in assemblies)
            {
                try
                {
                    string name = asm.GetName().Name ?? "";
                    if (name == "OptimizeClaw" || name.StartsWith("Assembly-CSharp") || name.StartsWith("0Harmony") ||
                        name.StartsWith("UnityEngine") || name.StartsWith("System") || name.StartsWith("mscorlib") ||
                        name.StartsWith("Mono.") || name == "netstandard" || name.StartsWith("Newtonsoft") ||
                        name.StartsWith("NeoModLoader") || name.StartsWith("Microsoft.")) continue;

                    string loc = "";
                    try { loc = asm.Location ?? ""; } catch { }
                    bool inMods = !string.IsNullOrEmpty(modsRoot) && loc.ToLowerInvariant().Contains(modsRoot);
                    bool looksLikeGameMod = name.Contains("Claw") || name.Contains("SKNRM") || name.Contains("Mod") || name.Contains("Chronicle") || inMods;
                    if (looksLikeGameMod) modAssemblies.Add(asm);
                }
                catch { }
            }

            // 1) 模组 MonoBehaviour 生命周期方法（Update / LateUpdate / OnGUI）
            foreach (var asm in modAssemblies)
            {
                if (targets.Count >= 40) break;
                foreach (var t in SafeTypes(asm))
                {
                    if (targets.Count >= 40) break;
                    if (t == null || t.IsAbstract || !typeof(MonoBehaviour).IsAssignableFrom(t)) continue;
                    if (t.Assembly == typeof(ModProfiler).Assembly) continue;
                    MethodInfo[] methods;
                    try { methods = t.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly); }
                    catch { continue; }
                    foreach (var m in methods)
                    {
                        if (m.Name != "Update" && m.Name != "LateUpdate" && m.Name != "OnGUI") continue;
                        if (m.IsGenericMethod || m.GetParameters().Length != 0 || m.DeclaringType == null) continue;
                        if (!m.DeclaringType.IsSubclassOf(typeof(MonoBehaviour)) && m.DeclaringType != typeof(MonoBehaviour)) continue;
                        if (targets.Add(m))
                        {
                            labels[m] = m.DeclaringType.Name + "." + m.Name + "()";
                            assemblyNames[m] = asm.GetName().Name;
                        }
                    }
                }
            }

            // 2) 编年史等模组的重扫描方法（按类型名与常见扫描名匹配，不硬编码命名空间）
            foreach (var asm in modAssemblies)
            {
                if (targets.Count >= 95) break;
                foreach (var t in SafeTypes(asm))
                {
                    if (targets.Count >= 95) break;
                    if (t == null || t.Assembly == typeof(ModProfiler).Assembly) continue;
                    bool isChronicler = t.Name == "Chronicler";
                    bool isRegistry = t.Name == "ChronicleRegistry";
                    bool isBridge = t.Name == "GameBridge";
                    if (!isChronicler && !isRegistry && !isBridge) continue;

                    MethodInfo[] methods;
                    try { methods = t.GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly); }
                    catch { continue; }
                    foreach (var m in methods)
                    {
                        if (targets.Count >= 95) break;
                        if (m.IsGenericMethod || m.GetParameters().Length > 0) continue;
                        bool want = false;
                        if (isChronicler) want = Array.IndexOf(ScanMethodNames, m.Name) >= 0;
                        else if (isRegistry) want = m.Name == "Tick" || m.Name == "NoteActor" || m.Name == "Sync";
                        else if (isBridge) want = m.Name == "Refresh" || m.Name == "GetUnitList" || m.Name == "LocText";
                        if (!want) continue;
                        if (targets.Add(m))
                        {
                            labels[m] = (isRegistry ? "Registry." : isBridge ? "Bridge." : "史钳.") + m.Name + "()";
                            assemblyNames[m] = asm.GetName().Name;
                        }
                    }
                }
            }

            foreach (var m in targets)
            {
                try
                {
                    PatchHub.HarmonyInst.Patch(m, hp, hq);
                    string lbl;
                    string an;
                    labels.TryGetValue(m, out lbl);
                    assemblyNames.TryGetValue(m, out an);
                    _stats[m] = new StatBox { Label = lbl ?? m.Name, AssemblyName = an ?? "" };
                    _patchedCount++;
                }
                catch (Exception ex)
                {
                    UnityEngine.Debug.LogWarning("[OptimizeClaw] 画像钩子跳过 " + m.Name + "：" + ex.Message);
                }
            }
            UnityEngine.Debug.Log("[OptimizeClaw] 模组画像已挂接 " + _patchedCount + " 个只读计时方法");
            return _patchedCount > 0;
        }

        private static IEnumerable<Type> SafeTypes(Assembly asm)
        {
            try { return asm.GetTypes(); }
            catch (ReflectionTypeLoadException ex) { return ex.Types; }
            catch { return new Type[0]; }
        }

        public static bool StartWindow(float seconds, string tag)
        {
            if (Active) return false;
            if (!EnsureInstalled()) return false;
            lock (_lock)
            {
                foreach (var s in _stats.Values)
                {
                    s.TotalMs = 0; s.MaxMs = 0; s.Calls = 0;
                }
            }
            WindowSeconds = seconds;
            _tag = string.IsNullOrEmpty(tag) ? "manual" : tag;
            Active = true;
            _windowStartRt = Time.realtimeSinceStartup;
            _deadline = Time.realtimeSinceStartup + seconds;
            return true;
        }

        public static void Tick()
        {
            if (Active && Time.realtimeSinceStartup >= _deadline)
            {
                var list = StopWindow(true);
                LastResults = list;
            }
        }

        public static float RemainingSeconds
        {
            get { return Active ? Mathf.Max(0f, _deadline - Time.realtimeSinceStartup) : 0f; }
        }

        public static List<ProfResult> StopWindow(bool writeReport)
        {
            Active = false;
            var list = new List<ProfResult>();
            lock (_lock)
            {
                foreach (var kv in _stats)
                {
                    if (kv.Value.Calls <= 0) continue;
                    list.Add(new ProfResult
                    {
                        Label = kv.Value.Label,
                        AssemblyName = kv.Value.AssemblyName,
                        TotalMs = kv.Value.TotalMs,
                        MaxMs = kv.Value.MaxMs,
                        Calls = kv.Value.Calls
                    });
                }
            }
            list.Sort((a, b) => b.TotalMs.CompareTo(a.TotalMs));

            if (writeReport)
            {
                try
                {
                    float realSec = _windowStartRt > 0f ? (Time.realtimeSinceStartup - _windowStartRt) : WindowSeconds;
                    LastRealWindowSeconds = realSec > 0.05f ? realSec : WindowSeconds;
                    string path = Path.Combine(OptConfig.RootDir, "mod_profile_" + Sanitize(_tag) + ".md");
                    File.WriteAllText(path, BuildMarkdown(list, LastRealWindowSeconds, _tag) + BuildGameBenchSection());
                    LastReportPath = path;
                }
                catch (Exception ex)
                {
                    UnityEngine.Debug.LogWarning("[OptimizeClaw] 画像报告写入失败：" + ex.Message);
                }
            }
            LastResults = list;
            return list;
        }

        public static string BuildMarkdown(List<ProfResult> list, float windowSeconds, string tag)
        {
            var sb = new StringBuilder();
            sb.AppendLine(Loc.T("# OptimizeClaw 模组耗时画像", "# OptimizeClaw Mod Profiler"));
            sb.AppendLine();
            sb.AppendLine(Loc.T("- 采样标签：", "- Sample tag: ") + tag);
            sb.AppendLine(Loc.T("- 采样窗口：", "- Sample window: ") + windowSeconds.ToString("0.0") + Loc.T(" 秒", " s"));
            sb.AppendLine(Loc.T("- 挂接方法数：", "- Hooked methods: ") + _patchedCount + Loc.T("（模组 Update/OnGUI 与史钳扫描函数）", " (mod Update/OnGUI and ChronicleClaw scan methods)"));
            sb.AppendLine(Loc.T("- 说明：纯 Stopwatch 计时观测，不改变任何模组逻辑。父方法包含子方法调用时间，各行不可直接相加；多实例并发调用可能并行累加。",
                                 "- Note: read-only Stopwatch timing; mod logic is unchanged. Parent methods include child calls, so rows must not be summed; concurrent calls may accumulate in parallel."));
            sb.AppendLine();
            sb.AppendLine(Loc.T("| 排名 | 方法 | 程序集 | 总耗时(ms) | 平均(ms/次) | 最大单次(ms) | 调用次数 |",
                                 "| Rank | Method | Assembly | Total (ms) | Avg (ms/call) | Max (ms) | Calls |"));
            sb.AppendLine("|---|---|---|---:|---:|---:|---:|");
            for (int i = 0; i < list.Count && i < 30; i++)
            {
                var r = list[i];
                sb.AppendLine("| " + (i + 1) + " | " + Loc.ProfLabel(r.Label) + " | " + r.AssemblyName + " | " +
                              r.TotalMs.ToString("0.0") + " | " + r.AvgMs.ToString("0.000") + " | " +
                              r.MaxMs.ToString("0.00") + " | " + r.Calls + " |");
            }
            return sb.ToString();
        }

        private static string BuildGameBenchSection()
        {
            try
            {
                var sb = new StringBuilder();
                if (GameBench.Rows == null || GameBench.Rows.Count == 0) return "";
                sb.AppendLine();
                sb.AppendLine(Loc.T("## 结束时游戏原生主循环分解（游戏内置 Bench 64 帧均值）", "## Game native main-loop breakdown at window end (64-frame moving average from built-in Bench)"));
                sb.AppendLine();
                if (GameBench.MainBenchMs > 0f) sb.AppendLine(Loc.T("- 主循环 main 合计：", "- Main loop total (main): ") + GameBench.MainBenchMs.ToString("0.00") + " ms");
                sb.AppendLine(Loc.T("| 子系统 | 耗时(ms) | 占比 |", "| Subsystem | Time (ms) | Share |"));
                sb.AppendLine("|---|---:|---:|");
                for (int i = 0; i < GameBench.Rows.Count && i < 16; i++)
                {
                    var r = GameBench.Rows[i];
                    sb.AppendLine("| " + Loc.BenchSubLabel(r.Id, r.Label) + " | " + r.Ms.ToString("0.000") + " | " + r.SharePct.ToString("0.0") + "% |");
                }
                return sb.ToString();
            }
            catch { return ""; }
        }

        private static string Sanitize(string s)
        {
            var chars = s.ToCharArray();
            for (int i = 0; i < chars.Length; i++)
                if (!char.IsLetterOrDigit(chars[i]) && chars[i] != '_' && chars[i] != '-') chars[i] = '_';
            return new string(chars);
        }

        public static void ProfPre(MethodBase __originalMethod, out long __state)
        {
            __state = Active ? Stopwatch.GetTimestamp() : 0L;
        }

        public static void ProfPost(MethodBase __originalMethod, long __state)
        {
            if (__state == 0L || !Active) return;
            try
            {
                double ms = (Stopwatch.GetTimestamp() - __state) * 1000.0 / Stopwatch.Frequency;
                lock (_lock)
                {
                    StatBox box;
                    if (!_stats.TryGetValue(__originalMethod, out box)) return;
                    box.TotalMs += ms;
                    box.Calls++;
                    if (ms > box.MaxMs) box.MaxMs = ms;
                }
            }
            catch { }
        }

        public static List<ProfResult> SnapshotTop(int n)
        {
            var list = new List<ProfResult>();
            lock (_lock)
            {
                foreach (var kv in _stats)
                {
                    if (kv.Value.Calls <= 0) continue;
                    list.Add(new ProfResult
                    {
                        Label = kv.Value.Label,
                        AssemblyName = kv.Value.AssemblyName,
                        TotalMs = kv.Value.TotalMs,
                        MaxMs = kv.Value.MaxMs,
                        Calls = kv.Value.Calls
                    });
                }
            }
            list.Sort((a, b) => b.TotalMs.CompareTo(a.TotalMs));
            if (list.Count > n) list = list.GetRange(0, n);
            return list;
        }
    }
}
