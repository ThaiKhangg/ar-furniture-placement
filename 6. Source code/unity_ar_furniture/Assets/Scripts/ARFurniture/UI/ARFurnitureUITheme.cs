using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ARFurniture.UI
{
    /// <summary>
    /// Hieu ung nhan nut mem mai kieu iOS (thu nho nhe 0.93x khi cham).
    /// </summary>
    public class UIPressFeedback : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        private Vector3 m_TargetScale = Vector3.one;

        public void OnPointerDown(PointerEventData eventData)
        {
            m_TargetScale = new Vector3(0.93f, 0.93f, 1f);
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            m_TargetScale = Vector3.one;
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            m_TargetScale = Vector3.one;
        }

        private void Update()
        {
            transform.localScale = Vector3.Lerp(transform.localScale, m_TargetScale, Time.unscaledDeltaTime * 22f);
        }
    }

    /// <summary>
    /// He thong giao dien Spatial Glass (uGUI Retina): quan ly bang mau, typography Be Vietnam Pro,
    /// bo sprite kinh mo 9-slice SDF, icon vector va thumbnail 3D noi that.
    /// </summary>
    public class ARFurnitureUITheme
    {
        // Bang mau Spatial Glass Xanh than lanh (#0F172A) chuan tuong phan cao tren nen sang
        public static readonly Color InkPrimary   = new Color(0.98f, 0.99f, 1.00f, 1.00f); // #FAFCFF
        public static readonly Color InkSecondary = new Color(0.89f, 0.91f, 0.94f, 1.00f); // #E2E8F0 (sang ro tren kinh toi)
        public static readonly Color InkMuted     = new Color(0.58f, 0.64f, 0.72f, 0.95f); // #94A3B8
        public static readonly Color InkDark      = new Color(0.06f, 0.09f, 0.16f, 1.00f); // #0F172A

        public static readonly Color SlateDark    = new Color(0.09f, 0.13f, 0.22f, 0.94f); // #172138 (nut phu luu de)
        public static readonly Color AppleBlue    = new Color(0.04f, 0.52f, 1.00f, 1.00f); // #0A84FF (GVHD ON / 0 deg / Tai lai)
        public static readonly Color Emerald      = new Color(0.06f, 0.78f, 0.52f, 1.00f); // #10C785
        public static readonly Color EmeraldBright= new Color(0.20f, 0.87f, 0.62f, 1.00f); // #34DE9E (chu 1:1 sang ro)
        public static readonly Color EmeraldSoft  = new Color(0.06f, 0.76f, 0.51f, 0.28f);
        public static readonly Color Cyan         = new Color(0.22f, 0.74f, 0.97f, 1.00f);
        public static readonly Color CyanSoft     = new Color(0.04f, 0.52f, 1.00f, 0.28f);
        public static readonly Color Coral        = new Color(0.94f, 0.27f, 0.27f, 1.00f); // #EF4444 (nut/vien canh bao)
        public static readonly Color CoralBright  = new Color(1.00f, 0.42f, 0.42f, 1.00f); // #FF6B6B (chu Xoa sang ro)
        public static readonly Color CoralSoft    = new Color(0.94f, 0.27f, 0.27f, 0.28f);
        public static readonly Color Amber        = new Color(0.96f, 0.65f, 0.14f, 1.00f);
        public static readonly Color AmberSoft    = new Color(0.96f, 0.65f, 0.14f, 0.26f);

        public static readonly Color ChipIdle     = new Color(1.00f, 1.00f, 1.00f, 0.12f);
        public static readonly Color ChipElevated = new Color(1.00f, 1.00f, 1.00f, 0.18f);
        public static readonly Color ChipDisabled = new Color(1.00f, 1.00f, 1.00f, 0.06f);
        public static readonly Color Divider      = new Color(1.00f, 1.00f, 1.00f, 0.18f);
        public static readonly Color BackdropDim  = new Color(0.03f, 0.05f, 0.10f, 0.52f);

        /// <summary>
        /// Tinh chinh xac pixelsPerUnitMultiplier cho sprite vien thuoc 128x128 (border=62)
        /// de 2 dau luon bo ban nguyet 1:1 (khong bi meo hinh bau duc o moi chieu cao nut).
        /// </summary>
        public static float CapsulePpu(float heightPt)
        {
            return 124f / Mathf.Max(4f, heightPt);
        }

        public Font FontRegular { get; private set; }
        public Font FontMedium { get; private set; }
        public Font FontSemiBold { get; private set; }
        public Font FontBold { get; private set; }

        public Sprite GlassPill { get; private set; }
        public Sprite GlassCard { get; private set; }
        public Sprite GlassSheet { get; private set; }
        public Sprite CircleGlass { get; private set; }
        public Sprite CircleSolidShadow { get; private set; }
        public Sprite CircleRing { get; private set; }
        public Sprite PillSolid { get; private set; }
        public Sprite RectSolid { get; private set; }
        public Sprite RectBorder { get; private set; }
        public Sprite StudioCardBg { get; private set; }
        public Sprite StatusDot { get; private set; }
        public Sprite MeasureCrosshair { get; private set; }
        public Material GlassBlurMaterial { get; private set; }

        private readonly Dictionary<string, Sprite> m_IconCache = new Dictionary<string, Sprite>();
        private readonly Dictionary<string, Sprite> m_ThumbCache = new Dictionary<string, Sprite>();

        public void LoadAssets()
        {
            FontRegular = Resources.Load<Font>("Fonts/BeVietnamPro-Regular") ?? Resources.Load<Font>("Fonts/DejaVuSans");
            FontMedium = Resources.Load<Font>("Fonts/BeVietnamPro-Medium") ?? FontRegular;
            FontSemiBold = Resources.Load<Font>("Fonts/BeVietnamPro-SemiBold") ?? Resources.Load<Font>("Fonts/DejaVuSans-Bold") ?? FontRegular;
            FontBold = Resources.Load<Font>("Fonts/BeVietnamPro-Bold") ?? FontSemiBold;

            GlassPill = LoadSprite("UI/Sprites/glass_pill");
            GlassCard = LoadSprite("UI/Sprites/glass_card");
            GlassSheet = LoadSprite("UI/Sprites/glass_sheet");
            CircleGlass = LoadSprite("UI/Sprites/circle_glass");
            CircleSolidShadow = LoadSprite("UI/Sprites/circle_solid_shadow");
            CircleRing = LoadSprite("UI/Sprites/circle_ring");
            PillSolid = LoadSprite("UI/Sprites/pill_solid");
            RectSolid = LoadSprite("UI/Sprites/rect_solid");
            RectBorder = LoadSprite("UI/Sprites/rect_border");
            StudioCardBg = LoadSprite("UI/Sprites/studio_card_bg");
            StatusDot = LoadSprite("UI/Sprites/status_dot");
            MeasureCrosshair = LoadSprite("UI/Sprites/measure_crosshair");

            // Nap vat lieu kinh mo Kawase Blur URP (co lop phu toi chong choi + vien sang 1px tren canh tren)
            GlassBlurMaterial = Resources.Load<Material>("UI/SpatialGlassBlurMat");
            if (GlassBlurMaterial == null)
            {
                Shader blurSh = Shader.Find("ARFurniture/SpatialGlassBlur");
                if (blurSh != null) GlassBlurMaterial = new Material(blurSh);
            }
        }

        private bool IsGlassSprite(Sprite sp)
        {
            return sp != null && (sp == GlassPill || sp == GlassCard || sp == GlassSheet || sp == CircleGlass);
        }

        public Sprite GetIcon(string iconName)
        {
            if (string.IsNullOrEmpty(iconName)) return null;
            if (m_IconCache.TryGetValue(iconName, out Sprite cached)) return cached;
            Sprite sp = LoadSprite($"UI/Icons/{iconName}");
            m_IconCache[iconName] = sp;
            return sp;
        }

        public Sprite GetFurnitureThumb(string itemId)
        {
            if (string.IsNullOrEmpty(itemId)) return null;
            if (m_ThumbCache.TryGetValue(itemId, out Sprite cached)) return cached;
            Sprite sp = LoadSprite($"UI/Thumbs/{itemId}");
            m_ThumbCache[itemId] = sp;
            return sp;
        }

        private static Sprite LoadSprite(string resourcePath)
        {
            Sprite sp = Resources.Load<Sprite>(resourcePath);
            if (sp != null) return sp;
            Texture2D tex = Resources.Load<Texture2D>(resourcePath);
            if (tex == null) return null;
            return Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
        }

        public static RectTransform CreateRect(string name, Transform parent)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return go.GetComponent<RectTransform>();
        }

        public static void StretchFill(RectTransform rt, float left = 0f, float bottom = 0f, float right = 0f, float top = 0f)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(left, bottom);
            rt.offsetMax = new Vector2(-right, -top);
        }

        public Image CreateSlicedImage(string name, Transform parent, Sprite sprite, Color color, float ppuMultiplier = 2.6f, bool raycast = true)
        {
            RectTransform rt = CreateRect(name, parent);
            Image img = rt.gameObject.AddComponent<Image>();
            img.sprite = sprite;
            img.color = color;
            img.type = sprite != null && sprite.border != Vector4.zero ? Image.Type.Sliced : Image.Type.Simple;
            img.pixelsPerUnitMultiplier = ppuMultiplier;
            img.raycastTarget = raycast;
            if (GlassBlurMaterial != null && IsGlassSprite(sprite))
                img.material = GlassBlurMaterial;
            return img;
        }

        public Image CreateSimpleImage(string name, Transform parent, Sprite sprite, Color color, bool preserveAspect = true, bool raycast = false)
        {
            RectTransform rt = CreateRect(name, parent);
            Image img = rt.gameObject.AddComponent<Image>();
            img.sprite = sprite;
            img.color = color;
            img.type = Image.Type.Simple;
            img.preserveAspect = preserveAspect;
            img.raycastTarget = raycast;
            return img;
        }

        public Text CreateLabel(
            string name,
            Transform parent,
            string content,
            int fontSize,
            Font font,
            Color color,
            TextAnchor align = TextAnchor.MiddleLeft,
            bool wrap = false)
        {
            RectTransform rt = CreateRect(name, parent);
            Text txt = rt.gameObject.AddComponent<Text>();
            txt.text = content;
            txt.font = font ?? FontRegular;
            txt.fontSize = fontSize;
            txt.color = color;
            txt.alignment = align;
            txt.horizontalOverflow = wrap ? HorizontalWrapMode.Wrap : HorizontalWrapMode.Overflow;
            txt.verticalOverflow = VerticalWrapMode.Overflow;
            txt.raycastTarget = false;
            txt.supportRichText = false;
            return txt;
        }

        public Button CreateCircleIconButton(
            string name,
            Transform parent,
            string iconName,
            float size,
            Action onClick,
            out Image bgImg,
            out Image iconImg,
            bool useGlassBg = true)
        {
            RectTransform rt = CreateRect(name, parent);
            rt.sizeDelta = new Vector2(size, size);

            bgImg = rt.gameObject.AddComponent<Image>();
            bgImg.sprite = useGlassBg ? CircleGlass : CircleSolidShadow;
            bgImg.color = Color.white;
            bgImg.raycastTarget = true;
            if (useGlassBg && GlassBlurMaterial != null)
                bgImg.material = GlassBlurMaterial;

            Button btn = rt.gameObject.AddComponent<Button>();
            btn.transition = Selectable.Transition.None;
            rt.gameObject.AddComponent<UIPressFeedback>();
            if (onClick != null) btn.onClick.AddListener(() => onClick());

            float iconSz = size * 0.44f;
            iconImg = CreateSimpleImage("Icon", rt, GetIcon(iconName), InkPrimary, true, false);
            iconImg.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
            iconImg.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            iconImg.rectTransform.sizeDelta = new Vector2(iconSz, iconSz);
            iconImg.rectTransform.anchoredPosition = Vector2.zero;

            return btn;
        }

        /// <summary>
        /// Nut icon tron kem nhan tieng Viet nho co do bong manh ben duoi de nguoi dung moi nhin la hieu ngay cong dung.
        /// </summary>
        public Button CreateLabeledCircleButton(
            string name,
            Transform parent,
            string iconName,
            string caption,
            float circleSize,
            float slotWidth,
            Action onClick,
            out Image bgImg,
            out Image iconImg,
            out Text captionTxt,
            bool useGlassBg = true,
            int captionFontSize = 9)
        {
            RectTransform wrap = CreateRect(name, parent);
            float w = Mathf.Max(circleSize, slotWidth);
            wrap.sizeDelta = new Vector2(w, circleSize + 15f);

            Button btn = CreateCircleIconButton("Btn", wrap, iconName, circleSize, onClick, out bgImg, out iconImg, useGlassBg);
            RectTransform btnRt = bgImg.rectTransform;
            btnRt.anchorMin = new Vector2(0.5f, 1f);
            btnRt.anchorMax = new Vector2(0.5f, 1f);
            btnRt.pivot = new Vector2(0.5f, 1f);
            btnRt.anchoredPosition = Vector2.zero;

            captionTxt = CreateLabel("Cap", wrap, caption, captionFontSize, FontSemiBold, InkPrimary, TextAnchor.UpperCenter, false);
            captionTxt.rectTransform.anchorMin = new Vector2(0f, 0f);
            captionTxt.rectTransform.anchorMax = new Vector2(1f, 0f);
            captionTxt.rectTransform.pivot = new Vector2(0.5f, 0f);
            captionTxt.rectTransform.sizeDelta = new Vector2(10f, 14f);
            captionTxt.rectTransform.anchoredPosition = Vector2.zero;
            Outline ol = captionTxt.gameObject.AddComponent<Outline>();
            ol.effectColor = new Color(0.03f, 0.06f, 0.12f, 0.82f);
            ol.effectDistance = new Vector2(0.8f, -0.8f);

            return btn;
        }

        public Button CreatePillButton(
            string name,
            Transform parent,
            string label,
            string iconName,
            int fontSize,
            Color bgColor,
            Color contentColor,
            Action onClick,
            out Image bgImg,
            out Text labelTxt,
            out Image iconImg,
            bool useGlassSprite = false,
            float ppuMultiplier = 2.8f)
        {
            RectTransform rt = CreateRect(name, parent);
            bgImg = rt.gameObject.AddComponent<Image>();
            bgImg.sprite = useGlassSprite ? GlassPill : PillSolid;
            bgImg.type = bgImg.sprite != null && bgImg.sprite.border != Vector4.zero ? Image.Type.Sliced : Image.Type.Simple;
            bgImg.pixelsPerUnitMultiplier = ppuMultiplier;
            bgImg.color = bgColor;
            bgImg.raycastTarget = true;
            if (useGlassSprite && GlassBlurMaterial != null)
                bgImg.material = GlassBlurMaterial;

            Button btn = rt.gameObject.AddComponent<Button>();
            btn.transition = Selectable.Transition.None;
            rt.gameObject.AddComponent<UIPressFeedback>();
            if (onClick != null) btn.onClick.AddListener(() => onClick());

            HorizontalLayoutGroup hlg = rt.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.childAlignment = TextAnchor.MiddleCenter;
            hlg.spacing = 6f;
            hlg.padding = new RectOffset(14, 14, 0, 0);
            hlg.childControlWidth = true;
            hlg.childControlHeight = false;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;

            iconImg = null;
            if (!string.IsNullOrEmpty(iconName))
            {
                iconImg = CreateSimpleImage("Icon", rt, GetIcon(iconName), contentColor, true, false);
                iconImg.rectTransform.sizeDelta = new Vector2(16f, 16f);
                LayoutElement ile = iconImg.gameObject.AddComponent<LayoutElement>();
                ile.minWidth = 16f;
                ile.preferredWidth = 16f;
                ile.preferredHeight = 16f;
            }

            labelTxt = CreateLabel("Label", rt, label, fontSize, FontSemiBold, contentColor, TextAnchor.MiddleCenter, false);
            labelTxt.rectTransform.sizeDelta = new Vector2(0f, 22f);
            labelTxt.resizeTextForBestFit = true;
            labelTxt.resizeTextMinSize = Mathf.Max(8, fontSize - 3);
            labelTxt.resizeTextMaxSize = fontSize;
            LayoutElement tle = labelTxt.gameObject.AddComponent<LayoutElement>();
            tle.flexibleWidth = 0f;
            tle.preferredHeight = 22f;

            return btn;
        }

        public Button CreateSegmentButton(
            string name,
            Transform parent,
            string label,
            int fontSize,
            Color bgColor,
            Color textColor,
            Action onClick,
            out Image bgImg,
            out Text labelTxt,
            float ppuMultiplier = 3.2f)
        {
            RectTransform rt = CreateRect(name, parent);
            rt.sizeDelta = new Vector2(40f, 30f);

            bgImg = rt.gameObject.AddComponent<Image>();
            bgImg.sprite = PillSolid;
            bgImg.type = bgImg.sprite != null && bgImg.sprite.border != Vector4.zero ? Image.Type.Sliced : Image.Type.Simple;
            bgImg.pixelsPerUnitMultiplier = ppuMultiplier;
            bgImg.color = bgColor;
            bgImg.raycastTarget = true;

            Button btn = rt.gameObject.AddComponent<Button>();
            btn.transition = Selectable.Transition.None;
            rt.gameObject.AddComponent<UIPressFeedback>();
            if (onClick != null) btn.onClick.AddListener(() => onClick());

            labelTxt = CreateLabel("Label", rt, label, fontSize, FontSemiBold, textColor, TextAnchor.MiddleCenter, false);
            StretchFill(labelTxt.rectTransform, 10f, 0f, 10f, 0f);
            return btn;
        }

        public void CreateVerticalDivider(Transform parent, float height = 18f)
        {
            RectTransform rt = CreateRect("Divider", parent);
            rt.sizeDelta = new Vector2(1f, height);
            Image img = rt.gameObject.AddComponent<Image>();
            img.color = Divider;
            img.raycastTarget = false;
            LayoutElement le = rt.gameObject.AddComponent<LayoutElement>();
            le.preferredWidth = 1f;
            le.minWidth = 1f;
            le.preferredHeight = height;
        }

        public void CreateHorizontalDivider(Transform parent)
        {
            RectTransform rt = CreateRect("HDivider", parent);
            Image img = rt.gameObject.AddComponent<Image>();
            img.color = Divider;
            img.raycastTarget = false;
            LayoutElement le = rt.gameObject.AddComponent<LayoutElement>();
            le.preferredHeight = 1f;
            le.minHeight = 1f;
            le.flexibleWidth = 1f;
        }

        public struct SwitchRowRefs
        {
            public Button RowButton;
            public Image TrackImg;
            public RectTransform KnobRect;
            public Text SubtitleTxt;
        }

        public SwitchRowRefs CreateSwitchRow(Transform parent, string iconName, string title, Action onToggle)
        {
            RectTransform rowRt = CreateRect($"Row_{title}", parent);
            rowRt.sizeDelta = new Vector2(0f, 40f);
            LayoutElement le = rowRt.gameObject.AddComponent<LayoutElement>();
            le.minHeight = 40f;
            le.preferredHeight = 40f;
            le.flexibleWidth = 1f;

            Image hitBg = rowRt.gameObject.AddComponent<Image>();
            hitBg.color = new Color(1f, 1f, 1f, 0.001f);
            hitBg.raycastTarget = true;

            Button btn = rowRt.gameObject.AddComponent<Button>();
            btn.transition = Selectable.Transition.None;
            if (onToggle != null) btn.onClick.AddListener(() => onToggle());

            Image ic = CreateSimpleImage("Icon", rowRt, GetIcon(iconName), InkSecondary, true, false);
            ic.rectTransform.anchorMin = new Vector2(0f, 0.5f);
            ic.rectTransform.anchorMax = new Vector2(0f, 0.5f);
            ic.rectTransform.sizeDelta = new Vector2(18f, 18f);
            ic.rectTransform.anchoredPosition = new Vector2(14f, 0f);

            Text lbl = CreateLabel("Title", rowRt, title, 13, FontMedium, InkPrimary, TextAnchor.MiddleLeft, false);
            lbl.rectTransform.anchorMin = new Vector2(0f, 0f);
            lbl.rectTransform.anchorMax = new Vector2(1f, 1f);
            lbl.rectTransform.offsetMin = new Vector2(36f, 0f);
            lbl.rectTransform.offsetMax = new Vector2(-56f, 0f);

            // iOS Pill Toggle Switch (42x24)
            Image track = CreateSlicedImage("SwitchTrack", rowRt, PillSolid, ChipElevated, CapsulePpu(24f), false);
            track.rectTransform.anchorMin = new Vector2(1f, 0.5f);
            track.rectTransform.anchorMax = new Vector2(1f, 0.5f);
            track.rectTransform.pivot = new Vector2(1f, 0.5f);
            track.rectTransform.sizeDelta = new Vector2(42f, 24f);
            track.rectTransform.anchoredPosition = new Vector2(-8f, 0f);

            Image knob = CreateSimpleImage("Knob", track.rectTransform, CircleSolidShadow, Color.white, true, false);
            knob.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
            knob.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            knob.rectTransform.sizeDelta = new Vector2(20f, 20f);
            knob.rectTransform.anchoredPosition = new Vector2(-9f, 0f);

            return new SwitchRowRefs
            {
                RowButton = btn,
                TrackImg = track,
                KnobRect = knob.rectTransform,
                SubtitleTxt = lbl
            };
        }

        public static void UpdateSwitchVisual(SwitchRowRefs sw, bool isOn)
        {
            if (sw.TrackImg != null)
                sw.TrackImg.color = isOn ? Emerald : ChipElevated;
            if (sw.KnobRect != null)
                sw.KnobRect.anchoredPosition = new Vector2(isOn ? 9f : -9f, 0f);
        }
    }
}

