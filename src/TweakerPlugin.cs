using System;
using System.Collections;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using BepInEx;
using BepInEx.Logging;
using UnityEngine;
using HarmonyLib;

namespace HozDragonCreatorTweaker
{
    [BepInPlugin(Guid, "HOZ DragonCreator Tweaker", Version)]
    public class TweakerPlugin : BaseUnityPlugin
    {
        public const string Guid = "hoz.dragoncreator.tweaker";
        public const string Version = "1.0.0";

        internal static ManualLogSource Log;
        internal static TweakerConfig Cfg;

        TweakerConfig config;
        SkyboxManager sky;
        LightingManager light;
        ScreenshotManager shot;
        ViewManager view;
        Harmony harmony;
        bool initialized;
        bool wantFileDialog;
        bool guiErrorLogged;
        readonly InputBlocker blocker = new InputBlocker();
        string lastVisualSig;
        Rect windowRect = new Rect(12f, 12f, 456f, 700f);
        Vector2 scroll;
        Font cjkFont;
        bool cjkOk;
        int lastScreenW;
        int lastScreenH;

        void Awake()
        {
            Log = Logger;
            Log.LogInfo("[Tweaker] awake, version " + Version);
            try
            {
                config = TweakerConfig.Load();
            }
            catch (Exception e)
            {
                Log.LogWarning("[Tweaker] config load exception: " + e.Message);
                config = new TweakerConfig();
            }
            Cfg = config;
            L10n.Load(Log, config.Language);
            sky = new SkyboxManager(Log);
            light = new LightingManager(Log);
            shot = new ScreenshotManager(Log);
            view = new ViewManager(Log);
            harmony = new Harmony(Guid + ".view");
            ViewManager.TryPatch(harmony, Log);
            StartCoroutine(Boot());
        }

        IEnumerator Boot()
        {
            float t0 = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - t0 < 30f)
            {
                if (Camera.allCameras.Length > 0 && RenderSettings.skybox != null) break;
                yield return null;
            }
            yield return null;
            yield return null;
            yield return null;

            try
            {
                sky.Capture();
                light.Capture();
                shot.Capture();
                view.Capture();
                // 诊断探针会创建相机/遮罩/RT，只在显式开启时跑，避免每次启动卡顿
                if (config.VerboseProbe) Probe.RunAll(Log, true);
                SeedMinimalDefaults();
                initialized = true;
                lastVisualSig = VisualSignature();
                ApplyAll();
                Log.LogInfo("[Tweaker] initialized in " + (Time.realtimeSinceStartup - t0).ToString("0.00") + "s. " + light.Describe());
            }
            catch (Exception e)
            {
                Log.LogWarning("[Tweaker] init failed: " + e);
            }

        }

        // 首次运行：用捕获到的游戏原值填充视觉参数。
        void SeedMinimalDefaults()
        {
            if (config.ConfigVersion >= 3) return;
            try
            {
                if (light != null && light.Captured)
                {
                    if (light.HasSun)
                    {
                        config.LightIntensity = light.OriginalLightIntensity;
                        Color lc = light.OriginalLightColor;
                        config.LightR = lc.r;
                        config.LightG = lc.g;
                        config.LightB = lc.b;
                        Vector3 le = light.OriginalLightEuler;
                        config.LightPitch = le.x;
                        config.LightYaw = le.y;
                    }
                    // 原版：全局阴影档位 + 主光自身投影分别记录，两个按钮各自回到原版
                    config.GlobalShadowMode = light.OriginalShadowQuality == UnityEngine.ShadowQuality.Disable ? 0
                        : light.OriginalShadowQuality == UnityEngine.ShadowQuality.HardOnly ? 1 : 2;
                    if (light.OriginalShadowDistance > 0f) config.ShadowDistance = light.OriginalShadowDistance;
                }
                config.AmbientMode = LightingManager.AmbientOriginal;
                config.AmbientScale = 1f;
                config.ShadowStrength = 1f;
                config.PostEnabled = false;
                config.TonemapMode = 0;
                config.BackgroundMode = 0;
                config.ConfigVersion = 3;
                config.Save();
                Log.LogInfo("[Tweaker] seeded minimal-change defaults from captured scene (v3)");
            }
            catch (Exception e)
            {
                Log.LogWarning("[Tweaker] seed defaults failed: " + e.Message);
            }
        }

