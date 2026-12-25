using System;
using System.Collections.Generic;
using UnityEngine;

namespace OptimizeClaw
{
    public static class Metrics
    {
        public static long SimTick = 0;
        public static long AiCheckedTotal = 0;
        public static long AiSkippedTotal = 0;

        private static readonly List<float> _frames = new List<float>(512);
        private static double _winSimMs = 0;
        private static long _winSimTicks = 0;
        private static float _winStart = -1f;
        private static int _gc0Last, _gc1Last, _gc2Last;
        public static int Gc0Delta = 0, Gc1Delta = 0, Gc2Delta = 0;

        public static float AvgFps = 0f;
        public static float AvgFrameMs = 0f;
        public static float P95FrameMs = 0f;
        public static float P99FrameMs = 0f;
        public static float SimMsPerFrame = 0f;
        public static float SimMsPerTick = 0f;
        public static long WindowSimTicks = 0;
        public static long WindowAiChecked = 0;
        public static long WindowAiSkipped = 0;
        public static long TotalGc0Collects = 0;
        public static long ManagedMemMb = 0;

        private static long _lastAiChecked;
        private static long _lastAiSkipped;

        // 基准测试或显式阶段统计时的额外累加器
        public static bool BenchAccumActive = false;
        public static double BenchSimMsAccum = 0;
        public static long BenchSimTicksAccum = 0;

        public static void Init()
        {
            _gc0Last = GC.CollectionCount(0);
            _gc1Last = GC.CollectionCount(1);
            _gc2Last = GC.CollectionCount(2);
        }

        public static void OnFrame(float unscaledDt)
        {
            if (unscaledDt <= 0.0001f || unscaledDt > 0.5f) return; // 忽略暂停/读图大断档
            float ms = unscaledDt * 1000f;
            _frames.Add(ms);
            if (_winStart < 0f) _winStart = Time.realtimeSinceStartup;

            float elapsed = Time.realtimeSinceStartup - _winStart;
            if (elapsed >= 1.0f)
            {
                ComputeWindow(elapsed);
            }
        }

        public static void RecordSimFrameMs(double ms)
        {
            _winSimMs += ms;
            if (BenchAccumActive) BenchSimMsAccum += ms;
        }

        public static void RecordSimTick()
        {
            SimTick++;
            _winSimTicks++;
            if (BenchAccumActive) BenchSimTicksAccum++;
        }

        private static void ComputeWindow(float elapsedSec)
        {
            if (_frames.Count == 0)
            {
                _winStart = Time.realtimeSinceStartup;
                _winSimMs = 0; _winSimTicks = 0;
                return;
            }
            double sum = 0;
            var sorted = new List<float>(_frames);
            for (int i = 0; i < sorted.Count; i++) sum += sorted[i];
            sorted.Sort();

            AvgFrameMs = (float)(sum / sorted.Count);
            AvgFps = elapsedSec > 0f ? _frames.Count / elapsedSec : (AvgFrameMs > 0 ? 1000f / AvgFrameMs : 0f);
            P95FrameMs = sorted[Mathf.Clamp(Mathf.CeilToInt(sorted.Count * 0.95f) - 1, 0, sorted.Count - 1)];
            P99FrameMs = sorted[Mathf.Clamp(Mathf.CeilToInt(sorted.Count * 0.99f) - 1, 0, sorted.Count - 1)];
            SimMsPerFrame = (float)(_winSimMs / sorted.Count);
            WindowSimTicks = _winSimTicks;
            SimMsPerTick = _winSimTicks > 0 ? (float)(_winSimMs / _winSimTicks) : 0f;

            long ac = AiCheckedTotal - _lastAiChecked;
            long asK = AiSkippedTotal - _lastAiSkipped;
            _lastAiChecked = AiCheckedTotal;
            _lastAiSkipped = AiSkippedTotal;
            WindowAiChecked = ac;
            WindowAiSkipped = asK;

            int c0 = GC.CollectionCount(0), c1 = GC.CollectionCount(1), c2 = GC.CollectionCount(2);
            Gc0Delta = c0 - _gc0Last; Gc1Delta = c1 - _gc1Last; Gc2Delta = c2 - _gc2Last;
            _gc0Last = c0; _gc1Last = c1; _gc2Last = c2;
            TotalGc0Collects = c0;
            ManagedMemMb = (long)(GC.GetTotalMemory(false) / (1024 * 1024));

            _frames.Clear();
            _winSimMs = 0; _winSimTicks = 0;
            _winStart = Time.realtimeSinceStartup;
        }

        public static float AiSkipPercentWindow
        {
            get { return WindowAiChecked > 0 ? WindowAiSkipped * 100f / WindowAiChecked : 0f; }
        }

        public static float SimShareOfFrame
        {
            get { return AvgFrameMs > 0.01f ? Mathf.Clamp01(SimMsPerFrame / AvgFrameMs) : 0f; }
        }

        public static void AdaptiveStep()
        {
            var s = OptConfig.S;
            if (!s.adaptive || BenchmarkRunner.Running)
            {
                if (RuntimeState.AiStrideAdaptive != s.aiStrideBase)
                    RuntimeState.AiStrideAdaptive = s.aiStrideBase;
                return;
            }
            if (Time.realtimeSinceStartup < RuntimeState.NextAdaptiveCheck) return;
            if (Time.realtimeSinceStartup < RuntimeState.LastAdaptiveChangeTime + 8f) return;

            if (AvgFps < s.adaptiveTargetFps && SimShareOfFrame >= 0.28f && RuntimeState.AiStrideAdaptive < s.aiStrideMax)
            {
                RuntimeState.AiStrideAdaptive++;
                RuntimeState.LastAdaptiveChangeTime = Time.realtimeSinceStartup;
                RuntimeState.AdaptiveNoteKind = 1;
                RuntimeState.AdaptiveNote = Loc.AdaptiveNoteText();
            }
            else if (AvgFps > s.adaptiveTargetFps + 12f && RuntimeState.AiStrideAdaptive > s.aiStrideBase)
            {
                RuntimeState.AiStrideAdaptive--;
                RuntimeState.LastAdaptiveChangeTime = Time.realtimeSinceStartup;
                RuntimeState.AdaptiveNoteKind = 2;
                RuntimeState.AdaptiveNote = Loc.AdaptiveNoteText();
            }
            RuntimeState.NextAdaptiveCheck = Time.realtimeSinceStartup + 3f;
        }
    }
}
