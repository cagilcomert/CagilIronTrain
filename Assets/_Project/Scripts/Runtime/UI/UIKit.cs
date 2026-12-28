using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace IronCaravan.Runtime.UI
{
    /// <summary>Small factory for building uGUI in code with one consistent steampunk look: brass frames, walnut panels, gears.
    /// Art lives in Art/UI/Resources/UI; if a sprite is missing the flat color is used instead, so nothing breaks.</summary>
    public static class UIKit
    {
        public static readonly Color Ink = new Color(0.07f, 0.06f, 0.05f, 0.9f);
        public static readonly Color Panel = new Color(0.11f, 0.095f, 0.08f, 0.94f);
        public static readonly Color PanelLight = new Color(0.18f, 0.155f, 0.13f, 0.95f);
        public static readonly Color Brass = new Color(0.91f, 0.64f, 0.24f);
        public static readonly Color Paper = new Color(0.95f, 0.91f, 0.84f);
        public static readonly Color Muted = new Color(0.66f, 0.61f, 0.54f);
        public static readonly Color Good = new Color(0.47f, 0.86f, 0.45f);
        public static readonly Color Bad = new Color(0.94f, 0.36f, 0.3f);
        public static readonly Color Boom = new Color(1f, 0.45f, 0.88f);

        /// <summary>Text on cream plates and paper.</summary>
        public static readonly Color DarkInk = new Color(0.17f, 0.1f, 0.05f);

        private static Font _font, _bold, _heading;
        public static Font Font => _font != null ? _font : (_font = LoadFont("ZillaSlab"));
        private static Font BoldFont => _bold != null ? _bold : (_bold = LoadFont("ZillaSlabBold"));
        private static Font HeadingFont => _heading != null ? _heading : (_heading = LoadFont("Rye"));

        private static Font LoadFont(string name)
        {
            var font = Resources.Load<Font>("UI/Fonts/" + name);
            return font != null ? font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }

        /// <summary>An image that shows a sprite from the UI art, or <paramref name="fallback"/> when it is missing.</summary>
        public static Image Art(string name, Transform parent, string sprite, Color fallback, bool raycast = false)
        {
            var image = Image(name, parent, fallback, raycast);
            image.Skin(sprite);
            return image;
        }

        public static void Skin(this Image image, string sprite)
        {
            var art = Resources.Load<Sprite>("UI/" + sprite);
            if (art == null) return;
            image.sprite = art;
            image.color = Color.white;
            if (art.border != Vector4.zero) image.type = UnityEngine.UI.Image.Type.Sliced;
        }

        /// <summary>A turning gear, drawn behind whatever is added after it.</summary>
        public static RectTransform Gear(Transform parent, bool copper, float size, Vector2 anchor, Vector2 center, float speed)
        {
            var image = Art("Gear", parent, copper ? "gear_copper" : "gear_brass", Color.clear);
            var rt = image.rectTransform;
            rt.anchorMin = rt.anchorMax = anchor;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(size, size);
            rt.anchoredPosition = center;
            image.gameObject.AddComponent<Spinner>().DegreesPerSecond = speed;
            return rt;
        }

        /// <summary>A vertical copper pipe hanging from the top of the parent, with a joint at its upper end.</summary>
        public static void Pipe(Transform parent, float x, float top, float bottom)
        {
            var pipe = Art("Pipe", parent, "pipe", new Color(0.55f, 0.29f, 0.17f));
            if (pipe.sprite != null) pipe.type = UnityEngine.UI.Image.Type.Tiled;
            pipe.rectTransform.Place(new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(x - 16f, bottom), new Vector2(x + 16f, top));
            var joint = Art("Joint", parent, "joint", new Color(0.55f, 0.29f, 0.17f));
            joint.rectTransform.Place(new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(x - 32f, top - 24f), new Vector2(x + 32f, top + 24f));
        }

        /// <summary>Western display lettering for titles.</summary>
        public static Text Title(string name, Transform parent, string text, int size, Color color, TextAnchor align)
        {
            var label = Label(name, parent, text, size, color, align);
            label.font = HeadingFont;
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            return label;
        }

        /// <summary>Dark text needs a light edge instead of the usual dark shadow.</summary>
        public static Text OnPaper(this Text label)
        {
            label.color = DarkInk;
            label.GetComponent<Shadow>().effectColor = new Color(1f, 0.97f, 0.88f, 0.45f);
            return label;
        }

        public static RectTransform Rect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = 5; // UI
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            return rt;
        }

        public static RectTransform Place(this RectTransform rt, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax)
        {
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.offsetMin = offsetMin;
            rt.offsetMax = offsetMax;
            return rt;
        }

        /// <summary>Anchored box of fixed size at a pivot point of the parent.</summary>
        public static RectTransform Box(this RectTransform rt, Vector2 anchor, Vector2 size, Vector2 offset)
        {
            rt.anchorMin = rt.anchorMax = anchor;
            rt.pivot = anchor;
            rt.sizeDelta = size;
            rt.anchoredPosition = offset;
            return rt;
        }

        public static RectTransform Fill(this RectTransform rt) => rt.Place(Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

        public static Image Image(string name, Transform parent, Color color, bool raycast = false)
        {
            var image = Rect(name, parent).gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = raycast;
            return image;
        }

        /// <summary>Riveted brass frame: the heavy one for windows, the light one for HUD boxes.</summary>
        public static Image Frame(string name, Transform parent, Color color)
        {
            return Art(name, parent, color == Panel ? "panel" : "hud", color, true);
        }

        public static Text Label(string name, Transform parent, string text, int size, Color color, TextAnchor align = TextAnchor.MiddleLeft, FontStyle style = FontStyle.Normal)
        {
            var label = Rect(name, parent).gameObject.AddComponent<Text>();
            label.font = style == FontStyle.Bold ? BoldFont : Font;
            label.text = text;
            label.fontSize = size;
            label.color = color;
            label.alignment = align;
            label.fontStyle = style == FontStyle.Bold && BoldFont.dynamic && BoldFont.name == "ZillaSlabBold" ? FontStyle.Normal : style;
            label.raycastTarget = false;
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.verticalOverflow = VerticalWrapMode.Overflow;
            label.supportRichText = true;
            var shadow = label.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.6f);
            shadow.effectDistance = new Vector2(1.5f, -1.5f);
            return label;
        }

        public static Button Button(string name, Transform parent, string text, UnityAction onClick, int fontSize = 24, bool primary = false)
        {
            var image = Image(name, parent, Color.white, true);
            image.Skin(primary ? "button_primary" : "button");
            bool art = image.sprite != null;
            var button = image.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            var colors = button.colors;
            // With art the tint only dims or lights the sprite; without it the button is a flat color.
            colors.normalColor = art ? new Color(0.86f, 0.86f, 0.86f) : primary ? new Color(0.62f, 0.4f, 0.13f) : PanelLight;
            colors.highlightedColor = art ? Color.white : primary ? new Color(0.78f, 0.52f, 0.18f) : new Color(0.36f, 0.27f, 0.15f);
            colors.selectedColor = colors.normalColor;
            colors.pressedColor = art ? new Color(0.62f, 0.62f, 0.62f) : Brass;
            colors.disabledColor = art ? new Color(0.42f, 0.42f, 0.42f, 0.75f) : new Color(0.16f, 0.15f, 0.14f, 0.6f);
            colors.fadeDuration = 0.08f;
            button.colors = colors;
            var nav = button.navigation;
            nav.mode = Navigation.Mode.None; // keep W/S for the train, not for menu focus
            button.navigation = nav;

            var label = Label("Label", image.transform, text, fontSize, Paper, TextAnchor.MiddleCenter, primary ? FontStyle.Bold : FontStyle.Normal);
            if (primary && art) label.OnPaper();
            label.rectTransform.Fill();
            label.horizontalOverflow = HorizontalWrapMode.Overflow;

            if (onClick != null) button.onClick.AddListener(onClick);
            return button;
        }

        public static void SetLabel(this Button button, string text)
        {
            var label = button.GetComponentInChildren<Text>();
            if (label != null && label.text != text) label.text = text;
        }

        /// <summary>A horizontal bar; set <see cref="Bar.Value"/> 0..1.</summary>
        public static Bar Bar(string name, Transform parent, Color fill)
        {
            var back = Art(name, parent, "bar_back", new Color(0f, 0f, 0f, 0.5f));
            var front = Art("Fill", back.transform, "bar_fill", fill);
            front.color = fill;
            front.rectTransform.Fill();
            return new Bar(front);
        }

        public static VerticalLayoutGroup Column(RectTransform rt, float spacing, RectOffset padding = null, TextAnchor align = TextAnchor.UpperCenter)
        {
            var layout = rt.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = spacing;
            layout.padding = padding ?? new RectOffset(0, 0, 0, 0);
            layout.childAlignment = align;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            return layout;
        }

        public static HorizontalLayoutGroup Row(RectTransform rt, float spacing)
        {
            var layout = rt.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = spacing;
            layout.childAlignment = TextAnchor.MiddleLeft;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = true;
            return layout;
        }

        public static T Size<T>(this T component, float width = -1f, float height = -1f, float flexibleWidth = -1f) where T : Component
        {
            var element = component.gameObject.GetComponent<LayoutElement>();
            if (element == null) element = component.gameObject.AddComponent<LayoutElement>(); // no ?? on Unity objects
            if (width >= 0f) { element.preferredWidth = width; element.minWidth = width; }
            if (height >= 0f) { element.preferredHeight = height; element.minHeight = height; }
            if (flexibleWidth >= 0f) element.flexibleWidth = flexibleWidth;
            return component;
        }

        public static string Hex(Color c) => ColorUtility.ToHtmlStringRGB(c);
    }

    public sealed class Bar
    {
        private readonly Image _fill;
        private float _value = -1f;

        public Bar(Image fill) { _fill = fill; }

        public RectTransform Root => (RectTransform)_fill.transform.parent;
        public Color Color { get => _fill.color; set => _fill.color = value; }

        public float Value
        {
            get => _value;
            set
            {
                value = Mathf.Clamp01(value);
                if (Mathf.Approximately(value, _value)) return;
                _value = value;
                _fill.rectTransform.anchorMax = new Vector2(value, 1f);
            }
        }
    }
}
