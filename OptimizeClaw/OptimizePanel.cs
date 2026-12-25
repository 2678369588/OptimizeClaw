using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;

namespace OptimizeClaw
{
    public static class OptimizePanel
    {
        public static bool PointerOverUi = false;

        private const float WinW = 790f;
        private const float WinH = 648f;
        private const int WindowId = 931704;

        private static Rect _winRect = new Rect(-1, -1, WinW, WinH);
        private static Rect _btnRect = new Rect(-1, -1, 76f, 86f);
        private static int _tab = 0;
        public static void OpenTab(int t) { _tab = Mathf.Clamp(t, 0, 3); _scroll = Vector2.zero; }
        private static Vector2 _scroll;

        private static int _styleFont = -1;
        private static bool _stylesReady;
        private static readonly Dictionary<string, Texture2D> _texCache = new Dictionary<string, Texture2D>();

        private static GUIStyle _winStyle, _cardStyle, _bannerStyle, _text, _small, _dim, _h2, _big, _valueTeal, _valueAmber;
        private static GUIStyle _btn, _btnAccent, _btnGold, _chip, _chipOn, _chipOff, _toggleOn, _toggleOff, _tabOn, _tabOff, _input, _close, _langBtn;

        private static Texture2D _icon;
        private static float _iconRetryAt;

        // 控件状态
        private static string _benchSave = "save2";
        private static string _benchSpeed = "x5";
        private static float _benchSec = 12f;
        private static bool _benchQuit = false;
        private static List<ProfResult> _profUiList = new List<ProfResult>();
        private static float _nextProfUiRefresh;

        // 按钮拖动
        private static bool _btnDown;
        private static Vector2 _btnDownMouse;
        private static Vector2 _btnDownPos;
        private static float _btnDownTime;
        private static bool _btnMoved;

        public static void InitRects()
        {
            float w = Mathf.Min(WinW, Screen.width - 30f);
            float h = Mathf.Min(WinH, Screen.height - 70f);
            _winRect = new Rect(OptConfig.S.winX >= 0 ? OptConfig.S.winX : Screen.width - w - 18f,
                                OptConfig.S.winY >= 0 ? OptConfig.S.winY : 46f, w, h);
            _btnRect = new Rect(OptConfig.S.btnX >= 0 ? OptConfig.S.btnX : 118f,
                                OptConfig.S.btnY >= 0 ? OptConfig.S.btnY : Screen.height * 0.5f - 42f, 76f, 86f);
            ClampRects();
        }

        private static void ClampRects()
        {
            _winRect.width = Mathf.Min(WinW, Screen.width - 20f);
            _winRect.height = Mathf.Min(WinH, Screen.height - 50f);
            _winRect.x = Mathf.Clamp(_winRect.x, 0f, Mathf.Max(0f, Screen.width - _winRect.width));
            _winRect.y = Mathf.Clamp(_winRect.y, 0f, Mathf.Max(0f, Screen.height - _winRect.height));

            _btnRect.x = Mathf.Clamp(_btnRect.x, 0f, Mathf.Max(0f, Screen.width - _btnRect.width));
            _btnRect.y = Mathf.Clamp(_btnRect.y, 0f, Mathf.Max(0f, Screen.height - _btnRect.height));
        }

        public static void TickPointer()
        {
            Vector2 p = Vector2.zero;
            bool ok = false;
            try
            {
                Vector3 m = Input.mousePosition;
                p = new Vector2(m.x, Screen.height - m.y);
                ok = true;
            }
            catch { }
            PointerOverUi = ok && ((OptimizeHost.WindowOpen && _winRect.Contains(p)) || _btnRect.Contains(p));
        }

        public static void OnGui()
        {
            EnsureStyles();
            LoadIconIfNeeded();
            ClampRects();

            HandleButtonEvents();
            DrawEntryButton();

            if (OptimizeHost.WindowOpen)
            {
                _winRect = GUI.Window(WindowId, _winRect, DrawWindowBody, "", _winStyle);
            }

            if (OptConfig.S.showHud) DrawHud();
        }

        // ---------------- 样式与纹理 ----------------
        private static Texture2D RoundedTex(Color c, float radius)
        {
            string key = c.ToString() + "|" + radius.ToString("0.0");
            Texture2D t;
            if (_texCache.TryGetValue(key, out t) && t != null) return t;
            int n = 32;
            t = new Texture2D(n, n, TextureFormat.RGBA32, false);
            t.hideFlags = HideFlags.DontSave;
            float r = Mathf.Clamp(radius, 0f, n * 0.5f);
            var px = new Color[n * n];
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float cx = Mathf.Clamp(x + 0.5f, r, n - r);
                float cy = Mathf.Clamp(y + 0.5f, r, n - r);
                float dx = x + 0.5f - cx, dy = y + 0.5f - cy;
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                float a = Mathf.Clamp01(r - d + 0.5f);
                var cc = c;
                cc.a *= a;
                px[y * n + x] = cc;
            }
            t.SetPixels(px);
            t.Apply();
            t.wrapMode = TextureWrapMode.Clamp;
            t.filterMode = FilterMode.Bilinear;
            _texCache[key] = t;
            return t;
        }

        private static GUIStyle MakeBox(Color c, float radius, int pad)
        {
            var s = new GUIStyle(GUI.skin.box);
            s.normal.background = RoundedTex(c, radius);
            s.hover.background = s.normal.background;
            s.active.background = s.normal.background;
            s.border = new RectOffset(7, 7, 7, 7);
            s.padding = new RectOffset(pad, pad, pad, pad);
            s.margin = new RectOffset(2, 2, 3, 3);
            return s;
        }

        private static GUIStyle MakeBtn(Color bg, Color fg, int fontSize)
        {
            var s = new GUIStyle(GUI.skin.button);
            s.normal.background = RoundedTex(bg, 6f);
            var hover = bg; hover = Color.Lerp(bg, new Color(1, 1, 1, 1), 0.10f); hover.a = bg.a;
            s.hover.background = RoundedTex(hover, 6f);
            s.active.background = RoundedTex(Color.Lerp(bg, new Color(0, 0, 0, 1), 0.15f), 6f);
            s.border = new RectOffset(7, 7, 7, 7);
            s.normal.textColor = fg; s.hover.textColor = fg; s.active.textColor = fg;
            s.fontSize = fontSize;
            s.alignment = TextAnchor.MiddleCenter;
            s.padding = new RectOffset(8, 8, 4, 4);
            s.margin = new RectOffset(3, 3, 2, 3);
            s.wordWrap = false;
            return s;
        }

