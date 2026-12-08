using UnityEngine;
using UnityEngine.UI;

namespace HozDragonCreatorTweaker
{
    /// <summary>
    /// 面板区域的 uGUI 射线拦截层：透明 Image 覆盖面板矩形，排在游戏 UI 之上。
    /// </summary>
    public class InputBlocker
    {
        GameObject root;
        RectTransform rect;
        Image image;
        bool ready;

        public bool Ready { get { return ready; } }

        public void Ensure()
        {
            if (ready) return;
            try
            {
                root = new GameObject("HOZTweaker_InputBlocker");
                root.hideFlags = HideFlags.HideAndDontSave;
                root.layer = 5; // UI

                Canvas canvas = root.AddComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = 32000; // 高于游戏内所有 UI Canvas

                CanvasScaler scaler = root.AddComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
                scaler.scaleFactor = 1f;

                root.AddComponent<GraphicRaycaster>();

                GameObject child = new GameObject("panel");
                child.layer = 5;
                child.transform.SetParent(root.transform, false);
                rect = child.AddComponent<RectTransform>();
                rect.anchorMin = new Vector2(0f, 0f);
                rect.anchorMax = new Vector2(0f, 0f);
                rect.pivot = new Vector2(0f, 1f); // 左上角对齐，和 IMGUI 一致

                image = child.AddComponent<Image>();
                image.color = new Color(0f, 0f, 0f, 0f);
                image.raycastTarget = true;   // 关键：透明也参与射线

                root.SetActive(false);
                ready = true;
            }
            catch (System.Exception e)
            {
                ready = false;
                UnityEngine.Debug.LogWarning("[HOZTweaker] input blocker failed: " + e);
            }
        }

        /// <summary>guiRect 是 IMGUI 坐标（原点左上，y 向下）。</summary>
        public void SetRect(Rect guiRect, bool visible)
        {
            if (!ready)
            {
                if (!visible) return;
                Ensure();
                if (!ready) return;
            }
            if (!visible)
            {
                if (root.activeSelf) root.SetActive(false);
                return;
            }
            if (!root.activeSelf) root.SetActive(true);
            // IMGUI 的 y 从上往下，uGUI 的 y 从下往上；pivot=(0,1) 表示 anchoredPosition 定位的是矩形顶边
            rect.sizeDelta = new Vector2(guiRect.width, guiRect.height);
            rect.anchoredPosition = new Vector2(guiRect.x, Screen.height - guiRect.y);
        }

        public void Dispose()
        {
            if (root != null) Object.Destroy(root);
            root = null;
            ready = false;
        }
    }
}
