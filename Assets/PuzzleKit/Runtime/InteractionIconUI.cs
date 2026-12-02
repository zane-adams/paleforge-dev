// PuzzleKit — InteractionIconUI.cs: PuzzleKit's own on-screen icons for its test player. The game uses its
//   InteractArrow instead.

using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace PuzzleKit
{
    /// <summary>
    /// Draws the interaction icon on a screen-space canvas over the focused object.
    /// Because it lives in screen space it is always flat, always the same pixel size and never
    /// stretches — this replaces world-space icon meshes that smear when seen edge-on or up close.
    /// Created automatically by PlayerInteractor; you don't need to place it yourself.
    /// </summary>
    public class InteractionIconUI : MonoBehaviour
    {
        [Tooltip("Whole-number scale keeps the 32px icons crisp (2 = 64px on screen).")]
        public int pixelScale = 2;
        public float popTime = 0.12f;
        public Color promptColor = new Color(0.92f, 0.91f, 0.87f);

        Image iconImage;
        TMP_Text promptText;
        RectTransform iconRect;
        Sprite[] sprites;
        float shownAt = -1f;
        Interactable current;

        public TMP_Text PromptText => promptText;

        public static InteractionIconUI Create(TMP_Text existingPrompt)
        {
            var go = new GameObject("PuzzleKit Icon Canvas");
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 500;
            go.AddComponent<CanvasScaler>().uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
            var ui = go.AddComponent<InteractionIconUI>();
            ui.Build(existingPrompt);
            return ui;
        }

        void Build(TMP_Text existingPrompt)
        {
            var names = System.Enum.GetNames(typeof(IconType));
            sprites = new Sprite[names.Length];
            for (int i = 0; i < names.Length; i++)
            {
                var tex = Resources.Load<Texture2D>("PuzzleKitIcons/icon_" + names[i].ToLowerInvariant());
                if (!tex) { Debug.LogWarning($"PuzzleKit: missing icon_{names[i].ToLowerInvariant()}.png in Resources/PuzzleKitIcons"); continue; }
                tex.filterMode = FilterMode.Point;
                sprites[i] = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
            }

            var iconGO = new GameObject("Icon", typeof(RectTransform), typeof(Image));
            iconGO.transform.SetParent(transform, false);
            iconImage = iconGO.GetComponent<Image>();
            iconImage.raycastTarget = false;
            iconRect = iconImage.rectTransform;
            iconRect.anchorMin = iconRect.anchorMax = Vector2.zero;
            iconRect.sizeDelta = Vector2.one * 32 * pixelScale;

            if (existingPrompt) promptText = existingPrompt;
            else
            {
                var tGO = new GameObject("Prompt", typeof(RectTransform));
                tGO.transform.SetParent(transform, false);
                var t = tGO.AddComponent<TextMeshProUGUI>();
                t.alignment = TextAlignmentOptions.Center;
                t.fontSize = 22; t.color = promptColor; t.raycastTarget = false;
                t.textWrappingMode = TextWrappingModes.NoWrap;
                var r = t.rectTransform;
                r.anchorMin = r.anchorMax = Vector2.zero;
                r.sizeDelta = new Vector2(400, 40);
                promptText = t;
            }
            Hide();
        }

        public void Show(Interactable target, Camera cam, PlayerInteractor player)
        {
            if (target != current) { current = target; shownAt = Time.unscaledTime; }

            Vector3 sp = cam.WorldToScreenPoint(target.IconPosition);
            if (sp.z <= 0f) { Hide(); return; }

            // Snap to whole pixels so the pixel art never shimmers.
            sp.x = Mathf.Round(sp.x); sp.y = Mathf.Round(sp.y);
            float half = 16 * pixelScale + 4;
            sp.x = Mathf.Clamp(sp.x, half, Screen.width - half);
            sp.y = Mathf.Clamp(sp.y, half + 40, Screen.height - half);

            var type = target.GetIcon(player);
            iconImage.sprite = sprites[(int)type];
            iconImage.enabled = iconImage.sprite != null;

            float t = Mathf.Clamp01((Time.unscaledTime - shownAt) / popTime);
            float s = Mathf.Lerp(0.5f, 1f, t);
            // Step the pop in whole-pixel sizes to stay PS1-crisp.
            float size = Mathf.Round(32 * pixelScale * s / pixelScale) * pixelScale;
            iconRect.sizeDelta = new Vector2(size, size);
            iconRect.anchoredPosition = new Vector2(sp.x, sp.y);

            if (promptText)
            {
                promptText.gameObject.SetActive(true);
                promptText.text = target.GetPrompt(player);
                if (promptText.transform.parent == transform)
                    promptText.rectTransform.anchoredPosition = new Vector2(sp.x, sp.y - half - 14);
            }
        }

        public void Hide()
        {
            current = null;
            if (iconImage) iconImage.enabled = false;
            if (promptText) promptText.gameObject.SetActive(false);
        }
    }
}