        private static void EnsureStyles()
        {
            int fs = OptConfig.S.fontSize;
            if (_stylesReady && _styleFont == fs) return;
            _styleFont = fs;
            _stylesReady = true;

            Font font = GUI.skin.label.font;
            Color bg = new Color(0.085f, 0.12f, 0.145f, 0.97f);
            Color card = new Color(0.13f, 0.185f, 0.215f, 1f);
            Color teal = new Color(0.21f, 0.82f, 0.73f, 1f);
            Color amber = new Color(0.95f, 0.72f, 0.29f, 1f);
            Color text = new Color(0.92f, 0.96f, 0.95f, 1f);
            Color dim = new Color(0.62f, 0.71f, 0.70f, 1f);

            _winStyle = MakeBox(bg, 10f, 8);
            _cardStyle = MakeBox(card, 7f, 10);
            _bannerStyle = MakeBox(new Color(0.30f, 0.23f, 0.10f, 1f), 7f, 10);

            _text = new GUIStyle(GUI.skin.label) { font = font, fontSize = fs, normal = { textColor = text } };
            _small = new GUIStyle(GUI.skin.label) { font = font, fontSize = Mathf.Max(10, fs - 2), normal = { textColor = text } };
            _dim = new GUIStyle(GUI.skin.label) { font = font, fontSize = Mathf.Max(10, fs - 2), normal = { textColor = dim }, wordWrap = true };
            _h2 = new GUIStyle(GUI.skin.label) { font = font, fontSize = fs + 2, fontStyle = FontStyle.Bold, normal = { textColor = teal } };
            _big = new GUIStyle(GUI.skin.label) { font = font, fontSize = fs + 11, fontStyle = FontStyle.Bold, normal = { textColor = text } };
            _valueTeal = new GUIStyle(_big) { normal = { textColor = teal } };
            _valueAmber = new GUIStyle(_big) { normal = { textColor = amber } };

            _btn = MakeBtn(new Color(0.20f, 0.28f, 0.32f, 1f), text, Mathf.Max(10, fs - 1));
            _btnAccent = MakeBtn(new Color(0.10f, 0.38f, 0.35f, 1f), text, Mathf.Max(10, fs - 1));
            _btnGold = MakeBtn(new Color(0.38f, 0.29f, 0.11f, 1f), amber, Mathf.Max(10, fs - 1));
            _chip = MakeBtn(new Color(0.17f, 0.24f, 0.28f, 1f), dim, Mathf.Max(10, fs - 2));
            _chipOn = MakeBtn(new Color(0.12f, 0.42f, 0.38f, 1f), text, Mathf.Max(10, fs - 2));
            _chipOff = MakeBtn(new Color(0.17f, 0.23f, 0.26f, 1f), dim, Mathf.Max(10, fs - 2));
            _toggleOn = MakeBtn(new Color(0.10f, 0.44f, 0.38f, 1f), Color.white, Mathf.Max(10, fs - 2));
            _toggleOff = MakeBtn(new Color(0.22f, 0.25f, 0.28f, 1f), dim, Mathf.Max(10, fs - 2));
            _tabOn = MakeBtn(new Color(0.12f, 0.42f, 0.38f, 1f), text, Mathf.Max(10, fs - 1));
            _tabOff = MakeBtn(new Color(0.15f, 0.21f, 0.24f, 1f), dim, Mathf.Max(10, fs - 1));

            _input = new GUIStyle(GUI.skin.textField);
            _input.normal.background = RoundedTex(new Color(0.09f, 0.14f, 0.17f, 1f), 6f);
            _input.focused.background = _input.normal.background;
            _input.normal.textColor = text; _input.focused.textColor = text;
            _input.fontSize = fs; _input.font = font;
            _input.border = new RectOffset(7, 7, 7, 7);
            _input.padding = new RectOffset(8, 8, 5, 5);
            _input.margin = new RectOffset(3, 3, 2, 3);

            _close = MakeBtn(new Color(0.25f, 0.18f, 0.18f, 1f), text, fs);
            _langBtn = MakeBtn(new Color(0.16f, 0.27f, 0.31f, 1f), teal, Mathf.Max(10, fs - 3));
        }

        private static void LoadIconIfNeeded()
        {
            if (_icon != null || Time.realtimeSinceStartup < _iconRetryAt) return;
            _iconRetryAt = Time.realtimeSinceStartup + 5f;
            try
            {
                string root = Path.GetFullPath(Path.Combine(OptConfig.RootDir, ".."));
                string p = Path.Combine(root, "Mods", "OptimizeClaw", "icon.png");
                if (!File.Exists(p)) return;
                var tex = new Texture2D(96, 96, TextureFormat.RGBA32, false);
                if (tex.LoadImage(File.ReadAllBytes(p)))
                {
                    tex.hideFlags = HideFlags.DontSave;
                    _icon = tex;
                }
            }
            catch { }
        }

        // ---------------- 入口按钮 ----------------
        private static void HandleButtonEvents()
        {
            var e = Event.current;
            if (e == null) return;

            if (e.type == EventType.MouseDown && e.button == 0 && _btnRect.Contains(e.mousePosition))
            {
                _btnDown = true; _btnMoved = false;
                _btnDownMouse = e.mousePosition;
                _btnDownPos = new Vector2(_btnRect.x, _btnRect.y);
                _btnDownTime = Time.realtimeSinceStartup;
                GUIUtility.hotControl = GUIUtility.GetControlID(FocusType.Passive);
                e.Use();
            }
            else if (e.type == EventType.MouseDrag && _btnDown)
            {
                Vector3 delta = e.mousePosition - _btnDownMouse;
                if (delta.magnitude > 4f) _btnMoved = true;
                if (_btnMoved)
                {
                    _btnRect.x = Mathf.Clamp(_btnDownPos.x + delta.x, 0f, Screen.width - _btnRect.width);
                    _btnRect.y = Mathf.Clamp(_btnDownPos.y + delta.y, 0f, Screen.height - _btnRect.height);
                    OptConfig.S.btnX = _btnRect.x; OptConfig.S.btnY = _btnRect.y;
                    OptConfig.MarkDirty();
                }
                e.Use();
            }
            else if (e.type == EventType.MouseUp && _btnDown && e.button == 0)
            {
                bool click = !_btnMoved && (Time.realtimeSinceStartup - _btnDownTime) < 1.5f;
                _btnDown = false;
                GUIUtility.hotControl = 0;
                if (click) OptimizeHost.WindowOpen = !OptimizeHost.WindowOpen;
                e.Use();
            }
        }

        private static void DrawEntryButton()
        {
            Color bg = OptimizeHost.WindowOpen ? new Color(0.10f, 0.40f, 0.36f, 0.98f) : new Color(0.11f, 0.17f, 0.20f, 0.95f);
            GUI.DrawTexture(_btnRect, RoundedTex(bg, 10f), ScaleMode.StretchToFill);
            if (_icon != null)
                GUI.DrawTexture(new Rect(_btnRect.x + 16f, _btnRect.y + 6f, 44f, 44f), _icon, ScaleMode.ScaleToFit, true);
            GUI.Label(new Rect(_btnRect.x, _btnRect.y + 49f, _btnRect.width, 22f), Loc.T("性能钳", "OptClaw"), CenterLabel(13, new Color(0.92f, 1f, 0.98f, 1f)));
            GUI.Label(new Rect(_btnRect.x, _btnRect.y + 67f, _btnRect.width, 17f), "F10", CenterLabel(10, new Color(0.21f, 0.82f, 0.73f, 1f)));
        }

