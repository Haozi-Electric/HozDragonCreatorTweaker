using System;
using System.IO;
using BepInEx;
using BepInEx.Logging;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace HozDragonCreatorTweaker
{
    /// <summary>
    /// 原生截图：主相机渲染到 RenderTexture（超采样 + 可透明背景）后写 PNG。
    /// 另提供 ScreenCapture 快速截图（含 UI）。
    /// </summary>
    public class ScreenshotManager
    {
        readonly ManualLogSource log;
        Camera cam;

        public ScreenshotManager(ManualLogSource logger)
        {
            log = logger;
        }

        public void Capture()
        {
            cam = FindMainCamera();
        }

        public static string OutputDir
        {
            get { return Path.Combine(Paths.GameRootPath, "Screenshots"); }
        }

        public string CaptureSupersampled(int scale, bool transparent)
        {
            try
            {
                if (cam == null) cam = FindMainCamera();
                if (cam == null)
                {
                    log.LogWarning("[Shot] no active camera");
                    return null;
                }

                scale = Mathf.Clamp(scale, 1, 4);
                int w = Mathf.Clamp(cam.pixelWidth * scale, 16, 8192);
                int h = Mathf.Clamp(cam.pixelHeight * scale, 16, 8192);

                CameraClearFlags oldFlags = cam.clearFlags;
                Color oldBg = cam.backgroundColor;
                RenderTexture oldTarget = cam.targetTexture;
                RenderTexture activeBefore = RenderTexture.active;

                RenderTexture rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
                rt.name = "HOZTweaker_Shot";
                rt.antiAliasing = 1;
                rt.filterMode = FilterMode.Bilinear;
                rt.Create();

                bool oldAllowHDR = cam.allowHDR;
                UniversalAdditionalCameraData camData = cam.GetComponent<UniversalAdditionalCameraData>();
                bool oldPost = camData != null && camData.renderPostProcessing;
                try
                {
                    if (transparent)
                    {
                        cam.clearFlags = CameraClearFlags.SolidColor;
                        cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
                        // URP 的后处理会把 alpha 写成 1，透明截图时临时关掉
                        if (camData != null) camData.renderPostProcessing = false;
                    }

                    cam.targetTexture = rt;
                    cam.Render();

                    RenderTexture.active = rt;
                    Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
                    tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                    tex.Apply();
                    if (transparent)
                    {
                        Color c0 = tex.GetPixel(2, 2);
                        Color cc = tex.GetPixel(w / 2, h / 2);
                        log.LogInfo(string.Format("[Shot] alpha probe corner.a={0:F3} center.a={1:F3}", c0.a, cc.a));
                    }

                    byte[] png = tex.EncodeToPNG();
                    UnityEngine.Object.Destroy(tex);

                    Directory.CreateDirectory(OutputDir);
                    string name = "DragonCreator_" + DateTime.Now.ToString("yyyyMMdd_HHmmss_fff")
                        + (transparent ? "_alpha" : "") + ".png";
                    string path = Path.Combine(OutputDir, name);
                    File.WriteAllBytes(path, png);
                    log.LogInfo(string.Format("[Shot] saved {0} ({1}x{2}, {3} bytes, scale={4}, transparent={5})",
                        path, w, h, png.Length, scale, transparent));
                    return path;
                }
                finally
                {
                    cam.targetTexture = oldTarget;
                    cam.clearFlags = oldFlags;
                    cam.backgroundColor = oldBg;
                    cam.allowHDR = oldAllowHDR;
                    if (camData != null) camData.renderPostProcessing = oldPost;
                    RenderTexture.active = activeBefore;
                    rt.Release();
                    UnityEngine.Object.Destroy(rt);
                }
            }
            catch (Exception e)
            {
                log.LogWarning("[Shot] supersampled capture failed: " + e);
                return null;
            }
        }

        public string CaptureScreenQuick()
        {
            try
            {
                Directory.CreateDirectory(OutputDir);
                string name = "DragonCreator_ui_" + DateTime.Now.ToString("yyyyMMdd_HHmmss_fff") + ".png";
                string path = Path.Combine(OutputDir, name);
                ScreenCapture.CaptureScreenshot(path);
                log.LogInfo("[Shot] ScreenCapture requested: " + path);
                return path;
            }
            catch (Exception e)
            {
                log.LogWarning("[Shot] ScreenCapture failed: " + e);
                return null;
            }
        }

        public string CameraInfo
        {
            get
            {
                Camera c = cam != null ? cam : FindMainCamera();
                if (c == null) return "(none)";
                UniversalAdditionalCameraData d = c.GetComponent<UniversalAdditionalCameraData>();
                return string.Format("{0} {1}x{2} fov={3} post={4} rt={5}",
                    c.name, c.pixelWidth, c.pixelHeight, c.fieldOfView,
                    d != null ? d.renderPostProcessing.ToString() : "n/a",
                    c.targetTexture != null ? c.targetTexture.name : "null");
            }
        }

        static Camera FindMainCamera()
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
    }
}
