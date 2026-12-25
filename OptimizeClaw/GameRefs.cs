using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace OptimizeClaw
{
    /// <summary>
    /// 原版非公开成员的缓存零装箱访问器。
    /// NML 预编译模式下加载的是原版 Assembly-CSharp.dll，直接强类型引用 private/internal 字段会在 JIT 抛 FieldAccessException。
    /// Harmony FieldRef 返回 ref 字段引用，值类型字段读写均不装箱；冷路径单次方法调用用 MethodInfo.Invoke。
    /// </summary>
    public static class GameRefs
    {
        private static readonly AccessTools.FieldRef<Actor, bool> _updateDone = AccessTools.FieldRefAccess<Actor, bool>("_update_done");
        private static readonly AccessTools.FieldRef<Actor, bool> _behSkip = AccessTools.FieldRefAccess<Actor, bool>("_beh_skip");
        private static readonly AccessTools.FieldRef<Actor, bool> _possessed = AccessTools.FieldRefAccess<Actor, bool>("_has_status_possessed");
        private static readonly AccessTools.FieldRef<Actor, bool> _attackTarget = AccessTools.FieldRefAccess<Actor, bool>("has_attack_target");
        private static readonly AccessTools.FieldRef<Actor, bool> _forces = AccessTools.FieldRefAccess<Actor, bool>("under_forces");
        private static readonly AccessTools.FieldRef<Actor, bool> _visible = AccessTools.FieldRefAccess<Actor, bool>("is_visible");
        private static readonly AccessTools.FieldRef<Actor, AiSystemActor> _ai = AccessTools.FieldRefAccess<Actor, AiSystemActor>("ai");
        private static readonly AccessTools.FieldRef<Actor, BaseSimObject> _attackedBy = AccessTools.FieldRefAccess<Actor, BaseSimObject>("attackedBy");

        private static readonly AccessTools.FieldRef<MapBox, MapStats> _mapStats = AccessTools.FieldRefAccess<MapBox, MapStats>("map_stats");
        private static readonly AccessTools.FieldRef<MapBox, bool> _mapPaused = AccessTools.FieldRefAccess<MapBox, bool>("_is_paused");
        private static readonly AccessTools.FieldRef<MapBox, SaveManager> _saveMgr = AccessTools.FieldRefAccess<MapBox, SaveManager>("save_manager");
        private static readonly AccessTools.FieldRef<MoveCamera, Camera> _mcCam = AccessTools.FieldRefAccess<MoveCamera, Camera>("main_camera");

        private static readonly AccessTools.FieldRef<AiSystemActor, ai.behaviours.BehaviourTaskActor> _task;
        private static readonly FieldInfo _mcInstanceF = typeof(MoveCamera).GetField("instance", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        private static readonly MethodInfo _isInMagnetMi = typeof(Actor).GetMethod("isInMagnet", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        private delegate bool InMagnetDelegate(Actor a);
        private static readonly InMagnetDelegate _inMagnetDelegate;
        private static readonly bool _usingInMagnetDelegate;

        static GameRefs()
        {
            try
            {
                FieldInfo ft = PatchHub.FindField(typeof(AiSystemActor), "task");
                if (ft != null) _task = AccessTools.FieldRefAccess<AiSystemActor, ai.behaviours.BehaviourTaskActor>(ft);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[OptimizeClaw] task FieldRef 初始化失败：" + ex.Message);
            }

            try
            {
                _inMagnetDelegate = AccessTools.MethodDelegate<InMagnetDelegate>(_isInMagnetMi, null, true);
                _usingInMagnetDelegate = _inMagnetDelegate != null;
            }
            catch (Exception ex)
            {
                _usingInMagnetDelegate = false;
                Debug.LogWarning("[OptimizeClaw] isInMagnet MethodDelegate 初始化失败，退回反射：" + ex.Message);
            }
        }

        public static bool UpdateDone(Actor a) { return _updateDone(a); }
        public static bool BehSkip(Actor a) { return _behSkip(a); }
        public static bool Possessed(Actor a) { return _possessed(a); }
        public static bool AttackTarget(Actor a) { return _attackTarget(a); }
        public static bool Forces(Actor a) { return _forces(a); }
        public static bool Visible(Actor a) { return _visible(a); }
        public static BaseSimObject AttackedBy(Actor a) { return _attackedBy(a); }

        public static AiSystemActor Ai(Actor a) { return _ai(a); }

        public static bool InCombatTask(AiSystemActor ai)
        {
            try
            {
                if (ai == null || _task == null) return false;
                var task = _task(ai);
                return task != null && task.in_combat;
            }
            catch { return false; }
        }

        public static bool IsInMagnet(Actor a)
        {
            try
            {
                if (_usingInMagnetDelegate) return _inMagnetDelegate(a);
                if (_isInMagnetMi != null) return (bool)_isInMagnetMi.Invoke(a, null);
            }
            catch { }
            return false;
        }

        public static MapStats Stats()
        {
            try
            {
                MapBox mb = MapBox.instance;
                return mb != null ? _mapStats(mb) : null;
            }
            catch { return null; }
        }

        public static bool GetMapPaused(MapBox mb)
        {
            try { return mb != null && _mapPaused(mb); } catch { return false; }
        }

        public static void SetMapPaused(MapBox mb, bool value)
        {
            try
            {
                if (mb != null)
                {
                    ref bool slot = ref _mapPaused(mb);
                    slot = value;
                }
            }
            catch { }
        }

        public static SaveManager SaveMgr()
        {
            try
            {
                MapBox mb = MapBox.instance;
                return mb != null ? _saveMgr(mb) : null;
            }
            catch { return null; }
        }

        public static MoveCamera McInstance()
        {
            try { return _mcInstanceF != null ? (MoveCamera)_mcInstanceF.GetValue(null) : null; }
            catch { return null; }
        }

        public static Camera MainCam()
        {
            try
            {
                MoveCamera mc = McInstance();
                Camera c = mc != null ? _mcCam(mc) : null;
                return c != null ? c : Camera.main;
            }
            catch { return Camera.main; }
        }
    }
}
