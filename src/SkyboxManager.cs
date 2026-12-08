using System;
using System.IO;
using BepInEx.Logging;
using UnityEngine;

namespace HozDragonCreatorTweaker
{
    /// <summary>
    /// RenderSettings.skybox：原版 / 纯色 / 等距柱状全景图。
    /// </summary>
    public class SkyboxManager
    {
        readonly ManualLogSource log;
        Material baseMat;
        Material customMat;
        Cubemap solidCube;
        Cubemap imageCube;
        Color appliedSolid = new Color(-1f, -1f, -1f, -1f);
        string appliedPath = "";
        float appliedRotation = float.NaN;
        float pendingRotation;
        float rotationDue = -1f;
        bool warnedMissingImage;
        bool hasExposure;

        public bool Ready { get { return baseMat != null && customMat != null; } }
        public bool HasExposure { get { return hasExposure; } }
        public string ImageInfo { get; private set; }
        public string OriginalSkyboxName { get { return baseMat != null ? baseMat.name : "(none)"; } }

        public SkyboxManager(ManualLogSource logger)
        {
            log = logger;
            ImageInfo = "";
        }

        public void Capture()
        {
            try
            {
                baseMat = RenderSettings.skybox;
                if (baseMat == null)
                {
                    log.LogWarning("[Sky] RenderSettings.skybox is null, skybox features disabled");
                    return;
                }
                customMat = new Material(baseMat);
                customMat.name = "HOZTweaker_Skybox";
                customMat.hideFlags = HideFlags.DontSave;
                hasExposure = customMat.HasProperty("_Exposure");
                Texture tex = customMat.GetTexture("_Tex");
                log.LogInfo(string.Format(
                    "[Sky] base='{0}' shader='{1}' tex='{2}' exposure={3} rotationProp={4}",
                    baseMat.name, baseMat.shader != null ? baseMat.shader.name : "?",
                    tex != null ? tex.name : "null", hasExposure, customMat.HasProperty("_Rotation")));
            }
            catch (Exception e)
            {
                log.LogWarning("[Sky] capture failed: " + e);
            }
        }

        public void Apply(TweakerConfig c)
        {
            if (!Ready) return;
            try
            {
                if (c.BackgroundMode == 0)
                {
                    if (RenderSettings.skybox != baseMat) RenderSettings.skybox = baseMat;
                    return;
                }

                if (c.BackgroundMode == 1)
                {
                    EnsureSolid(new Color(c.BgR, c.BgG, c.BgB, 1f));
                    customMat.SetTexture("_Tex", solidCube);
                    if (hasExposure) customMat.SetFloat("_Exposure", c.SkyboxExposure);
                    if (RenderSettings.skybox != customMat) RenderSettings.skybox = customMat;
                    return;
                }

                // 图片天空盒
                string p = c.SkyboxPath;
                if (string.IsNullOrEmpty(p) || !File.Exists(p))
                {
                    if (!warnedMissingImage)
                    {
                        warnedMissingImage = true;
                        log.LogWarning("[Sky] image path invalid: '" + p + "'");
                    }
                    return;
                }
                warnedMissingImage = false;

                if (!string.Equals(p, appliedPath, StringComparison.OrdinalIgnoreCase))
                {
                    RebuildImage(p, c.SkyboxRotation);
                }
                else if (!Mathf.Approximately(c.SkyboxRotation, appliedRotation))
                {
                    // 动画/拖动时做 0.25s 防抖重建（旋转烘焙进 cubemap，最稳）
                    pendingRotation = c.SkyboxRotation;
                    if (rotationDue < 0f) rotationDue = Time.realtimeSinceStartup + 0.25f;
                    if (Time.realtimeSinceStartup >= rotationDue)
                    {
                        RebuildImage(p, pendingRotation);
                    }
                }

                if (imageCube != null)
                {
                    customMat.SetTexture("_Tex", imageCube);
                    if (hasExposure) customMat.SetFloat("_Exposure", c.SkyboxExposure);
                    if (RenderSettings.skybox != customMat) RenderSettings.skybox = customMat;
                }
            }
            catch (Exception e)
            {
                log.LogWarning("[Sky] apply failed: " + e);
            }
        }

        public void ForceReload()
        {
            appliedPath = "";
        }

        void EnsureSolid(Color col)
        {
            if (solidCube != null && appliedSolid == col) return;
            if (solidCube != null)
            {
                UnityEngine.Object.Destroy(solidCube);
                solidCube = null;
            }
            solidCube = new Cubemap(1, TextureFormat.RGBA32, false);
            solidCube.name = "HOZTweaker_SolidSky";
            for (int f = 0; f < 6; f++) solidCube.SetPixel((CubemapFace)f, 0, 0, col);
            solidCube.Apply(false, false);
            appliedSolid = col;
            log.LogInfo("[Sky] solid color " + ColorUtility.ToHtmlStringRGB(col));
        }