        private static GUIStyle _centerA, _centerB, _wrapSmall;
        private static GUIStyle CenterLabel(int size, Color c)
        {
            if (size == 13)
            {
                if (_centerA == null) { _centerA = new GUIStyle(GUI.skin.label); _centerA.font = GUI.skin.label.font; _centerA.fontSize = 13; _centerA.alignment = TextAnchor.MiddleCenter; }
                _centerA.normal.textColor = c;
                return _centerA;
            }
            if (_centerB == null) { _centerB = new GUIStyle(GUI.skin.label); _centerB.font = GUI.skin.label.font; _centerB.fontSize = 10; _centerB.alignment = TextAnchor.MiddleCenter; }
            _centerB.normal.textColor = c;
            return _centerB;
        }

        private static void DrawHud()
        {
            Rect r = new Rect(Screen.width - 268f, 10f, 258f, 70f);
            GUI.DrawTexture(r, RoundedTex(new Color(0.08f, 0.12f, 0.14f, 0.88f), 8f), ScaleMode.StretchToFill);
            GUI.Label(new Rect(r.x + 10, r.y + 6, r.width - 20, 28),
                "FPS " + Metrics.AvgFps.ToString("0.0") + Loc.T("   帧 ", "   ") + Metrics.AvgFrameMs.ToString("0.0") + " ms", _h2);
            GUI.Label(new Rect(r.x + 10, r.y + 36, r.width - 20, 28),
                Loc.T("模拟 ", "Sim ") + Metrics.SimMsPerFrame.ToString("0.00") + Loc.T("ms/帧  AI×", "ms/f  AI×") + OptConfig.EffAiStride, _text);
        }

        // ---------------- 主窗口 ----------------
        private static void DrawWindowBody(int id)
        {
            float w = _winRect.width, h = _winRect.height;
            float topH = 36f;

            GUI.Label(new Rect(14, 5, 380f, 28), Loc.T("性能钳  OptimizeClaw", "OptimizeClaw"), _h2);
            string rightStatus = PatchHub.FailCount == 0
                ? Loc.T("钩子 " + PatchHub.OkCount + " 项正常", PatchHub.OkCount + " hooks OK")
                : Loc.T("钩子异常 " + PatchHub.FailCount, PatchHub.FailCount + " hook errors");
            GUI.Label(new Rect(w - 336f, 7, 200f, 26), rightStatus, RightDim(fsHint()));
            if (GUI.Button(new Rect(w - 130f, 4f, 80f, 26f), Loc.IsEn ? "中文" : "English", _langBtn))
                Loc.SetLanguage(Loc.IsEn ? "zh" : "en", true);
            if (GUI.Button(new Rect(w - 42f, 4f, 30f, 26f), "×", _close)) OptimizeHost.WindowOpen = false;

            // 标签栏
            string[] tabs = { Loc.T("总览", "Overview"), Loc.T("优化开关", "Toggles"), Loc.T("模组画像", "Profiler"), Loc.T("基准与自检", "Bench & Test") };
            float tabW = (w - 36f - 18f) / 4f;
            for (int i = 0; i < 4; i++)
            {
                float x = 12f + i * (tabW + 4f);
                if (GUI.Button(new Rect(x, 38f, tabW, 28f), tabs[i], _tab == i ? _tabOn : _tabOff))
                {
                    _tab = i;
                    _scroll = Vector2.zero;
                }
            }

            GUILayout.BeginArea(new Rect(12f, 72f, w - 24f, h - 84f));
            _scroll = GUILayout.BeginScrollView(_scroll);
            switch (_tab)
            {
                case 0: DrawOverview(); break;
                case 1: DrawToggles(); break;
                case 2: DrawProfiler(); break;
                case 3: DrawBenchAndSelfTest(); break;
            }
            GUILayout.EndScrollView();
            GUILayout.EndArea();

            GUI.DragWindow(new Rect(0f, 0f, w - 344f, topH));
        }

        private static int fsHint() { return OptConfig.S.fontSize - 2; }

        private static GUIStyle _rightDimCache;
        private static GUIStyle RightDim(int fs)
        {
            if (_rightDimCache != null && _rightDimCache.fontSize == fs) return _rightDimCache;
            _rightDimCache = new GUIStyle(_dim) { fontSize = fs, alignment = TextAnchor.MiddleRight };
            return _rightDimCache;
        }

        private static void CardStart(Color? tint = null)
        {
            if (tint.HasValue)
            {
                var prev = GUI.backgroundColor;
                GUI.backgroundColor = tint.Value;
                GUILayout.BeginVertical(_cardStyle);
                GUI.backgroundColor = prev;
            }
            else GUILayout.BeginVertical(_cardStyle);
        }

        private static void CardEnd() { GUILayout.EndVertical(); }

        private static void ToggleRow(string title, string desc, bool value, Action<bool> setter)
        {
            CardStart();
            GUILayout.BeginHorizontal();
            GUILayout.BeginVertical(GUILayout.Width(_winRect.width - (Loc.IsEn ? 168f : 155f)));
            GUILayout.Label(title, _text);
            if (!string.IsNullOrEmpty(desc)) GUILayout.Label(desc, _dim);
            GUILayout.EndVertical();
            GUILayout.FlexibleSpace();
            GUILayout.Label(Loc.OnOffZh(value), _dim, GUILayout.Width(Loc.IsEn ? 50 : 42), GUILayout.Height(value ? RowH(14) : RowH(14)));
            if (GUILayout.Button(value ? "ON" : "OFF", value ? _toggleOn : _toggleOff, GUILayout.Width(64), GUILayout.Height(30)))
                setter(!value);
            GUILayout.EndHorizontal();
            CardEnd();
        }

        private static int RowH(int extra) { return OptConfig.S.fontSize + extra; }

        private static void ChoiceRow<T>(string label, T[] values, string[] labels, T current, Action<T> onPick)
        {
            CardStart();
            GUILayout.Label(label, _text);
            GUILayout.BeginHorizontal();
            for (int i = 0; i < values.Length; i++)
            {
                bool on = Equals(values[i], current);
                if (GUILayout.Button(labels[i], on ? _chipOn : _chipOff, GUILayout.Height(30))) onPick(values[i]);
            }
            GUILayout.EndHorizontal();
            CardEnd();
        }

        // ---------------- Tab 0 总览 ----------------
        private static void DrawOverview()
        {
            if (BenchmarkRunner.Running || SaveGuard.Active)
            {
                CardStart();
                GUILayout.Label(Loc.T("存档写盘保护已激活", "Save Write Protection Active"), _h2);
                GUILayout.Label(BenchmarkRunner.Running
                    ? Loc.T("OptimizeClaw 基准测试中，禁止写入任何存档/自动存档/删档", "OptimizeClaw benchmark running: all save / autosave / delete writes are blocked")
                    : SaveGuard.Reason, _text);
                GUILayout.Label(Loc.T("当前已拦截写盘请求 " + SaveGuard.BlockedCount + " 次。测试结束后会自动解除并还原所有设置。",
                                      "Blocked " + SaveGuard.BlockedCount + " write requests so far. Protection lifts automatically and all settings restore when finished."), _dim);
                CardEnd();
            }

            CardStart();
            GUILayout.Label(Loc.T("一键预设（随时一键切回原版，游戏参数精确还原）", "One-Click Presets (switch back to vanilla anytime; exact parameter restore)"), _h2);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(Loc.T("原版基准（全关）", "Vanilla (All Off)"), OptConfig.S.preset == "原版基准" ? _btnGold : _btn, GUILayout.Height(34)))
                OptConfig.ApplyPreset("原版基准");
            if (GUILayout.Button(Loc.T("均衡推荐", "Balanced (Rec.)"), OptConfig.S.preset == "均衡" ? _btnAccent : _btn, GUILayout.Height(34)))
                OptConfig.ApplyPreset("均衡");
            if (GUILayout.Button(Loc.T("极限减压", "Max Relief"), OptConfig.S.preset == "极限减压" ? _btnAccent : _btn, GUILayout.Height(34)))
                OptConfig.ApplyPreset("极限减压");
            GUILayout.EndHorizontal();
            GUILayout.Label(Loc.T("当前预设：", "Current preset: ") + Loc.PresetName(OptConfig.S.preset) + "   ·   " +
                            Loc.T("自适应调速 ", "Adaptive throttle: ") + Loc.OnOffZh(OptConfig.S.adaptive) +
                            "   ·   " + Loc.AdaptiveNoteText(), _dim);
            CardEnd();

