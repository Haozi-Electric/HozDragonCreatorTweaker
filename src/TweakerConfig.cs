using System;
using System.IO;
using BepInEx;
using UnityEngine;

namespace HozDragonCreatorTweaker
{
    [Serializable]
    public class TweakerConfig
    {
        // 小于当前版本时用捕获到的原值重写视觉默认值
        public int ConfigVersion = 0;

        public bool PanelVisible = true;
        public string Language = "zh-CN";

        // 0 = 游戏原版天空盒, 1 = 纯色, 2 = 图片天空盒
        public int BackgroundMode = 0;
        public float BgR = 0.115f, BgG = 0.13f, BgB = 0.17f;
        public string SkyboxPath = "";
        public float SkyboxExposure = 1f;
        public float SkyboxRotation = 0f;

        // 0 = 原版光照, 1 = 自定义光照（主光 + 环境光）
        public int LightMode = 0;

        // 0 = 关闭, 1 = 硬阴影, 2 = 软阴影
        // 两个独立开关：全局阴影渲染质量（QualitySettings）与主光自身投影（Light.shadows）
        public int GlobalShadowMode = 2;
        public int LightShadowMode = 2;
        public float ShadowDistance = 40f;
        public float ShadowStrength = 1f;
        public float LightIntensity = 0.75f;
        public float LightR = 1f, LightG = 0.957f, LightB = 0.839f;
        public float LightYaw = 50f, LightPitch = 40f;
        // 0=原版 1=天空盒 2=纯色；倍率作用在原版环境色上，1.0 = 完全原版
        public int AmbientMode = 0;
        public float AmbientScale = 1f;
        public float AmbientR = 0.129f, AmbientG = 0.136f, AmbientB = 0.16f;

        public bool PostEnabled = false;
        // 0 = None, 1 = Neutral, 2 = ACES
        public int TonemapMode = 0;
        public float PostExposure = 0f;
        public float BloomIntensity = 0f;
        public float BloomThreshold = 1.1f;
        public float Contrast = 0f;
        public float Saturation = 0f;
        public float VignetteIntensity = 0f;

        public int ScreenshotScale = 2;
        public bool ScreenshotTransparent = false;

        // 视图：隐藏展示底座 / 解除轨道相机俯仰死区
        public bool HideBase = false;
        public bool UnlockPitch = false;
        // 俯仰范围已硬编码（-89..89），这两个字段仅为兼容旧配置文件保留
        public float PitchMin = -89f;
        public float PitchMax = 89f;
        public bool VerboseProbe = true;

        public static string FilePath
        {
            get { return Path.Combine(Paths.ConfigPath, "HozDragonCreatorTweaker.json"); }
        }

        static void MigrateLegacyFile(string legacyName)
        {
            try
            {
                string legacy = Path.Combine(Paths.ConfigPath, legacyName);
                if (File.Exists(FilePath) || !File.Exists(legacy)) return;
                File.Copy(legacy, FilePath);
            }
            catch (Exception)
            {
            }
        }

        public static TweakerConfig Load()
        {
            try
            {
                MigrateLegacyFile("DragonCreatorTuner.json");
                if (File.Exists(FilePath))
                {
                    string json = File.ReadAllText(FilePath);
                    TweakerConfig c = JsonUtility.FromJson<TweakerConfig>(json);
                    if (c != null)
                    {
                        Debug.Log("[HOZTweaker] config loaded: " + FilePath);
                        return c;
                    }
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[HOZTweaker] config load failed: " + e.Message);
            }
            return new TweakerConfig();
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Paths.ConfigPath);
                File.WriteAllText(FilePath, JsonUtility.ToJson(this, true));
            }
            catch (Exception e)
            {
                Debug.LogWarning("[HOZTweaker] config save failed: " + e.Message);
            }
        }
    }
}