        void Update()
        {
            if (config == null) return;
            try
            {
                if (Input.GetKeyDown(KeyCode.F1))
                {
                    config.PanelVisible = !config.PanelVisible;
                }
                if (Input.GetKeyDown(KeyCode.F2) && initialized)
                {
                    shot.CaptureSupersampled(config.ScreenshotScale, config.ScreenshotTransparent);
                }
                if (Input.GetKeyDown(KeyCode.F3) && initialized)
                {
                    shot.CaptureScreenQuick();
                }

                if (wantFileDialog)
                {
                    wantFileDialog = false;
                    string picked = NativeFileDialog.PickImage();
                    if (!string.IsNullOrEmpty(picked))
                    {
                        config.SkyboxPath = picked;
                        config.BackgroundMode = 2;
                        sky.ForceReload();
                        Log.LogInfo("[Tweaker] skybox picked: " + picked);
                    }
                }

                UpdateInputFocus();
                // 仅在参数变化时应用，避免每帧写渲染状态。
                if (initialized)
                {
                    string sig = VisualSignature();
                    if (sig != lastVisualSig)
                    {
                        lastVisualSig = sig;
                        ApplyAll();
                    }
                }
            }
            catch (Exception e)
            {
                if (!guiErrorLogged)
                {
                    guiErrorLogged = true;
                    Log.LogWarning("[Tweaker] update error: " + e);
                }
            }
        }

        void UpdateInputFocus()
        {
            // 拦截层由 InputBlocker 负责，这里只在面板隐藏时收起。
            if (config == null || !config.PanelVisible) blocker.SetRect(default(Rect), false);
        }

        void OnApplicationQuit()
        {
            try
            {
                if (config != null) config.Save();
            }
            catch (Exception)
            {
            }
        }

        void OnDestroy()
        {
            blocker.Dispose();
        }

        // 把会影响渲染状态的配置拼成一个签名，用于判断是否需要重新应用
        string VisualSignature()
        {
            if (config == null) return "";
            return string.Join("|", new string[] {
                config.BackgroundMode.ToString(),
                config.BgR.ToString("R"), config.BgG.ToString("R"), config.BgB.ToString("R"),
                config.SkyboxExposure.ToString("R"), config.SkyboxRotation.ToString("R"),
                config.LightMode.ToString(),
                config.GlobalShadowMode.ToString(),
                config.ShadowStrength.ToString("R"), config.ShadowDistance.ToString("R"),
                config.LightIntensity.ToString("R"),
                config.LightR.ToString("R"), config.LightG.ToString("R"), config.LightB.ToString("R"),
                config.LightYaw.ToString("R"), config.LightPitch.ToString("R"),
                config.AmbientMode.ToString(), config.AmbientScale.ToString("R"),
                config.AmbientR.ToString("R"), config.AmbientG.ToString("R"), config.AmbientB.ToString("R"),
                config.PostEnabled ? "1" : "0",
                config.TonemapMode.ToString(), config.PostExposure.ToString("R"),
                config.BloomIntensity.ToString("R"), config.BloomThreshold.ToString("R"),
                config.Contrast.ToString("R"), config.Saturation.ToString("R"),
                config.VignetteIntensity.ToString("R"),
                config.HideBase ? "1" : "0",
                config.SkyboxPath ?? ""
            });
        }

        void ApplyAll()
        {
            if (sky != null) sky.Apply(config);
            if (light != null) light.Apply(config);
            if (view != null) view.Apply(config);
        }