            // 指标卡 2x2
            GUILayout.BeginHorizontal();
            MetricBox(Loc.T("平均 FPS", "Average FPS"), Metrics.AvgFps.ToString("0.0"), Loc.T("P95 帧耗时 ", "P95 frame time ") + Metrics.P95FrameMs.ToString("0.0") + " ms", _valueTeal);
            MetricBox(Loc.T("每帧模拟耗时", "Sim Time / Frame"), Metrics.SimMsPerFrame.ToString("0.00") + " ms",
                      Loc.T("占帧 ", "") + (Metrics.SimShareOfFrame * 100f).ToString("0") + Loc.T("% · 每tick ", "% of frame · ") + Metrics.SimMsPerTick.ToString("0.00") + Loc.T("ms", "ms/tick"), _valueAmber);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            MetricBox(Loc.T("AI 错峰间隔", "AI Throttle Stride"), OptConfig.EffAiStride + " tick", Loc.T("窗口内候选跳过 ", "Window candidate skip: ") + Metrics.AiSkipPercentWindow.ToString("0") + "%", _valueTeal);
            MetricBox(Loc.T("托管内存", "Managed Memory"), Metrics.ManagedMemMb + " MB", Loc.T("近1秒 Gen0 GC ×", "Gen0 last 1s: ×") + Metrics.Gc0Delta + Loc.T(" · 近10min总GC ", " · Total GC0: ") + Metrics.TotalGc0Collects, _valueAmber);
            GUILayout.EndHorizontal();

