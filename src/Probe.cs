using System;
using System.Text;
using BepInEx.Logging;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace HozDragonCreatorTweaker
{
    /// <summary>
    /// 运行时诊断：输出相机、URP、阴影与环境光状态。
    /// </summary>
    public static class Probe
    {
        public static void RunAll(ManualLogSource log, bool verbose)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("===== HOZ DragonCreator Tweaker probe =====");
            try
            {
                sb.AppendLine("[scene] active=" + SceneManager.GetActiveScene().name
                    + " loaded=" + SceneManager.sceneCount);
                sb.AppendLine("[screen] " + Screen.width + "x" + Screen.height
                    + " fullscreen=" + Screen.fullScreen + " dpi=" + Screen.dpi);
                sb.AppendLine("[quality] level=" + QualitySettings.GetQualityLevel()
                    + " shadows=" + QualitySettings.shadows
                    + " aa=" + QualitySettings.antiAliasing
                    + " pixelLights=" + QualitySettings.pixelLightCount
                    + " shadowDistance=" + QualitySettings.shadowDistance
                    + " colorSpace=" + QualitySettings.activeColorSpace);

                Camera[] cams = UnityEngine.Object.FindObjectsOfType<Camera>();
                sb.AppendLine("[cameras] count=" + cams.Length);
                for (int i = 0; i < cams.Length; i++)
                {
                    Camera c = cams[i];
                    if (c == null) continue;
                    sb.AppendLine(string.Format("  cam[{0}] '{1}' active={2} ortho={3} fov={4} depth={5} clear={6} mask={7} target={8} parent={9}",
                        i, c.name, c.isActiveAndEnabled, c.orthographic, c.fieldOfView, c.depth,
                        c.clearFlags, c.cullingMask,
                        c.targetTexture != null ? c.targetTexture.name : "null",
                        c.transform.parent != null ? c.transform.parent.name : "-"));
                }

                Light[] lights = UnityEngine.Object.FindObjectsOfType<Light>();
                sb.AppendLine("[lights] count=" + lights.Length);
                for (int i = 0; i < lights.Length; i++)
                {
                    Light l = lights[i];
                    if (l == null) continue;
                    sb.AppendLine(string.Format("  light[{0}] '{1}' active={2} type={3} color={4} intensity={5} shadows={6} parent={7}",
                        i, l.name, l.isActiveAndEnabled, l.type, l.color, l.intensity, l.shadows,
                        l.transform.parent != null ? l.transform.parent.name : "-"));
                }

                Material sky = RenderSettings.skybox;
                sb.AppendLine("[skybox] material=" + (sky != null ? sky.name : "null")
                    + " shader=" + (sky != null && sky.shader != null ? sky.shader.name : "null")
                    + " exposureProp=" + (sky != null && sky.HasProperty("_Exposure"))
                    + " texProp=" + (sky != null && sky.HasProperty("_Tex")));
                sb.AppendLine("[ambient] mode=" + RenderSettings.ambientMode
                    + " light=" + RenderSettings.ambientLight
                    + " intensity=" + RenderSettings.ambientIntensity
                    + " sun=" + (RenderSettings.sun != null ? RenderSettings.sun.name : "null"));
                sb.AppendLine("[fog] enabled=" + RenderSettings.fog);

                Canvas[] canvases = UnityEngine.Object.FindObjectsOfType<Canvas>();
                int overlay = 0, camSpace = 0, world = 0;
                for (int i = 0; i < canvases.Length; i++)
                {
                    if (canvases[i] == null) continue;
                    if (canvases[i].renderMode == RenderMode.ScreenSpaceOverlay) overlay++;
                    else if (canvases[i].renderMode == RenderMode.ScreenSpaceCamera) camSpace++;
                    else world++;
                }
                sb.AppendLine("[canvas] total=" + canvases.Length + " overlay=" + overlay + " camSpace=" + camSpace + " world=" + world);

                int smrCount = 0, smrReadable = 0, smrUnreadable = 0;
                SkinnedMeshRenderer[] smrs = UnityEngine.Object.FindObjectsOfType<SkinnedMeshRenderer>();
                SkinnedMeshRenderer bakeTarget = null;
                for (int i = 0; i < smrs.Length; i++)
                {
                    SkinnedMeshRenderer s = smrs[i];
                    if (s == null || s.sharedMesh == null) continue;
                    smrCount++;
                    if (s.sharedMesh.isReadable) smrReadable++;
                    else smrUnreadable++;
                    if (bakeTarget == null && s.enabled && s.gameObject.activeInHierarchy
                        && s.sharedMesh.vertexCount > 8)
                    {
                        bakeTarget = s;
                    }
                }
                sb.AppendLine("[skinned] total=" + smrCount + " readable=" + smrReadable + " unreadable=" + smrUnreadable);

                MeshFilter[] filters = UnityEngine.Object.FindObjectsOfType<MeshFilter>();
                int mfReadable = 0, mfUnreadable = 0;
                for (int i = 0; i < filters.Length; i++)
                {
                    Mesh m = filters[i] != null ? filters[i].sharedMesh : null;
                    if (m == null) continue;
                    if (m.isReadable) mfReadable++;
                    else mfUnreadable++;
                }
                sb.AppendLine("[meshfilter] readable=" + mfReadable + " unreadable=" + mfUnreadable
                    + " totalTextures=" + Resources.FindObjectsOfTypeAll(typeof(Texture2D)).Length);
                {
                    Texture2D[] allTex = Resources.FindObjectsOfTypeAll(typeof(Texture2D)) as Texture2D[];
                    System.Collections.Generic.Dictionary<string, int> sizes = new System.Collections.Generic.Dictionary<string, int>();
                    StringBuilder big = new StringBuilder();
                    for (int i = 0; i < allTex.Length; i++)
                    {
                        Texture2D t = allTex[i];
                        if (t == null) continue;
                        string key = t.width + "x" + t.height;
                        sizes[key] = (sizes.ContainsKey(key) ? sizes[key] : 0) + 1;
                        if (t.width >= 1000 && big.Length < 900)
                            big.Append(" ").Append(t.name).Append("(").Append(key).Append(")");
                    }
                    StringBuilder hist = new StringBuilder("[textures] sizes:");
                    foreach (System.Collections.Generic.KeyValuePair<string, int> kv in sizes)
                        hist.Append(" ").Append(kv.Key).Append("=").Append(kv.Value);
                    sb.AppendLine(hist.ToString());
                    if (big.Length > 0) sb.AppendLine("[textures] >=1024:" + big.ToString());
                }

                if (verbose)
                {
                    sb.AppendLine("[shadergraph-toon] materials on dragon parts:");
                    Renderer[] rs = UnityEngine.Object.FindObjectsOfType<Renderer>();
                    int shown = 0;
                    for (int i = 0; i < rs.Length && shown < 12; i++)
                    {
                        Renderer r = rs[i];
                        if (r == null || r.sharedMaterial == null) continue;
                        string sn = r.sharedMaterial.shader != null ? r.sharedMaterial.shader.name : "?";
                        sb.AppendLine("  " + r.name + " -> " + r.sharedMaterial.name + " / " + sn);
                        shown++;
                    }
                }

                sb.AppendLine("[shader-find]");
                string[] findNames = new string[]
                {
                    "Universal Render Pipeline/Lit",
                    "Universal Render Pipeline/Unlit",
                    "Skybox/Cubemap",
                    "Skybox/Panoramic",
                    "Unlit/Color",
                    "Sprites/Default",
                    "Hidden/Internal-Colored",
                    "Standard",
                };
                for (int i = 0; i < findNames.Length; i++)
                {
                    Shader sh = Shader.Find(findNames[i]);
                    sb.AppendLine("  " + findNames[i] + " => " + (sh != null ? "FOUND" : "null"));
                }

                sb.AppendLine("[bakemesh]");
                if (bakeTarget != null)
                {
                    sb.AppendLine("  target='" + bakeTarget.name + "' mesh='" + bakeTarget.sharedMesh.name
                        + "' readable=" + bakeTarget.sharedMesh.isReadable
                        + " verts=" + bakeTarget.sharedMesh.vertexCount
                        + " bones=" + (bakeTarget.bones != null ? bakeTarget.bones.Length : 0));
                    try
                    {
                        Mesh baked = new Mesh();
                        baked.name = "probe_baked";
                        bakeTarget.BakeMesh(baked);
                        Vector3[] verts = baked.vertices;
                        Vector3[] normals = baked.normals;
                        Vector2[] uvs = baked.uv;
                        int[] tris = baked.triangles;
                        sb.AppendLine("  BAKE OK verts=" + verts.Length + " normals=" + (normals != null ? normals.Length : 0)
                            + " uvs=" + (uvs != null ? uvs.Length : 0) + " tris=" + (tris != null ? tris.Length : 0));
                        if (verts.Length > 0) sb.AppendLine("  v0=" + verts[0]);
                    }
                    catch (Exception e)
                    {
                        sb.AppendLine("  BAKE FAILED: " + e.GetType().Name + ": " + e.Message);
                    }
                }
                else
                {
                    sb.AppendLine("  no active skinned mesh renderer to test");
                }

                sb.AppendLine("===== end probe =====");
            }
            catch (Exception e)
            {
                sb.AppendLine("[probe] fatal: " + e);
            }

            string text = sb.ToString();
            log.LogInfo(text);
            if (log != null) Debug.Log(text);
        }
    }
}