        void OnGUI()
        {
            if (config == null) return;
            if (!config.PanelVisible)
            {
                blocker.SetRect(default(Rect), false);
                return;
            }
            try
            {
                EnsureFont();
                if (Screen.width != lastScreenW || Screen.height != lastScreenH)
                {
                    lastScreenW = Screen.width;
                    lastScreenH = Screen.height;
                    windowRect.x = Mathf.Clamp(windowRect.x, 0f, Mathf.Max(0f, Screen.width - 120f));
                    windowRect.y = Mathf.Clamp(windowRect.y, 0f, Mathf.Max(0f, Screen.height - 60f));
                    windowRect.width = Mathf.Clamp(Screen.width - 24f, 320f, 496f);
                    windowRect.height = Mathf.Clamp(Screen.height - 24f, 240f, 720f);
                }

                if (!blocker.Ready) blocker.Ensure();
                blocker.SetRect(windowRect, true);
                windowRect = GUI.Window(0x44524354, windowRect, DrawWindow, T("ui.title") + "  " + Version);
            }
            catch (Exception e)
            {
                if (!guiErrorLogged)
                {
                    guiErrorLogged = true;
                    Log.LogWarning("[Tweaker] OnGUI error: " + e);
                }
            }
        }

        void EnsureFont()
        {
            if (cjkFont != null) return;
            try
            {
                cjkFont = Font.CreateDynamicFontFromOSFont(
                    new string[] { "Microsoft YaHei UI", "Microsoft YaHei", "SimHei", "Segoe UI", "Arial" }, 14);
                if (cjkFont != null)
                {
                    cjkOk = cjkFont.HasCharacter('中');
                    GUI.skin.font = cjkFont;
                    // 默认 IMGUI 配色，只调整字号/行距，避免文字贴在一起
                    GUI.skin.label.font = cjkFont;
                    GUI.skin.label.fontSize = 14;
                    GUI.skin.label.padding = new RectOffset(0, 0, 4, 4);
                    GUI.skin.label.margin = new RectOffset(2, 2, 2, 2);
                    GUI.skin.button.font = cjkFont;
                    GUI.skin.button.fontSize = 14;
                    GUI.skin.button.padding = new RectOffset(8, 8, 6, 6);
                    GUI.skin.button.margin = new RectOffset(2, 2, 3, 3);
                    GUI.skin.toggle.font = cjkFont;
                    GUI.skin.toggle.fontSize = 14;
                    GUI.skin.toggle.margin = new RectOffset(2, 2, 5, 5);
                    GUI.skin.box.margin = new RectOffset(2, 2, 4, 4);
                    GUI.skin.window.font = cjkFont;
                    GUI.skin.window.fontSize = 15;
                    GUI.skin.horizontalSlider.margin = new RectOffset(2, 2, 6, 6);
                    Log.LogInfo("[Tweaker] UI font='" + cjkFont.name + "' cjk=" + cjkOk);
                }
            }
            catch (Exception e)
            {
                Log.LogWarning("[Tweaker] font creation failed: " + e.Message);
            }
        }