            CardStart();
            GUILayout.Label(Loc.T("快捷控制", "Quick Controls"), _h2);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(Loc.T("自适应：", "Adaptive: ") + Loc.OnOffShort(OptConfig.S.adaptive), OptConfig.S.adaptive ? _chipOn : _chipOff, GUILayout.Height(32)))
            {
                OptConfig.S.adaptive = !OptConfig.S.adaptive;
                RuntimeState.AiStrideAdaptive = OptConfig.S.aiStrideBase;
                OptConfig.MarkDirty();
            }
            if (GUILayout.Button(Loc.T("名称牌节流：", "Nameplates: ") + Loc.OnOffShort(OptConfig.S.nameplateThrottle), OptConfig.S.nameplateThrottle ? _chipOn : _chipOff, GUILayout.Height(32)))
            { OptConfig.S.nameplateThrottle = !OptConfig.S.nameplateThrottle; OptConfig.MarkDirty(); }
            if (GUILayout.Button(Loc.T("小地图限频：", "Minimap: ") + (OptConfig.S.minimapThrottle ? OptConfig.S.minimapHz.ToString("0") + "Hz" : Loc.T("关", "OFF")), OptConfig.S.minimapThrottle ? _chipOn : _chipOff, GUILayout.Height(32)))
            { OptConfig.S.minimapThrottle = !OptConfig.S.minimapThrottle; OptConfig.MarkDirty(); }
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            if (GUILayout.Button(Loc.T("帧率上限：", "FPS Cap: ") + OptConfig.FpsCapLabel(), _btn, GUILayout.Height(32)))
            {
                OptConfig.S.fpsCapMode = (OptConfig.S.fpsCapMode + 1) % 5;
                OptConfig.ApplyFpsCap();
                OptConfig.MarkDirty();
            }
            if (GUILayout.Button(Loc.T("立即完整清理 GC", "Full GC Now"), _btn, GUILayout.Height(32))) SmartGc.FullCollectNow();
            if (GUILayout.Button(Loc.T("悬浮 HUD：", "HUD: ") + Loc.OnOffShort(OptConfig.S.showHud), OptConfig.S.showHud ? _chipOn : _chipOff, GUILayout.Height(32)))
            { OptConfig.S.showHud = !OptConfig.S.showHud; OptConfig.MarkDirty(); }
            GUILayout.EndHorizontal();
            GUILayout.Label(SmartGc.LastAction, _dim);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(Loc.T("音频轮询减负：", "Audio Poll Relief: ") + Loc.OnOffShort(OptConfig.S.audioThrottle), OptConfig.S.audioThrottle ? _chipOn : _chipOff, GUILayout.Height(32)))
            { OptConfig.S.audioThrottle = !OptConfig.S.audioThrottle; OptConfig.MarkDirty(); }
            if (GUILayout.Button(Loc.T("内置计时采集：", "Native Timers: ") + Loc.OnOffShort(OptConfig.S.nativeBench), OptConfig.S.nativeBench ? _chipOn : _chipOff, GUILayout.Height(32)))
            { OptConfig.S.nativeBench = !OptConfig.S.nativeBench; OptConfig.MarkDirty(); GameBench.SyncEnable(); }
            GUILayout.EndHorizontal();
            CardEnd();

            CardStart();
            string world = OptimizeHost.WorldNameSafe();
            GUILayout.Label(Loc.T("运行状态", "Runtime Status"), _h2);
            GUILayout.Label(Loc.T("世界：", "World: ") + (string.IsNullOrEmpty(world)
                                ? Loc.T("主菜单（未进入地图）", "Main menu (no map loaded)")
                                : world + Loc.T(" · 第 ", " · Year ") + (int)OptimizeHost.YearSafe() + Loc.T(" 年", "")) +
                            Loc.T("   ·   存活单位 ", "   ·   Alive units: ") + OptimizeHost.AliveCountSafe(), _text);
            GUILayout.Label(Loc.T("原生任务调度：", "Native job tuning: ") + JobTuner.StatusText, _dim);
            GUILayout.Label(Loc.T("帧线程分解：主线程 ", "Thread breakdown: main ") + (GameBench.MainThreadMs > 0f ? GameBench.MainThreadMs.ToString("0.00") + " ms" : "—") +
                            Loc.T(" · 渲染线程 ", " · render ") + (GameBench.RenderThreadMs > 0f ? GameBench.RenderThreadMs.ToString("0.00") + " ms" : "—") +
                            Loc.T(" · 每帧 GC 分配 ", " · GC alloc/frame ") + GameBench.GcAllocKb.ToString("0") + " KB", _dim);
            GUILayout.Label(Loc.T("帧率同步：vSync=", "Frame sync: vSync=") + QualitySettings.vSyncCount + Loc.T("（0=关） · 目标帧率=", " (0=off) · target FPS=") + Application.targetFrameRate +
                            Loc.T(" · 音频轮询累计跳过 ", " · audio polls skipped ") + AudioGate.SkippedTotal, _dim);
            GUILayout.Label(Loc.T("调试绘制清理：", "Debug draw cleanup: ") + (OptConfig.S.debugCleanup ? (Loc.T("开启中（已接管还原 ", "ON (tracking ") + DebugCleaner.RestorableCount + Loc.T(" 项）", " options to restore)")) : Loc.T("关闭", "OFF")) +
                            Loc.T("   ·   存档写盘保护：", "   ·   Save write guard: ") + (SaveGuard.Active ? Loc.T("激活中", "ACTIVE") : Loc.T("未激活（正常游戏状态）", "inactive (normal gameplay)")), _dim);
            GUILayout.Label(Loc.T("自检状态：", "Self-test: ") + SelfTestSummary(), _dim);
            CardEnd();

            if (!string.IsNullOrEmpty(OptConfig.LastBench.summaryMarkdown))
            {
                CardStart();
                GUILayout.Label(Loc.T("最近一次同图基准", "Last Same-Save Benchmark"), _h2);
                GUILayout.Label(Loc.BenchSummaryText(OptConfig.LastBench), _text);
                GUILayout.Label(Loc.T("世界：", "World: ") + OptConfig.LastBench.worldName + " (" + OptConfig.LastBench.speedId + ") · " +
                                Loc.T("时间：", "Time: ") + OptConfig.LastBench.timeUtc +
                                Loc.T(" · 详细数据在「基准与自检」页", " · Full data in 'Bench & Test' tab"), _dim);
                CardEnd();
            }
        }

        private static string SelfTestSummary()
        {
            if (SelfTester.LastRows == null || SelfTester.LastRows.Count == 0)
                return Loc.T("尚未运行（16 秒后会自动做首轮自检）", "Not run yet (first auto self-test runs 16s after launch)");
            int p = 0, f = 0, s = 0;
            foreach (var r in SelfTester.LastRows) { if (r.Result == "通过") p++; else if (r.Result == "失败") f++; else s++; }
            return Loc.T("通过 ", "Pass ") + p + " / " + Loc.T("失败 ", "Fail ") + f + " / " + Loc.T("跳过 ", "Skip ") + s + " (" + SelfTester.LastRunTime + ")";
        }

        private static void MetricBox(string title, string value, string sub, GUIStyle valStyle)
        {
            CardStart();
            GUILayout.Label(title, _dim);
            GUILayout.Label(value, valStyle, GUILayout.Height(Mathf.Max(32, OptConfig.S.fontSize + 24)));
            GUILayout.Label(sub, _dim);
            CardEnd();
        }

        // ---------------- Tab 1 优化开关 ----------------
        private static void DrawToggles()
        {
            CardStart();
            GUILayout.Label(Loc.T("安全底线（硬编码保护，不受档位影响）", "Safety Floor (hardcoded exemptions, never affected by presets)"), _h2);
            GUILayout.Label(Loc.T("永不节流：屏幕内单位、移动中单位、战斗/攻击目标/被攻击单位、外力或滞空单位、磁石抓取单位、" +
                            "最爱红心单位、附身/镜头跟随/玩家操控单位、国王（可单独关）。永不跳过计时器扣减、寿命与饥饿、自然死亡、冻结检查、寻路与任务校验。",
                            "Never throttled: on-screen units, moving units, units in combat / with attack targets / being attacked, units under external force or airborne, magnet-held units, favorited (heart) units, possessed / camera-followed / player-controlled units, and kings (optional). Never skips timer ticks, lifespan or hunger, natural death, frozen checks, pathfinding, or task verification."), _dim);
            CardEnd();

            ToggleRow(Loc.T("镜头外闲置单位 AI 错峰", "Off-Screen Idle AI Throttle"),
                Loc.T("仅对屏幕外、静止、无战斗的闲置单位按单位 ID 错开 AI 思考 tick；所有计时与移动照常每 tick 运行。",
                      "Staggers AI thinking ticks by unit ID only for off-screen, stationary, non-combat idle units. Timers and movement still run every tick."),
                OptConfig.S.aiThrottle, v => { OptConfig.S.aiThrottle = v; OptConfig.MarkDirty(); });

            ToggleRow(Loc.T("镜头外决策搜索错峰", "Off-Screen Decision Throttle"),
                Loc.T("对同一批离屏闲置单位，同步降低 DecisionHelper 决策遍历频率，减少无意义的全决策表扫描。",
                      "For the same off-screen idle units, lowers DecisionHelper scan frequency to cut pointless full decision-table scans."),
                OptConfig.S.decisionThrottle, v => { OptConfig.S.decisionThrottle = v; OptConfig.MarkDirty(); });

            ToggleRow(Loc.T("自适应 AI 调度", "Adaptive AI Scheduling"),
                Loc.T("当 FPS 低于目标且模拟耗时占帧 >28% 时自动提高错峰步幅；帧率富余时自动降回基准步幅（8 秒防抖冷却）。",
                      "Raises AI stride automatically when FPS is below target and simulation takes >28% of frame time; lowers it back toward base stride when FPS has headroom (8s cooldown)."),
                OptConfig.S.adaptive, v => { OptConfig.S.adaptive = v; RuntimeState.AiStrideAdaptive = OptConfig.S.aiStrideBase; OptConfig.MarkDirty(); });

            CardStart();
            GUILayout.Label(Loc.T("基准 AI 步幅（每 N tick 让离屏闲置单位思考一次）：当前 ", "Base AI stride (off-screen idle units think every N ticks): current ") + OptConfig.S.aiStrideBase + Loc.T(" tick（1=原版每 tick）", " ticks (1 = vanilla every tick)"), _text);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(Loc.T("减少", "Decrease"), _btn, GUILayout.Height(28))) { OptConfig.S.aiStrideBase = Mathf.Max(1, OptConfig.S.aiStrideBase - 1); if (OptConfig.S.aiStrideBase < 2) OptConfig.S.aiStrideBase = 2; OptConfig.MarkDirty(); }
            GUILayout.Label(Loc.T("推荐 2（均衡）/ 3（极限）；越小越接近原版，越大越省 CPU", "Recommended: 2 (Balanced) / 3 (Max Relief). Smaller = closer to vanilla, larger = more CPU saved."), _dim);
            if (GUILayout.Button(Loc.T("增加", "Increase"), _btn, GUILayout.Height(28))) { OptConfig.S.aiStrideBase = Mathf.Min(5, OptConfig.S.aiStrideBase + 1); OptConfig.MarkDirty(); }
            GUILayout.EndHorizontal();
            CardEnd();

            ToggleRow(Loc.T("国王保持全速思考", "Kings Think at Full Speed"),
                Loc.T("开启后国王不参与 AI 错峰（保护国家内政与外交决策节奏）。",
                      "When on, kings are exempt from AI throttling (protects kingdom politics and diplomacy pacing)."),
                OptConfig.S.exemptKings, v => { OptConfig.S.exemptKings = v; OptConfig.MarkDirty(); });

            ToggleRow(Loc.T("原生索敌周期减负（b3）", "Native Target-Scan Interval Relief (b3)"),
                Loc.T("只调整游戏原生 Job 的 random_tick_skips（原生默认 5 → 均衡 12 / 极限 22），关闭后按记录精确还原。不修改容器与标志位。",
                      "Only adjusts the vanilla job's random_tick_skips (vanilla 5 -> Balanced 12 / Max Relief 22) and restores recorded values on disable. Containers and flags untouched."),
                OptConfig.S.jobSkipTuning, v => { OptConfig.S.jobSkipTuning = v; JobTuner.Sync(); OptConfig.MarkDirty(); });

            ToggleRow(Loc.T("名称牌静止隔帧刷新", "Static Nameplate Frame-Skip"),
                Loc.T("只有镜头没动、缩放没变、鼠标没动且未悬停名称牌时才隔帧跳过一次 UI 布局；任何鼠标/镜头动作立即恢复每帧刷新。",
                      "Skips every other UI layout pass only while camera, zoom, and mouse are all still and no nameplate is hovered. Any mouse/camera input restores every-frame refresh immediately."),
                OptConfig.S.nameplateThrottle, v => { OptConfig.S.nameplateThrottle = v; OptConfig.MarkDirty(); });

            ToggleRow(Loc.T("小地图脏地块限频（10Hz 合并重绘）", "Minimap Dirty-Tile Rate Limit (merged redraw)"),
                Loc.T("刷地形/起火时小地图原本每帧重绘全部脏地块；开启后普通刷新限频合并，强制刷新（force=true）绝不拦截，脏块集合不丢数据。",
                      "Terrain brushes/fires normally redraw all dirty minimap tiles every frame. Non-forced redraws are rate-limited and merged; forced redraws (force=true) always pass and dirty tiles stay queued."),
                OptConfig.S.minimapThrottle, v => { OptConfig.S.minimapThrottle = v; OptConfig.MarkDirty(); });

            ToggleRow(Loc.T("音频表现层轮询减负", "Audio Presentation Polling Relief"),
                Loc.T("把 MusicBox 中每帧重复的 FMOD 总线/音量查询（0.2s）、缩放音效参数写入（0.1s）与区域单位/火水声源区块统计（0.25s）限频，减少字符串查询与原生音频接口调用；不影响音乐播放、音效开关与任何游戏模拟。",
                      "Rate-limits repeated per-frame MusicBox audio-only polls: FMOD bus/volume checks (0.2s), zoom SFX param writes (0.1s), and zone unit / fire-water chunk sound counts (0.25s). Music playback, sound toggles, and simulation are unaffected."),
                OptConfig.S.audioThrottle, v => { OptConfig.S.audioThrottle = v; OptConfig.MarkDirty(); });

            ToggleRow(Loc.T("原生主循环耗时采集（Bench）", "Native Main-Loop Timers (Bench)"),
                Loc.T("开启游戏自带的子系统计时（bench_enabled），在「模组画像」页实时显示镜头、名称牌、光照、音频、小地图等各子系统毫秒耗时；关闭或卸载模组时恢复原本开关状态。纯测量，不修改任何游戏逻辑。",
                      "Enables the game's built-in subsystem timers (bench_enabled) to show live camera, nameplate, lighting, audio, minimap, etc. timings on the Profiler tab. Restores original bench_enabled on disable/unload. Measurement only."),
                OptConfig.S.nativeBench, v => { OptConfig.S.nativeBench = v; OptConfig.MarkDirty(); GameBench.SyncEnable(); });

            CardStart();
            GUILayout.Label(Loc.T("小地图刷新频率上限：", "Minimap redraw rate limit: ") + OptConfig.S.minimapHz.ToString("0") + " Hz", _text);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("5 Hz", _btn, GUILayout.Height(28))) { OptConfig.S.minimapHz = 5f; OptConfig.MarkDirty(); }
            if (GUILayout.Button("10 Hz", _btn, GUILayout.Height(28))) { OptConfig.S.minimapHz = 10f; OptConfig.MarkDirty(); }
            if (GUILayout.Button("20 Hz", _btn, GUILayout.Height(28))) { OptConfig.S.minimapHz = 20f; OptConfig.MarkDirty(); }
            GUILayout.EndHorizontal();
            CardEnd();

            ToggleRow(Loc.T("清理残留调试绘制与 AI 计时器", "Clean Up Debug Overlays & AI Timers"),
                Loc.T("关闭箭头/范围圈等纯视觉调试开关与 BenchAiEnabled；关闭本项时恢复那些原本开着的调试项。绝不触碰 System* 模拟开关。",
                      "Turns off purely visual debug overlays (arrows, range circles, etc.) and BenchAiEnabled; restores previously enabled ones when turned off. Never touches System* simulation switches."),
                OptConfig.S.debugCleanup, v => { OptConfig.S.debugCleanup = v; DebugCleaner.Sync(); OptConfig.MarkDirty(); });

            ToggleRow(Loc.T("暂停期择机低峰 GC", "Opportunistic Pause-Time GC"),
                Loc.T("只在世界暂停且不在读图时检查：托管内存增长超过 32MB 且冷却 20 秒后做一次非阻塞低代回收。运行期绝不主动调大 GC。",
                      "Checked only while the world is paused and not loading: if managed memory grew by >32 MB and 20s cooldown has passed, runs one non-blocking low-generation collection. Never forces extra GC during active play."),
                OptConfig.S.smartGc, v => { OptConfig.S.smartGc = v; OptConfig.MarkDirty(); });

            GUILayout.BeginHorizontal();
            if (GUILayout.Button(Loc.T("全部恢复原版并立即还原参数", "Restore All Vanilla Now"), _btnGold, GUILayout.Height(36)))
            {
                OptConfig.ApplyPreset("原版基准");
                JobTuner.RestoreAll();
                DebugCleaner.RestoreAll();
                OptConfig.RestoreSystemSettings();
            }
            if (GUILayout.Button(Loc.T("字号 -", "Font -"), _btn, GUILayout.Width(74), GUILayout.Height(36))) { OptConfig.S.fontSize = Mathf.Max(11, OptConfig.S.fontSize - 1); OptConfig.Save(); }
            if (GUILayout.Button(Loc.T("字号 +", "Font +"), _btn, GUILayout.Width(74), GUILayout.Height(36))) { OptConfig.S.fontSize = Mathf.Min(24, OptConfig.S.fontSize + 1); OptConfig.Save(); }
            GUILayout.EndHorizontal();
        }

        // ---------------- Tab 2 模组画像 ----------------
        private static void DrawProfiler()
        {
            CardStart();
            GUILayout.Label(Loc.T("游戏主循环耗时分解（来自游戏内置 Bench 64 帧滑动均值）", "Game Main-Loop Breakdown (64-frame moving average from built-in Bench)"), _h2);
            GUILayout.Label(Loc.T("用于看清「模拟之外帧时间花在哪儿」：镜头、名称牌、光照、音频、画质自适应等各占多少毫秒。",
                                  "Shows where frame time goes outside pure simulation: camera, nameplates, lighting, audio, quality scaler, etc. ") + GameBench.RecorderInfo, _dim);
            if (GameBench.Rows.Count == 0)
            {
                GUILayout.Label(OptConfig.S.nativeBench
                    ? Loc.T("尚未取到分解数据（可在设置中确认「内置计时采集」已开；主菜单或读档瞬间某些子系统尚无样本）。", "No breakdown samples yet (check that 'Native Timers' is enabled on Toggles; some subsystems have no samples in main menu or during loading).")
                    : Loc.T("「原生主循环耗时采集」当前关闭，到「优化开关」页开启即可查看。", "Native main-loop timers are currently OFF. Enable them on the 'Toggles' tab to view."), _valueAmber);
            }
            else
            {
                if (GameBench.MainBenchMs > 0.01f)
                {
                    string threadPart = GameBench.MainThreadMs > 0.01f
                        ? (Loc.T("   ·   主线程 ", "   ·   main ") + GameBench.MainThreadMs.ToString("0.00") + Loc.T(" ms · 渲染线程 ", " ms · render ") + GameBench.RenderThreadMs.ToString("0.00") + " ms")
                        : "";
                    GUILayout.Label(Loc.T("MapBox.Update 主循环合计：", "MapBox.Update main loop total: ") + GameBench.MainBenchMs.ToString("0.00") + " ms" + threadPart, _valueTeal, GUILayout.Height(RowH(24)));
                }
                for (int i = 0; i < GameBench.Rows.Count; i++)
                {
                    var r = GameBench.Rows[i];
                    if (r.Ms < 0.005f) continue;
                    GUILayout.BeginHorizontal();
                    GUILayout.Label(Loc.BenchSubLabel(r.Id, r.Label), _small, GUILayout.Width(340));
                    GUILayout.FlexibleSpace();
                    GUILayout.Label(r.Ms.ToString("0.000") + " ms" + (r.SharePct > 0.05f ? (" (" + r.SharePct.ToString("0.0") + "%)") : ""), _small);
                    GUILayout.EndHorizontal();
                }
                if (!string.IsNullOrEmpty(GameBench.MusicInnerSummary()))
                    GUILayout.Label(Loc.T("音频子项：", "Audio sub-items: ") + GameBench.MusicInnerSummary(), _dim);
            }
            CardEnd();

            CardStart();
            GUILayout.Label(Loc.T("模组耗时画像（只读计时，不改任何模组逻辑）", "Mod Profiler (read-only timing; never changes mod logic)"), _h2);
            GUILayout.Label(Loc.T("自动挂接其他模组的 Update / LateUpdate / OnGUI，以及史钳的主要扫描函数（如 Diff、DiffUnits、DiffDrops 等），统计每次调用的耗时和最大尖峰。" +
                            "未测量时钩子仅做一次布尔判断（开销可忽略）。",
                            "Automatically hooks other mods' Update / LateUpdate / OnGUI and ChronicleClaw's main scan methods (Diff, DiffUnits, DiffDrops, etc.) to measure per-call time and spikes. Outside measurement windows the hooks only check one boolean."), _dim);
            GUILayout.Label(Loc.T("已挂接计时方法：", "Timed methods hooked: ") + ModProfiler.PatchedMethodsCount + "   ·   " + Loc.T("状态：", "Status: ") +
                            (ModProfiler.Active ? (Loc.T("采样中，剩余 ", "Sampling, ") + ModProfiler.RemainingSeconds.ToString("0.0") + Loc.T(" 秒", "s left")) : Loc.T("空闲", "Idle")), _text);
            GUILayout.BeginHorizontal();
            if (!ModProfiler.Active)
            {
                if (GUILayout.Button(Loc.T("测量 8 秒", "Measure 8s"), _btnAccent, GUILayout.Height(34))) { ModProfiler.StartWindow(8f, "manual"); _nextProfUiRefresh = 0; }
                if (GUILayout.Button(Loc.T("测量 20 秒", "Measure 20s"), _btn, GUILayout.Height(34))) { ModProfiler.StartWindow(20f, "manual"); _nextProfUiRefresh = 0; }
            }
            else
            {
                if (GUILayout.Button(Loc.T("提前结束并保存报告", "Stop & Save Report"), _btnGold, GUILayout.Height(34))) { ModProfiler.StopWindow(true); _nextProfUiRefresh = 0; }
            }
            if (GUILayout.Button(Loc.T("打开报告目录", "Open Reports Folder"), _btn, GUILayout.Height(34)))
                OpenDir(OptConfig.RootDir);
            GUILayout.EndHorizontal();
            CardEnd();

            if (Time.realtimeSinceStartup >= _nextProfUiRefresh)
            {
                _nextProfUiRefresh = Time.realtimeSinceStartup + 0.6f;
                _profUiList = ModProfiler.Active ? ModProfiler.SnapshotTop(14) : ModProfiler.LastResults;
                if (_profUiList == null || _profUiList.Count == 0) _profUiList = ModProfiler.SnapshotTop(14);
            }

            CardStart();
            GUILayout.Label(Loc.T("耗时排行（按窗口内累计总耗时降序；父方法包含子方法，勿直接相加）", "Time Ranking (by total ms in window, descending; parents include children, do not sum rows)"), _h2);
            if (_profUiList == null || _profUiList.Count == 0)
            {
                GUILayout.Label(Loc.T("暂无数据。点击上方「测量 8 秒」即可看到史钳和其他模组各方法的真实毫秒开销。", "No data yet. Click 'Measure 8s' above to see real millisecond costs for ChronicleClaw and other mods."), _dim);
            }
            else
            {
                foreach (var r in _profUiList)
                {
                    if (r == null) continue;
                    GUILayout.BeginHorizontal();
                    GUILayout.Label(Loc.ProfLabel(r.Label), _small, GUILayout.Width(340));
                    GUILayout.FlexibleSpace();
                    GUILayout.Label(Loc.T("总 ", "Sum ") + r.TotalMs.ToString("0.0") + Loc.T(" ms   均 ", "  Avg ") + r.AvgMs.ToString("0.000") + Loc.T(" ms   峰 ", "  Max ") + r.MaxMs.ToString("0.00") + Loc.T(" ms   ×", "  x") + r.Calls, _small);
                    GUILayout.EndHorizontal();
                }
            }
            CardEnd();
        }

        // ---------------- Tab 3 基准与自检 ----------------
        private static void DrawBenchAndSelfTest()
        {
            CardStart();
            GUILayout.Label(Loc.T("同图 A/B/A 基准测试", "Same-Save A/B/A Benchmark"), _h2);
            GUILayout.Label(Loc.T("流程：读取指定存档（全程禁写游戏存档）→ 稳定 8s → A1 原版 → B 性能钳当前配置 → A2 原版复测。原版基线取 A1/A2 平均，固定镜头与倍率。" +
                            "同时测量 FPS、每帧模拟耗时与每模拟 tick 耗时（排除帧率差异看纯计算效率）。",
                            "Flow: load chosen save (save writes blocked throughout) -> settle 8s -> A1 vanilla -> B OptimizeClaw current config -> A2 vanilla repeat. Vanilla baseline averages A1/A2 with locked camera and speed. Measures FPS, sim ms/frame, and sim ms/tick (to separate pure compute efficiency from frame-rate caps)."), _dim);

            GUILayout.Label(Loc.T("基准存档：", "Benchmark save: "), _text);
            GUILayout.BeginHorizontal();
            foreach (string s in new[] { "save2", "save1", "current" })
                if (GUILayout.Button(s == "current" ? Loc.T("当前世界", "Current World") : s, _benchSave == s ? _chipOn : _chipOff, GUILayout.Height(30))) _benchSave = s;
            GUILayout.Label(Loc.T("或输入槽位名：", "Or slot name:"), _dim, GUILayout.Width(Loc.IsEn ? 96 : 96));
            _benchSave = GUILayout.TextField(_benchSave, 32, _input, GUILayout.Width(100), GUILayout.Height(30));
            GUILayout.EndHorizontal();

            GUILayout.Label(Loc.T("测试倍率（世界未暂停、固定镜头）：", "Speed multiplier (unpaused, locked camera):"), _text);
            GUILayout.BeginHorizontal();
            foreach (string sp in new[] { "x1", "x2", "x5", "x10" })
                if (GUILayout.Button(sp, _benchSpeed == sp ? _chipOn : _chipOff, GUILayout.Height(30))) _benchSpeed = sp;
            GUILayout.Label(Loc.T("  每阶段正式秒数：", "  Seconds per phase:"), _dim);
            foreach (float sec in new[] { 8f, 12f, 20f })
                if (GUILayout.Button(sec.ToString("0") + "s", Mathf.Abs(_benchSec - sec) < 0.5f ? _chipOn : _chipOff, GUILayout.Height(30), GUILayout.Width(52))) _benchSec = sec;
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            if (GUILayout.Button(Loc.T("测完自动退出游戏：", "Quit Game After Test: ") + Loc.YesNo(_benchQuit), _benchQuit ? _chipOn : _chipOff, GUILayout.Height(32)))
                _benchQuit = !_benchQuit;
            if (!BenchmarkRunner.Running)
            {
                if (GUILayout.Button(Loc.T("开始 A/B/A 基准", "Start A/B/A Benchmark"), _btnAccent, GUILayout.Height(38)))
                    BenchmarkRunner.StartFromUi(_benchSave, _benchSec, _benchSpeed, _benchQuit);
            }
            else
            {
                GUILayout.Label(Loc.T("基准进行中（存档已锁定写保护）…", "Benchmark running (save writes locked)..."), _valueAmber);
            }
            GUILayout.EndHorizontal();

            if (BenchmarkRunner.Running)
            {
                GUILayout.Label(BenchmarkRunner.StatusText, _text);
                CardStart();
                GUILayout.Label(Loc.T("提示：若当前正在看你的真实存档，基准只是在内存中读档与模拟，不会覆盖硬盘上的任何存档或自动存档。",
                                      "Note: even if you were playing a real save, the benchmark only loads and simulates in memory and never overwrites any save or autosave on disk."), _dim);
                CardEnd();
            }
            CardEnd();

            CardStart();
            GUILayout.Label(Loc.T("最近一次基准结果", "Latest Benchmark Result"), _h2);
            var r = BenchmarkRunner.LastReport;
            if (r != null && r.b != null && r.a1 != null)
            {
                GUILayout.Label(Loc.T("世界：", "World: ") + r.worldName + Loc.T(" · 倍率 ", " · Speed ") + r.speedId + Loc.T(" · 配置：", " · Config: ") + BenchmarkRunner.GetProfileSummary(r), _text);
                GUILayout.Label("FPS：" + r.vanillaAvgFps.ToString("0.0") + " → " + r.b.avgFps.ToString("0.0") + "（" + Signed(r.optFpsGainPct) + "）", _valueTeal, GUILayout.Height(RowH(24)));
                GUILayout.Label(Loc.T("模拟 ms/帧：", "Sim ms/frame: ") + r.vanillaSimMsPerFrame.ToString("0.00") + " → " + r.optSimMsPerFrame.ToString("0.00") + " (" + Loc.PctDownUp(r.simMsFrameChangePct) + ")   ·   " +
                                Loc.T("每模拟 tick：", "per sim tick: ") + r.vanillaMsPerTick.ToString("0.00") + " → " + r.optMsPerTick.ToString("0.00") + " ms (" + Loc.PctDownUp(r.simMsTickChangePct) + ")", _text);
                GUILayout.Label(Loc.T("B 阶段离屏闲置 AI 跳过占比：", "Phase B off-screen idle AI skip ratio: ") + r.avgAiSkipPct.ToString("0.0") + "%   ·   " + BenchmarkRunner.GetStabilityNote(r), _dim);
                GUILayout.Label(Loc.T("完整 tick 吞吐（同真实时长）：A1=", "Sim ticks completed (same wall time): A1=") + r.a1.simTicks + "，B=" + r.b.simTicks + "，A2=" + r.a2.simTicks, _dim);
            }
            else if (!string.IsNullOrEmpty(OptConfig.LastBench.summaryMarkdown))
            {
                GUILayout.Label(Loc.BenchSummaryText(OptConfig.LastBench), _valueTeal);
                GUILayout.Label(Loc.T("（上次启动会话结果摘要；本次会话内重跑可查看逐阶段明细）", "(Summary from a previous session; run a benchmark this session for full per-phase details)"), _dim);
            }
            else GUILayout.Label(Loc.T("尚未运行基准。建议先切到「均衡推荐」预设再测一次。", "No benchmark run yet. Try the 'Balanced (Rec.)' preset first."), _dim);
            CardEnd();

            CardStart();
            GUILayout.Label(Loc.T("自检审计", "Self-Test Audit"), _h2);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(Loc.T("立即运行自检并生成报告", "Run Self-Test & Write Report"), _btn, GUILayout.Height(32))) SelfTester.RunAll();
            if (GUILayout.Button(Loc.T("打开数据目录", "Open Data Folder"), _btn, GUILayout.Height(32))) OpenDir(OptConfig.RootDir);
            GUILayout.EndHorizontal();
            GUILayout.Label(SelfTestSummary(), _dim);

            if (SelfTester.LastRows != null)
            {
                if (_wrapSmall == null) { _wrapSmall = new GUIStyle(_small); _wrapSmall.wordWrap = true; }
                foreach (var row in SelfTester.LastRows)
                {
                    string prefix = row.Result == "通过" ? Loc.T("[通过] ", "[PASS] ") : row.Result == "失败" ? Loc.T("[失败] ", "[FAIL] ") : Loc.T("[跳过] ", "[SKIP] ");
                    GUILayout.Label(prefix + row.Name + (Loc.IsEn ? " — " : " — ") + row.Detail, _wrapSmall);
                }
            }
            CardEnd();
        }

        private static string Signed(float v) { return (v >= 0 ? "+" : "") + v.ToString("0.0") + "%"; }

        private static void OpenDir(string path)
        {
            try
            {
                if (Directory.Exists(path)) Application.OpenURL("file://" + path.Replace('\\', '/'));
            }
            catch { }
        }
    }
}