        void RebuildImage(string path, float rotationDeg)
        {
            try
            {
                byte[] bytes = File.ReadAllBytes(path);
                Texture2D src = new Texture2D(2, 2, TextureFormat.RGBA32, false, false);
                if (!src.LoadImage(bytes))
                {
                    log.LogWarning("[Sky] LoadImage failed for " + path);
                    UnityEngine.Object.Destroy(src);
                    return;
                }
                log.LogInfo(string.Format("[Sky] equirect loaded {0} ({1}x{2})", Path.GetFileName(path), src.width, src.height));

                Cubemap cube = EquirectToCubemap(src, 1024, rotationDeg);
                UnityEngine.Object.Destroy(src);

                if (imageCube != null) UnityEngine.Object.Destroy(imageCube);
                imageCube = cube;
                appliedPath = path;
                appliedRotation = rotationDeg;
                rotationDue = -1f;
                ImageInfo = Path.GetFileName(path);
                log.LogInfo("[Sky] cubemap rebuilt (" + rotationDeg.ToString("F1") + " deg)");
            }
            catch (Exception e)
            {
                log.LogWarning("[Sky] image rebuild failed: " + e);
            }
        }

        static void FaceBasis(int face, out Vector3 fwd, out Vector3 right, out Vector3 up)
        {
            switch (face)
            {
                case 0: fwd = new Vector3(1, 0, 0); right = new Vector3(0, 0, -1); up = new Vector3(0, 1, 0); break; // +X
                case 1: fwd = new Vector3(-1, 0, 0); right = new Vector3(0, 0, 1); up = new Vector3(0, 1, 0); break; // -X
                case 2: fwd = new Vector3(0, 1, 0); right = new Vector3(1, 0, 0); up = new Vector3(0, 0, 1); break; // +Y
                case 3: fwd = new Vector3(0, -1, 0); right = new Vector3(1, 0, 0); up = new Vector3(0, 0, -1); break; // -Y
                case 4: fwd = new Vector3(0, 0, 1); right = new Vector3(1, 0, 0); up = new Vector3(0, 1, 0); break; // +Z
                default: fwd = new Vector3(0, 0, -1); right = new Vector3(-1, 0, 0); up = new Vector3(0, 1, 0); break; // -Z
            }
        }

        static Cubemap EquirectToCubemap(Texture2D src, int size, float rotationDeg)
        {
            Color32[] pixels = src.GetPixels32();
            int sw = src.width;
            int sh = src.height;
            Cubemap cube = new Cubemap(size, TextureFormat.RGBA32, false);
            cube.name = "HOZTweaker_EquirectCube";
            cube.wrapMode = TextureWrapMode.Clamp;
            cube.filterMode = FilterMode.Bilinear;
            float rot = rotationDeg * Mathf.Deg2Rad;
            Color[] facePx = new Color[size * size];

            for (int face = 0; face < 6; face++)
            {
                Vector3 fwd, right, up;
                FaceBasis(face, out fwd, out right, out up);
                for (int y = 0; y < size; y++)
                {
                    float v = ((y + 0.5f) / size) * 2f - 1f;
                    for (int x = 0; x < size; x++)
                    {
                        float u = ((x + 0.5f) / size) * 2f - 1f;
                        Vector3 d = fwd + right * u + up * v;
                        d.Normalize();
                        float lon = Mathf.Atan2(d.x, d.z) + rot;
                        float lat = Mathf.Asin(Mathf.Clamp(d.y, -1f, 1f));
                        float su = lon / (2f * Mathf.PI) + 0.5f;
                        su -= Mathf.Floor(su);
                        float sv = lat / Mathf.PI + 0.5f;
                        facePx[y * size + x] = SampleBilinear(pixels, sw, sh, su, sv);
                    }
                }
                cube.SetPixels(facePx, (CubemapFace)face, 0);
            }
            cube.Apply(false, false);
            return cube;
        }

        static Color SampleBilinear(Color32[] src, int w, int h, float u, float v)
        {
            float x = u * w - 0.5f;
            float y = v * h - 0.5f;
            int x0 = Mathf.FloorToInt(x);
            int y0 = Mathf.FloorToInt(y);
            float fx = x - x0;
            float fy = y - y0;
            int x1 = x0 + 1;
            int y1 = y0 + 1;
            x0 = ((x0 % w) + w) % w;
            x1 = ((x1 % w) + w) % w;
            y0 = Mathf.Clamp(y0, 0, h - 1);
            y1 = Mathf.Clamp(y1, 0, h - 1);

            Color32 c00 = src[y0 * w + x0];
            Color32 c10 = src[y0 * w + x1];
            Color32 c01 = src[y1 * w + x0];
            Color32 c11 = src[y1 * w + x1];

            float r0 = c00.r * (1f - fx) + c10.r * fx;
            float r1 = c01.r * (1f - fx) + c11.r * fx;
            float g0 = c00.g * (1f - fx) + c10.g * fx;
            float g1 = c01.g * (1f - fx) + c11.g * fx;
            float b0 = c00.b * (1f - fx) + c10.b * fx;
            float b1 = c01.b * (1f - fx) + c11.b * fx;

            return new Color(
                Mathf.Clamp01((r0 * (1f - fy) + r1 * fy) / 255f),
                Mathf.Clamp01((g0 * (1f - fy) + g1 * fy) / 255f),
                Mathf.Clamp01((b0 * (1f - fy) + b1 * fy) / 255f),
                1f);
        }
    }
}