        void DrawWindow(int id)
        {
            GUI.Box(new Rect(2f, 18f, windowRect.width - 4f, windowRect.height - 20f), GUIContent.none);
            // 窗口内边距 + 竖直滚动条都要扣掉，否则内容宽一点就会冒出横向滚动条
            float contentW = Mathf.Max(200f, windowRect.width - 56f);
            float contentH = Mathf.Max(120f, windowRect.height - 58f);
            contentWidth = contentW;
            scroll = GUILayout.BeginScrollView(scroll, GUILayout.ExpandWidth(true), GUILayout.Height(contentH));

            DrawLanguageSwitch();
            Label(T("hint.hotkeys"));
            if (!initialized)
            {
                Label(T("hint.waiting"));
                GUILayout.EndScrollView();
                GUI.DragWindow(new Rect(0f, 0f, 10000f, 24f));
                return;
            }

            Section(T("sec.bg"));
            int bg = GUILayout.Toolbar(config.BackgroundMode, new string[] {
                T("bg.mode.0"), T("bg.mode.1"), T("bg.mode.2") }, ButtonStyle);
            if (bg != config.BackgroundMode)
            {
                config.BackgroundMode = bg;
                if (bg == 2) sky.ForceReload();
            }
            if (config.BackgroundMode == 1)
            {
                config.BgR = Slider(T("bg.r"), config.BgR, 0f, 1f);
                config.BgG = Slider(T("bg.g"), config.BgG, 0f, 1f);
                config.BgB = Slider(T("bg.b"), config.BgB, 0f, 1f);
                Label(T("bg.current") + ColorUtility.ToHtmlStringRGB(new Color(config.BgR, config.BgG, config.BgB)));
            }
            else if (config.BackgroundMode == 2)
            {
                GUILayout.BeginHorizontal();
                config.SkyboxPath = GUILayout.TextField(config.SkyboxPath ?? "", GUILayout.ExpandWidth(true));
                if (Button(T("bg.pick"), GUILayout.Width(96f))) wantFileDialog = true;
                GUILayout.EndHorizontal();
                if (Button(T("bg.reload"))) sky.ForceReload();
                config.SkyboxRotation = Slider(T("bg.rotation"), config.SkyboxRotation, -180f, 180f);
                LabelWrap("  " + (string.IsNullOrEmpty(sky.ImageInfo) ? T("bg.notLoaded") : sky.ImageInfo));
            }
            if (config.BackgroundMode != 0)
            {
                if (sky.HasExposure) config.SkyboxExposure = Slider(T("bg.exposure"), config.SkyboxExposure, 0f, 3f);
                Label(T("bg.origSkybox") + sky.OriginalSkyboxName);
            }

            Section(T("sec.light"));
            config.LightMode = GUILayout.Toolbar(config.LightMode, new string[] {
                T("light.mode.0"), T("light.mode.1") }, ButtonStyle);
            if (config.LightMode == 0)
            {
                Label(T("light.hint.0"));
            }
            else
            {
                config.GlobalShadowMode = GUILayout.Toolbar(config.GlobalShadowMode, new string[] {
                    T("light.shadow.0"), T("light.shadow.1"), T("light.shadow.2") }, ButtonStyle);
                if (config.GlobalShadowMode != 0)
                {
                    config.ShadowStrength = Slider(T("light.strength"), config.ShadowStrength, 0f, 1f);
                    config.ShadowDistance = Slider(T("light.distance"), config.ShadowDistance, 1f, 150f);
                }
                config.LightIntensity = Slider(T("light.intensity"), config.LightIntensity, 0f, 3f);
                config.LightYaw = Slider(T("light.yaw"), config.LightYaw, -180f, 180f);
                config.LightPitch = Slider(T("light.pitch"), config.LightPitch, 0f, 90f);
                config.LightR = Slider(T("light.r"), config.LightR, 0f, 1f);
                config.LightG = Slider(T("light.g"), config.LightG, 0f, 1f);
                config.LightB = Slider(T("light.b"), config.LightB, 0f, 1f);

                config.AmbientMode = GUILayout.Toolbar(config.AmbientMode, new string[] {
                    T("amb.mode.0"), T("amb.mode.1"), T("amb.mode.2") }, ButtonStyle);
                config.AmbientScale = Slider(T("amb.scale"), config.AmbientScale, 0f, 2.5f);
                if (config.AmbientMode == LightingManager.AmbientFlat)
                {
                    config.AmbientR = Slider(T("amb.r"), config.AmbientR, 0f, 1f);
                    config.AmbientG = Slider(T("amb.g"), config.AmbientG, 0f, 1f);
                    config.AmbientB = Slider(T("amb.b"), config.AmbientB, 0f, 1f);
                }
            }

            Section(T("sec.post"));
            config.PostEnabled = GUILayout.Toggle(config.PostEnabled, T("post.enable"));
            if (config.PostEnabled)
            {
                config.TonemapMode = GUILayout.Toolbar(config.TonemapMode, new string[] {
                    T("post.tonemap.0"), T("post.tonemap.1"), T("post.tonemap.2") }, ButtonStyle);
                config.PostExposure = Slider(T("post.exposure"), config.PostExposure, -2f, 2f);
                config.BloomIntensity = Slider(T("post.bloom"), config.BloomIntensity, 0f, 2f);
                config.BloomThreshold = Slider(T("post.threshold"), config.BloomThreshold, 0f, 3f);
                config.Contrast = Slider(T("post.contrast"), config.Contrast, -100f, 100f);
                config.Saturation = Slider(T("post.saturation"), config.Saturation, -100f, 100f);
                config.VignetteIntensity = Slider(T("post.vignette"), config.VignetteIntensity, 0f, 1f);
            }

            Section(T("sec.view"));
            config.HideBase = GUILayout.Toggle(config.HideBase, T("view.hidebase"));
            config.UnlockPitch = GUILayout.Toggle(config.UnlockPitch, T("view.unlockpitch"));
            GUILayout.BeginHorizontal();
            if (Button(T("view.bottom"))) view.SetPitch(ViewManager.PitchLimitMin);
            if (Button(T("view.reset"))) view.SetPitch(10f);
            GUILayout.EndHorizontal();
            Label(T("view.base")
                + (view.BaseFound ? T("view.hidden") + view.HiddenCount + T("view.hiddenUnit") : T("view.notFound"))
                + T("view.pitch") + view.GetPitch().ToString("F0") + T("view.degree"));

            Section(T("sec.shot"));
            Label(T("shot.scale"));
            config.ScreenshotScale = Mathf.RoundToInt(GUILayout.HorizontalSlider(config.ScreenshotScale, 1f, 4f));
            Label("  " + config.ScreenshotScale + "x  ·  " + T("shot.size")
                + (Screen.width * config.ScreenshotScale) + " × " + (Screen.height * config.ScreenshotScale));
            config.ScreenshotTransparent = GUILayout.Toggle(config.ScreenshotTransparent, T("shot.transparent"));
            GUILayout.BeginHorizontal();
            if (Button(T("shot.f2"))) shot.CaptureSupersampled(config.ScreenshotScale, config.ScreenshotTransparent);
            if (Button(T("shot.f3"))) shot.CaptureScreenQuick();
            if (Button(T("shot.dir"))) Application.OpenURL(new System.Uri(ScreenshotManager.OutputDir).AbsoluteUri);
            GUILayout.EndHorizontal();

            Section(T("sec.debug"));
            GUILayout.BeginHorizontal();
            if (Button(T("dbg.save")))
            {
                config.Save();
                Log.LogInfo("[Tweaker] config saved");
            }
            if (Button(T("dbg.reload")))
            {
                config = TweakerConfig.Load();
                Cfg = config;
                L10n.Load(Log, config.Language);
                sky.ForceReload();
                lastVisualSig = null;
            }
            if (Button(T("dbg.reset")))
            {
                config = new TweakerConfig();
                Cfg = config;
                sky.ForceReload();
                lastVisualSig = null;
            }
            if (Button(T("dbg.probe"))) Probe.RunAll(Log, true);
            GUILayout.EndHorizontal();

            LabelWrap("  " + T("dbg.status") + shot.CameraInfo);
            LabelWrap("  " + light.Describe());

            GUILayout.EndScrollView();
            GUI.DragWindow(new Rect(0f, 0f, 10000f, 24f));
        }

