using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace HozDragonCreatorTweaker
{
    // 视图辅助：隐藏展示底座 + 解除轨道相机俯仰限制（Harmony 替换 Orbiter.drag 里的 -30..89 夹取）
    public class ViewManager
    {
        public const float PitchLimitMin = -89f;
        public const float PitchLimitMax = 89f;

        readonly ManualLogSource log;
        GameObject baseObj;
        Transform dragonRoot;
        readonly List<GameObject> hidden = new List<GameObject>();
        bool captured;
        bool stateKnown;
        bool lastHide;

        public bool BaseFound { get { return baseObj != null; } }
        public int HiddenCount { get { return hidden.Count; } }
        public string DragonRootName { get { return dragonRoot != null ? dragonRoot.name : "<none>"; } }

        public ViewManager(ManualLogSource l)
        {
            log = l;
        }

        public void Capture()
        {
            captured = true;
            baseObj = GameObject.Find("BASE");
            if (baseObj == null)
            {
                log.LogWarning("[View] BASE not found");
                return;
            }
            // 根 = BASE 下第一个带 SkinnedMeshRenderer 的直接子节点（通常是 Dragontest13）
            foreach (SkinnedMeshRenderer smr in baseObj.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                Transform t = smr.transform;
                while (t.parent != null && t.parent != baseObj.transform) t = t.parent;
                dragonRoot = t;
                break;
            }
            log.LogInfo("[View] BASE found, dragonRoot=" + DragonRootName + ", children=" + baseObj.transform.childCount);
        }

        public void Apply(TweakerConfig cfg)
        {
            if (!captured || baseObj == null) Capture();
            if (baseObj == null) return;
            if (stateKnown && lastHide == cfg.HideBase) return;
            Show();
            if (cfg.HideBase) Hide();
            lastHide = cfg.HideBase;
            stateKnown = true;
        }

        public void Show()
        {
            for (int i = 0; i < hidden.Count; i++)
            {
                if (hidden[i] != null) hidden[i].SetActive(true);
            }
            hidden.Clear();
            stateKnown = true;
            lastHide = false;
        }

        public void Hide()
        {
            if (baseObj == null) return;
            hidden.Clear();
            Renderer[] rs = baseObj.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < rs.Length; i++)
            {
                Renderer r = rs[i];
                if (r == null) continue;
                if (dragonRoot != null && r.transform.IsChildOf(dragonRoot)) continue;
                if (!r.gameObject.activeSelf) continue;
                r.gameObject.SetActive(false);
                hidden.Add(r.gameObject);
            }
            stateKnown = true;
            lastHide = true;
            log.LogInfo("[View] base hidden: " + hidden.Count + " renderer object(s)");
        }

        public Transform FindCamhold()
        {
            GameObject go = GameObject.Find("CAM ROTATE");
            if (go != null) return go.transform;
            try
            {
                Type ot = Type.GetType("Orbiter, Assembly-CSharp");
                if (ot != null)
                {
                    UnityEngine.Object o = UnityEngine.Object.FindObjectOfType(ot);
                    if (o != null)
                    {
                        FieldInfo f = ot.GetField("camhold");
                        if (f != null) return f.GetValue(o) as Transform;
                    }
                }
            }
            catch (Exception e)
            {
                log.LogWarning("[View] find camhold failed: " + e.Message);
            }
            return null;
        }

        // 直接设定轨道相机俯仰角（度）。用于「看底部」按钮/自动测试。
        public bool SetPitch(float deg)
        {
            Transform t = FindCamhold();
            if (t == null) return false;
            Vector3 e = t.eulerAngles;
            t.eulerAngles = new Vector3(deg, e.y, 0f);
            log.LogInfo("[View] camera pitch set to " + deg.ToString("F1") + " (was " + e.x.ToString("F1") + ")");
            return true;
        }

        public float GetPitch()
        {
            Transform t = FindCamhold();
            if (t == null) return 0f;
            float x = t.eulerAngles.x;
            if (x > 180f) x -= 360f;
            return x;
        }

        public static bool TryPatch(Harmony harmony, ManualLogSource log)
        {
            try
            {
                Type ot = Type.GetType("Orbiter, Assembly-CSharp");
                if (ot == null)
                {
                    log.LogWarning("[View] Orbiter type not found, pitch limit stays");
                    return false;
                }
                MethodInfo drag = ot.GetMethod("drag", BindingFlags.Public | BindingFlags.Instance);
                if (drag == null)
                {
                    log.LogWarning("[View] Orbiter.drag not found");
                    return false;
                }
                OrbitProbe.Init(ot, log);
                harmony.Patch(drag, prefix: new HarmonyMethod(typeof(OrbitProbe).GetMethod("Prefix", BindingFlags.Public | BindingFlags.Static)));
                MethodInfo begin = ot.GetMethod("begindrag", BindingFlags.Public | BindingFlags.Instance | BindingFlags.NonPublic);
                if (begin != null)
                {
                    harmony.Patch(begin, prefix: new HarmonyMethod(typeof(OrbitProbe).GetMethod("BeginPrefix", BindingFlags.Public | BindingFlags.Static)));
                    log.LogInfo("[View] Orbiter.begindrag patched (drag start snapshot)");
                }
                else
                {
                    log.LogWarning("[View] Orbiter.begindrag not found");
                }
                log.LogInfo("[View] Orbiter.drag patched (free pitch when enabled)");
                return true;
            }
            catch (Exception e)
            {
                log.LogWarning("[View] patch failed: " + e);
                return false;
            }
        }
    }

    // 复刻 Orbiter.drag 但不夹取俯仰角；仅当配置开启 UnlockPitch 时生效（否则走原方法）
    static class OrbitProbe
    {
        static Type type;
        static FieldInfo fCamhold;
        static FieldInfo fScale;
        static ManualLogSource log;

        // 自己记录拖拽起点，不依赖 Orbiter 的私有字段（那些字段一旦改名/被内联就静默失效）
        static Vector3 startMouse;
        static Vector3 startEuler;
        static bool haveStart;
        static bool logged;
        static int dragCalls;

        public static void Init(Type t, ManualLogSource l)
        {
            type = t;
            log = l;
            fCamhold = t.GetField("camhold", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            fScale = t.GetField("scaleFactor", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (log != null)
                log.LogInfo("[View] orbit probe: camhold=" + (fCamhold != null) + " scaleFactor=" + (fScale != null));
        }

        static Transform Camhold(MonoBehaviour inst)
        {
            if (fCamhold == null) return null;
            return fCamhold.GetValue(inst) as Transform;
        }

        /// <summary>按下时记下鼠标位置与相机姿态（原方法照常执行）。</summary>
        public static void BeginPrefix(MonoBehaviour __instance)
        {
            TweakerConfig cfg = TweakerPlugin.Cfg;
            if (cfg == null || !cfg.UnlockPitch) return;
            try
            {
                Transform ch = Camhold(__instance);
                if (ch == null) return;
                startMouse = Input.mousePosition;
                startEuler = NormalizeEuler(ch.eulerAngles);
                haveStart = true;
                dragCalls = 0;
                if (log != null && TweakerPlugin.Cfg != null && TweakerPlugin.Cfg.VerboseProbe)
                    log.LogInfo("[View] begin drag: raw=" + ch.eulerAngles.x.ToString("F1")
                        + " normalized=" + startEuler.x.ToString("F1"));
            }
            catch (Exception e)
            {
                if (log != null) log.LogWarning("[View] orbit begin failed: " + e.Message);
            }
        }

        /// <summary>
        /// 统一折算到 -180..180 再参与计算。
        /// </summary>
        static Vector3 NormalizeEuler(Vector3 e)
        {
            float x = e.x; if (x > 180f) x -= 360f;
            float y = e.y; if (y > 180f) y -= 360f;
            return new Vector3(x, y, 0f);
        }

        /// <summary>拖拽：自己算角度（不夹 -30..89），返回 false 阻止原方法。</summary>
        public static bool Prefix(MonoBehaviour __instance)
        {
            TweakerConfig cfg = TweakerPlugin.Cfg;
            if (cfg == null || !cfg.UnlockPitch) return true;
            try
            {
                Transform ch = Camhold(__instance);
                if (ch == null) { if (log != null) log.LogWarning("[View] camhold missing, fallback to default drag"); return true; }
                if (!haveStart)
                {
                    startMouse = Input.mousePosition;
                    startEuler = NormalizeEuler(ch.eulerAngles);
                    haveStart = true;
                }

                float sf = 1f;
                if (fScale != null)
                {
                    object v = fScale.GetValue(__instance);
                    if (v is float) sf = (float)v;
                }

                float min = ViewManager.PitchLimitMin;
                float max = ViewManager.PitchLimitMax;

                Vector3 cur = Input.mousePosition;
                float x = startEuler.x - (cur.y - startMouse.y) * sf;
                float y = startEuler.y + (cur.x - startMouse.x) * sf;
                x = Mathf.Clamp(x, min, max);
                ch.eulerAngles = new Vector3(x, y, 0f);

                dragCalls++;
                if (log != null && dragCalls <= 3 && TweakerPlugin.Cfg != null && TweakerPlugin.Cfg.VerboseProbe)
                    log.LogInfo("[View] drag#" + dragCalls + " x=" + x.ToString("F1")
                        + " start=" + startEuler.x.ToString("F1")
                        + " dMouse=" + (cur.y - startMouse.y).ToString("F0"));

                if (!logged && log != null)
                {
                    logged = true;
                    log.LogInfo("[View] orbit override active: x=" + x.ToString("F1") + " range " + min.ToString("F0") + ".." + max.ToString("F0"));
                }
                return false;
            }
            catch (Exception e)
            {
                if (log != null) log.LogWarning("[View] orbit prefix failed: " + e.Message);
                return true;
            }
        }
    }
}
