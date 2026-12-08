using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Logging;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace HozDragonCreatorTweaker
{
    /// <summary>
    /// 光影与后处理：阴影、主光、环境光、Volume。
    /// </summary>
    public class LightingManager
    {
        public const int AmbientOriginal = 0;
        public const int AmbientSkybox = 1;
        public const int AmbientFlat = 2;

        readonly ManualLogSource log;
        Light sun;
        Camera cam;
        UniversalAdditionalCameraData camData;
        UniversalRenderPipelineAsset urp;
        bool urpIsUniversal;

        // 原始状态，便于关掉插件后恢复
        UnityEngine.ShadowQuality origShadows;
        LightShadows origSunShadows;
        float origSunShadowStrength;
        Color origSunColor;
        float origSunIntensity;
        Quaternion origSunRotation;
        bool origSunEnabled;
        AmbientMode origAmbientMode;
        Color origAmbientLight;
        Color origAmbientSky;
        Color origAmbientEquator;
        Color origAmbientGround;
        float origAmbientIntensity;
        float origReflectionIntensity;
        float origUrpShadowDistance;
        bool origSoftShadows;
        bool origCamPost;

        readonly List<Light> otherLights = new List<Light>();
        readonly List<LightShadows> otherShadows = new List<LightShadows>();

        GameObject volumeGo;
        Volume volume;
        VolumeProfile profile;
        Bloom bloom;
        Tonemapping tonemap;
        ColorAdjustments colorAdj;
        Vignette vignette;

        bool captured;
        bool hasShadowDistanceField;
        bool hasMainLightShadowField;
        bool origMainLightShadows;
        bool hasSoftShadowsField;
        float appliedShadowDistance = float.NaN;

        public bool Captured { get { return captured; } }
        public bool HasSun { get { return sun != null; } }
        public UnityEngine.ShadowQuality OriginalShadowQuality { get { return origShadows; } }
        public LightShadows OriginalLightShadow { get { return origSunShadows; } }
        public Color OriginalLightColor { get { return origSunColor; } }
        public float OriginalLightIntensity { get { return origSunIntensity; } }
        public Vector3 OriginalLightEuler { get { return origSunRotation.eulerAngles; } }
        public float OriginalShadowDistance { get { return origUrpShadowDistance; } }
        public Color OriginalAmbientColor { get { return origAmbientLight; } }
        public float OriginalAmbientIntensity { get { return origAmbientIntensity; } }
        public AmbientMode OriginalAmbientMode { get { return origAmbientMode; } }
        public bool OriginalCameraPost { get { return origCamPost; } }

        public bool VolumeReady { get; private set; }
        public bool CameraPostReady { get; private set; }
        public string SunName { get; private set; }
        public string PipelineName { get; private set; }
        public string PostStatus { get; private set; }

        public LightingManager(ManualLogSource logger)
        {
            log = logger;
            SunName = "(none)";
            PipelineName = "(none)";
            PostStatus = "not probed";
        }

        public void Capture()
        {
            try
            {
                origShadows = QualitySettings.shadows;
                origAmbientMode = RenderSettings.ambientMode;
                origAmbientLight = RenderSettings.ambientLight;
                origAmbientSky = RenderSettings.ambientSkyColor;
                origAmbientEquator = RenderSettings.ambientEquatorColor;
                origAmbientGround = RenderSettings.ambientGroundColor;
                origAmbientIntensity = RenderSettings.ambientIntensity;
                origReflectionIntensity = RenderSettings.reflectionIntensity;

                sun = FindSun();
                if (sun != null)
                {
                    origSunShadows = sun.shadows;
                    origSunShadowStrength = sun.shadowStrength;
                    origSunColor = sun.color;
                    origSunIntensity = sun.intensity;
                    origSunRotation = sun.transform.rotation;
                    origSunEnabled = sun.enabled;
                    SunName = sun.name;
                }
                else
                {
                    log.LogWarning("[Light] no directional light found in scene");
                }

                // 其它平行光：运行期会关掉它们的阴影，避免出现第二层影子
                otherLights.Clear();
                otherShadows.Clear();
                Light[] lights = UnityEngine.Object.FindObjectsOfType<Light>();
                for (int i = 0; i < lights.Length; i++)
                {
                    Light l = lights[i];
                    if (l == null || l == sun || l.type != LightType.Directional) continue;
                    otherLights.Add(l);
                    otherShadows.Add(l.shadows);
                }
                if (otherLights.Count > 0)
                    log.LogInfo("[Light] extra directional lights=" + otherLights.Count + " (shadows will be muted)");

                cam = FindMainCamera();
                if (cam != null)
                {
                    camData = cam.GetComponent<UniversalAdditionalCameraData>();
                    log.LogInfo("[Light] camera='" + cam.name + "' fov=" + cam.fieldOfView
                        + " additionalCameraData=" + (camData != null));
                }

                RenderPipelineAsset rp = GraphicsSettings.renderPipelineAsset;
                if (rp == null) rp = QualitySettings.renderPipeline;
                urp = rp as UniversalRenderPipelineAsset;
                urpIsUniversal = urp != null;
                PipelineName = rp != null ? rp.GetType().Name : "(null)";
                log.LogInfo("[Light] pipeline asset=" + PipelineName + " isUniversal=" + urpIsUniversal);

                if (urp != null)
                {
                    object d = GetMember(urp, "m_ShadowDistance");
                    if (d != null)
                    {
                        hasShadowDistanceField = true;
                        origUrpShadowDistance = Convert.ToSingle(d);
                    }
                    object mls = GetMember(urp, "m_MainLightShadowsSupported");
                    if (mls != null)
                    {
                        hasMainLightShadowField = true;
                        origMainLightShadows = Convert.ToBoolean(mls);
                    }
                    object s = GetMember(urp, "m_SoftShadowsSupported");
                    if (s != null)
                    {
                        hasSoftShadowsField = true;
                        origSoftShadows = Convert.ToBoolean(s);
                    }
                    log.LogInfo("[Light] urp mainLightShadowField=" + hasMainLightShadowField + " (" + origMainLightShadows + ")");
                    log.LogInfo("[Light] urp shadowDistanceField=" + hasShadowDistanceField
                        + " (" + origUrpShadowDistance + ") softShadowField=" + hasSoftShadowsField
                        + " (" + origSoftShadows + ")");
                }

                ProbePostProcess();
                BuildVolume();
                captured = true;
            }
            catch (Exception e)
            {
                log.LogWarning("[Light] capture failed: " + e);
            }
        }

        void ProbePostProcess()
        {
            try
            {
                bool dataOk = true;
                if (urp != null)
                {
                    object list = GetMember(urp, "m_RendererDataList");
                    Array arr = list as Array;
                    if (arr != null && arr.Length > 0)
                    {
                        object rendererData = arr.GetValue(0);
                        object pp = GetMember(rendererData, "postProcessData");
                        dataOk = pp != null;
                        log.LogInfo("[Light] rendererData[0]=" + (rendererData != null ? rendererData.GetType().Name : "null")
                            + " postProcessData=" + (pp != null ? pp.GetType().Name : "null"));
                    }
                }
                PostStatus = "renderer postProcessData=" + dataOk;
                CameraPostReady = camData != null && dataOk;
                if (camData != null)
                {
                    origCamPost = camData.renderPostProcessing;
                    log.LogInfo("[Light] camera renderPostProcessing(orig)=" + camData.renderPostProcessing);
                }
            }
            catch (Exception e)
            {
                PostStatus = "probe failed: " + e.Message;
                log.LogWarning("[Light] postprocess probe failed: " + e);
            }
        }

        void BuildVolume()
        {
            try
            {
                volumeGo = new GameObject("HOZTweaker_Volume");
                volumeGo.hideFlags = HideFlags.DontSave;
                volumeGo.layer = 0;
                volumeGo.SetActive(false);
                volume = volumeGo.AddComponent<Volume>();
                volume.isGlobal = true;
                volume.priority = 100f;

                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                profile.name = "HOZTweaker_Profile";
                bloom = profile.Add<Bloom>(true);
                tonemap = profile.Add<Tonemapping>(true);
                colorAdj = profile.Add<ColorAdjustments>(true);
                vignette = profile.Add<Vignette>(true);

                // 中性初值：打开后处理时画面不应有任何变化
                bloom.threshold.value = 1.1f;
                bloom.intensity.value = 0f;
                bloom.scatter.value = 0.7f;
                bloom.highQualityFiltering.value = true;
                tonemap.mode.value = TonemappingMode.None;
                colorAdj.postExposure.value = 0f;
                colorAdj.contrast.value = 0f;
                colorAdj.saturation.value = 0f;
                vignette.intensity.value = 0f;
                vignette.smoothness.value = 0.35f;

                volume.sharedProfile = profile;
                VolumeReady = true;
                log.LogInfo("[Light] neutral Volume ready (inactive by default)");
            }
            catch (Exception e)
            {
                VolumeReady = false;
                log.LogWarning("[Light] volume creation failed: " + e);
            }
        }

        public void Apply(TweakerConfig c)
        {
            if (!captured) return;
            try
            {
                // 0 = 原版；1 = 自定义。片元颜色 = 色 × (环光×3 + ramp×主光)，两侧耦合，故不拆分。
                if (Mathf.Clamp(c.LightMode, 0, 1) == 0) RestoreOriginalLighting();
                else
                {
                    ApplyShadow(c);
                    ApplyAmbient(c);
                }
                ApplyPost(c);
            }
            catch (Exception e)
            {
                log.LogWarning("[Light] apply failed: " + e);
            }
        }

        /// <summary>全局阴影渲染档位：0 关 / 1 仅硬 / 2 全部。</summary>
        /// <summary>原版光照：主光与环境光全部写回。</summary>
        void RestoreOriginalLighting()
        {
            RestoreOriginalSun();
            RestoreOriginalAmbient();
        }

        /// <summary>主光 + 阴影恢复原版（阴影质量 / URP 资产字段 / 主光颜色强度角度 / 其它平行光）。</summary>
        void RestoreOriginalSun()
        {
            QualitySettings.shadows = origShadows;
            if (urp != null)
            {
                if (hasMainLightShadowField) SetMember(urp, "m_MainLightShadowsSupported", origMainLightShadows);
                if (hasSoftShadowsField) SetMember(urp, "m_SoftShadowsSupported", origSoftShadows);
                if (hasShadowDistanceField && origUrpShadowDistance > 0f) SetMember(urp, "m_ShadowDistance", origUrpShadowDistance);
            }
            appliedShadowDistance = float.NaN;

            if (sun != null)
            {
                sun.enabled = origSunEnabled;
                sun.shadows = origSunShadows;
                sun.shadowStrength = origSunShadowStrength;
                sun.color = origSunColor;
                sun.intensity = origSunIntensity;
                sun.transform.rotation = origSunRotation;
            }
            for (int i = 0; i < otherLights.Count && i < otherShadows.Count; i++)
            {
                if (otherLights[i] != null) otherLights[i].shadows = otherShadows[i];
            }
        }

        /// <summary>环境光恢复原版（模式 / 三色 / 强度 / 反射）。</summary>
        void RestoreOriginalAmbient()
        {
            RenderSettings.ambientMode = origAmbientMode;
            RenderSettings.ambientLight = origAmbientLight;
            RenderSettings.ambientSkyColor = origAmbientSky;
            RenderSettings.ambientEquatorColor = origAmbientEquator;
            RenderSettings.ambientGroundColor = origAmbientGround;
            RenderSettings.ambientIntensity = origAmbientIntensity;
            RenderSettings.reflectionIntensity = origReflectionIntensity;
        }

        void ApplyShadow(TweakerConfig c)
        {
            int globalMode = Mathf.Clamp(c.GlobalShadowMode, 0, 2);
            int lightMode = globalMode;


            // URP 10 读资产字段，QualitySettings.shadows 只对内置管线有效，两边都要写。
            QualitySettings.shadows = globalMode == 0
                ? UnityEngine.ShadowQuality.Disable
                : globalMode == 1 ? UnityEngine.ShadowQuality.HardOnly : UnityEngine.ShadowQuality.All;
            if (urp != null)
            {
                if (hasMainLightShadowField) SetMember(urp, "m_MainLightShadowsSupported", globalMode > 0);
                if (hasSoftShadowsField) SetMember(urp, "m_SoftShadowsSupported", globalMode == 2);
            }

            if (sun != null)
            {
                sun.enabled = true;
                sun.shadows = lightMode == 0 ? LightShadows.None : lightMode == 1 ? LightShadows.Hard : LightShadows.Soft;
                sun.shadowStrength = Mathf.Clamp01(c.ShadowStrength);
                sun.color = new Color(c.LightR, c.LightG, c.LightB);
                sun.intensity = c.LightIntensity;
                sun.transform.rotation = Quaternion.Euler(c.LightPitch, c.LightYaw, 0f);
            }

            for (int i = 0; i < otherLights.Count; i++)
            {
                if (otherLights[i] != null) otherLights[i].shadows = LightShadows.None;
            }

            if (urp != null && hasShadowDistanceField)
            {
                if (!Mathf.Approximately(appliedShadowDistance, c.ShadowDistance))
                {
                    SetMember(urp, "m_ShadowDistance", c.ShadowDistance);
                    appliedShadowDistance = c.ShadowDistance;
                }
            }
            // 主光跟随全局档位：关 → None，硬 → Hard，软 → Soft。

        }

        /// <summary>面板上显示的「当前实际生效」结果。</summary>
        public string ShadowStatus(TweakerConfig c)
        {
            int g = Mathf.Clamp(c.GlobalShadowMode, 0, 2);
            if (g == 0) return L10n.T("light.shadow.0");
            return g == 1 ? L10n.T("light.shadow.1") : L10n.T("light.shadow.2");
        }

        /// <summary>
        /// 环境光：一个倍率作用在原版环境色上。
        /// Flat 模式下 Unity 忽略 ambientIntensity，所以必须缩放 ambientLight 本身。
        /// </summary>
        void ApplyAmbient(TweakerConfig c)
        {
            float s = Mathf.Clamp(c.AmbientScale, 0f, 2.5f);
            switch (c.AmbientMode)
            {
                case AmbientSkybox:
                    RenderSettings.ambientMode = AmbientMode.Skybox;
                    RenderSettings.ambientIntensity = Mathf.Clamp(origAmbientIntensity * s, 0f, 4f);
                    break;

                case AmbientFlat:
                    RenderSettings.ambientMode = AmbientMode.Flat;
                    RenderSettings.ambientLight = new Color(c.AmbientR, c.AmbientG, c.AmbientB) * s;
                    break;

                default:
                    RenderSettings.ambientMode = origAmbientMode;
                    if (origAmbientMode == AmbientMode.Skybox)
                    {
                        RenderSettings.ambientIntensity = Mathf.Clamp(origAmbientIntensity * s, 0f, 4f);
                    }
                    else if (origAmbientMode == AmbientMode.Trilight)
                    {
                        RenderSettings.ambientSkyColor = origAmbientSky * s;
                        RenderSettings.ambientEquatorColor = origAmbientEquator * s;
                        RenderSettings.ambientGroundColor = origAmbientGround * s;
                    }
                    else
                    {
                        RenderSettings.ambientLight = origAmbientLight * s;
                    }
                    break;
            }
        }

        void ApplyPost(TweakerConfig c)
        {
            if (camData != null)
            {
                // 关闭后处理时恢复相机原本的设置（最小改动：不改变原版观感）
                camData.renderPostProcessing = c.PostEnabled ? true : origCamPost;
            }

            if (!VolumeReady) return;
            volumeGo.SetActive(c.PostEnabled);
            if (!c.PostEnabled) return;

            bloom.intensity.value = Mathf.Clamp(c.BloomIntensity, 0f, 2f);
            bloom.threshold.value = Mathf.Clamp(c.BloomThreshold, 0f, 3f);
            tonemap.mode.value = (TonemappingMode)Mathf.Clamp(c.TonemapMode, 0, 2);
            colorAdj.postExposure.value = Mathf.Clamp(c.PostExposure, -2f, 2f);
            colorAdj.contrast.value = Mathf.Clamp(c.Contrast, -100f, 100f);
            colorAdj.saturation.value = Mathf.Clamp(c.Saturation, -100f, 100f);
            vignette.intensity.value = Mathf.Clamp01(c.VignetteIntensity);
        }

        public string Describe()
        {
            return string.Format("sun={0} pipeline={1} volume={2} camPost={3} {4}",
                SunName, PipelineName, VolumeReady, CameraPostReady, PostStatus);
        }

        Light FindSun()
        {
            if (RenderSettings.sun != null) return RenderSettings.sun;
            Light fallback = null;
            Light[] lights = UnityEngine.Object.FindObjectsOfType<Light>();
            for (int i = 0; i < lights.Length; i++)
            {
                Light l = lights[i];
                if (l == null || l.type != LightType.Directional) continue;
                if (l.name.IndexOf("Directional", StringComparison.OrdinalIgnoreCase) >= 0) return l;
                if (fallback == null && l.isActiveAndEnabled) fallback = l;
            }
            return fallback;
        }

        Camera FindMainCamera()
        {
            Camera[] cams = Camera.allCameras;
            for (int i = 0; i < cams.Length; i++)
            {
                if (cams[i] != null && cams[i].name == "Main Camera") return cams[i];
            }
            if (Camera.main != null) return Camera.main;
            for (int i = 0; i < cams.Length; i++)
            {
                if (cams[i] != null && cams[i].isActiveAndEnabled) return cams[i];
            }
            return null;
        }

        static object GetMember(object obj, string name)
        {
            if (obj == null) return null;
            Type t = obj.GetType();
            while (t != null)
            {
                FieldInfo f = t.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                if (f != null) return f.GetValue(obj);
                PropertyInfo p = t.GetProperty(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                if (p != null && p.CanRead) return p.GetValue(obj, null);
                t = t.BaseType;
            }
            return null;
        }

        static bool SetMember(object obj, string name, object value)
        {
            if (obj == null) return false;
            Type t = obj.GetType();
            while (t != null)
            {
                FieldInfo f = t.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                if (f != null)
                {
                    f.SetValue(obj, Convert.ChangeType(value, f.FieldType));
                    return true;
                }
                PropertyInfo p = t.GetProperty(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                if (p != null && p.CanWrite)
                {
                    p.SetValue(obj, Convert.ChangeType(value, p.PropertyType), null);
                    return true;
                }
                t = t.BaseType;
            }
            return false;
        }
    }
}