        void DrawLanguageSwitch()
        {
            string[] langs = L10n.AvailableLanguages();
            if (langs.Length < 2) return;

            int cur = System.Array.IndexOf(langs, config.Language);
            if (cur < 0) cur = 0;
            int pick = GUILayout.Toolbar(cur, langs, ButtonStyle);
            if (pick != cur)
            {
                config.Language = langs[pick];
                L10n.Load(Log, config.Language);
            }
            GUILayout.Space(2f);
        }

        static string T(string key)
        {
            return L10n.T(key);
        }

        // 中文字形比内置字体行高更高，IMGUI 会裁掉下半截；统一给足行高。
        // 默认 label 的 rect 高度按拉丁字形行高算，中文字形更高会被裁掉下半截；
        // 只放开裁切，不改字号与布局尺寸。
        static GUIStyle labelStyle;
        static GUIStyle buttonStyle;
        static float contentWidth = 400f;

        static GUIStyle LabelStyle
        {
            get
            {
                if (labelStyle == null)
                {
                    labelStyle = new GUIStyle(GUI.skin.label);
                    labelStyle.clipping = TextClipping.Overflow;
                    labelStyle.wordWrap = true;
                    labelStyle.alignment = TextAnchor.MiddleLeft;
                }
                return labelStyle;
            }
        }

        static GUIStyle ButtonStyle
        {
            get
            {
                if (buttonStyle == null)
                {
                    buttonStyle = new GUIStyle(GUI.skin.button);
                    buttonStyle.clipping = TextClipping.Overflow;
                }
                return buttonStyle;
            }
        }

        static void Label(string text)
        {
            GUILayout.Label(text, LabelStyle, GUILayout.Width(contentWidth));
        }

        static void LabelWrap(string text)
        {
            GUILayout.Label(text, LabelStyle, GUILayout.Width(contentWidth));
        }

        static void Label(string text, float width)
        {
            GUILayout.Label(text, LabelStyle, GUILayout.Width(width));
        }

        static bool Button(string text, params GUILayoutOption[] options)
        {
            return options == null || options.Length == 0
                ? GUILayout.Button(text, ButtonStyle)
                : GUILayout.Button(text, ButtonStyle, options);
        }

        void Section(string title)
        {
            GUILayout.Space(8f);
            GUILayout.Label("—— " + title + " ——", LabelStyle, GUILayout.Width(contentWidth));
        }

        float Slider(string label, float value, float min, float max)
        {
            Label(label + ": " + value.ToString("F2"));
            return GUILayout.HorizontalSlider(value, min, max);
        }
    }

    /// <summary>Win32 选择图片文件的模态对话框（不引额外依赖）。</summary>
    internal static class NativeFileDialog
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct OpenFileName
        {
            public int structSize;
            public IntPtr dlgOwner;
            public IntPtr instance;
            public string filter;
            public string customFilter;
            public int maxCustFilter;
            public int filterIndex;
            public IntPtr file;
            public int maxFile;
            public string fileTitle;
            public int maxFileTitle;
            public string initialDir;
            public string title;
            public int flags;
            public short fileOffset;
            public short fileExtension;
            public string defExt;
            public IntPtr custData;
            public IntPtr hook;
            public string templateName;
            public IntPtr reservedPtr;
            public int reservedInt;
            public int flagsEx;
        }

        [DllImport("comdlg32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern bool GetOpenFileName(ref OpenFileName ofn);

        [DllImport("user32.dll")]
        static extern IntPtr GetActiveWindow();

        public static string PickImage()
        {
            try
            {
                const int OFN_FILEMUSTEXIST = 0x00001000;
                const int OFN_PATHMUSTEXIST = 0x00000800;
                const int OFN_NOCHANGEDIR = 0x00000008;
                const int OFN_EXPLORER = 0x00080000;
                int bufferChars = 1024;

                OpenFileName ofn = new OpenFileName();
                ofn.structSize = Marshal.SizeOf(typeof(OpenFileName));
                ofn.dlgOwner = GetActiveWindow();
                ofn.filter = L10n.T("file.images") + "\0*.png;*.jpg;*.jpeg;*.tga;*.exr\0" + L10n.T("file.all") + "\0*.*\0\0";
                ofn.file = Marshal.AllocHGlobal(bufferChars * 2);
                ofn.maxFile = bufferChars;
                ofn.title = L10n.T("shot.pickTitle");
                ofn.flags = OFN_FILEMUSTEXIST | OFN_PATHMUSTEXIST | OFN_NOCHANGEDIR | OFN_EXPLORER;
                try
                {
                    for (int i = 0; i < bufferChars * 2; i++) Marshal.WriteByte(ofn.file, i, 0);
                    bool ok = GetOpenFileName(ref ofn);
                    if (!ok) return null;
                    string path = Marshal.PtrToStringUni(ofn.file);
                    return path;
                }
                finally
                {
                    Marshal.FreeHGlobal(ofn.file);
                }
            }
            catch (Exception)
            {
                return null;
            }
        }
    }
}
