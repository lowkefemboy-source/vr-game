using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Builds the mine's screens out of real game UI: dark panels with an amber rim, an icon for every ore and item,
/// coin badges, fill bars and big buttons you poke with your finger. Sizes are in millimetres (a screen 600 wide is
/// 60 cm across) and every box is placed from the top-left corner of its parent, going right and down. All the
/// pictures are on one sheet (Resources/MineUI, made by Ape_PlayerModel/gore_tex/make_mine_ui.py) so a whole
/// screen draws in one go.
/// </summary>
public static class MineUI
{
    // ------------------------------------------------------------------ colours
    public static readonly Color Ink = new Color32(242, 236, 224, 255);
    public static readonly Color Dim = new Color32(150, 148, 146, 255);
    public static readonly Color Gold = new Color32(255, 206, 78, 255);
    public static readonly Color Good = new Color32(124, 234, 132, 255);
    public static readonly Color Bad = new Color32(246, 98, 76, 255);
    public static readonly Color Amber = new Color32(255, 174, 74, 255);
    public static readonly Color Green = new Color32(56, 166, 80, 255);
    public static readonly Color Red = new Color32(198, 60, 44, 255);
    public static readonly Color Blue = new Color32(48, 116, 196, 255);
    public static readonly Color Gray = new Color32(78, 80, 88, 255);
    public static readonly Color Header = new Color32(126, 78, 30, 255);
    public static readonly Color Faded = new Color(1f, 1f, 1f, 0.22f);

    // ------------------------------------------------------------------ the picture sheet
    static readonly string[] Icons =
    {
        "Ore_Coal", "Ore_Iron", "Ore_Gold", "Ore_Crystal", "Ore_Ruby", "Ore_Diamond", "Ore_Fossil", "Ore_Bones",
        "Coin", "Pickaxe", "Backpack", "Lamp", "Star", "Lock", "Tick", "Chest",
    };
    static readonly string[] Shapes = { "Panel", "Button", "Card", "White", "Pill", "Glow", "Arrow", "Inset" };

    static Texture2D s_Sheet;
    static Font s_Font;
    static readonly Dictionary<string, Sprite> s_Sprites = new Dictionary<string, Sprite>();

    public static Font Font => s_Font ? s_Font : (s_Font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"));

    /// <summary>A picture from the sheet by name (Coin, Pickaxe, Ore_Gold, Panel, Button...).</summary>
    public static Sprite Get(string name)
    {
        if (s_Sprites.TryGetValue(name, out var sprite) && sprite) return sprite;
        if (!s_Sheet) s_Sheet = Resources.Load<Texture2D>("MineUI");
        if (!s_Sheet) return null;
        int h = s_Sheet.height;
        Rect rect;
        Vector4 border = Vector4.zero;
        int i = System.Array.IndexOf(Icons, name);
        if (i >= 0) rect = new Rect(i % 8 * 128, h - (i / 8 + 1) * 128, 128, 128);
        else
        {
            int k = System.Array.IndexOf(Shapes, name);
            if (k < 0) return null;
            rect = new Rect(k * 64, h - 256 - 64, 64, 64);
            if (name == "Pill") border = new Vector4(31, 31, 31, 31);
            else if (name != "Glow" && name != "Arrow" && name != "White") border = new Vector4(20, 20, 20, 20);
        }
        sprite = Sprite.Create(s_Sheet, rect, new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, border);
        sprite.name = name;
        s_Sprites[name] = sprite;
        return sprite;
    }

    public static Sprite OreIcon(Ore o) => Get(Icons[(int)o]);

    /// <summary>$1,234</summary>
    public static string Money(long v) => "$" + v.ToString("N0", CultureInfo.InvariantCulture);

    // ------------------------------------------------------------------ building blocks
    static GameObject Make(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        if (parent) go.layer = parent.gameObject.layer;
        go.transform.SetParent(parent, false);
        if (!Application.isPlaying) go.hideFlags = HideFlags.DontSave;     // built for a picture in the editor: never saved
        return go;
    }

    /// <summary>
    /// A screen in the world: its middle at the anchor, facing the anchor's back (-Z, toward the player).
    /// Returns its content box, laid out from the top-left in millimetres.
    /// </summary>
    public static RectTransform Screen(Transform anchor, Vector2 sizeMm, float sharpness = 2.5f)
    {
        var go = Make("Screen", anchor);
        var canvas = go.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        var scaler = go.AddComponent<CanvasScaler>();
        scaler.dynamicPixelsPerUnit = sharpness;              // text is drawn this many pixels per millimetre
        scaler.referencePixelsPerUnit = 100f;
        var rt = (RectTransform)go.transform;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = sizeMm;
        rt.localPosition = Vector3.zero;
        rt.localRotation = Quaternion.identity;
        rt.localScale = Vector3.one * 0.001f;
        return Rect(rt, "Content", 0f, 0f, sizeMm.x, sizeMm.y);
    }

    /// <summary>A box: x, y from the parent's top-left corner (right and down), w by h, in millimetres.</summary>
    public static RectTransform Rect(Transform parent, string name, float x, float y, float w, float h)
    {
        var rt = (RectTransform)Make(name, parent).transform;
        rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
        rt.pivot = new Vector2(0f, 1f);
        rt.anchoredPosition = new Vector2(x, -y);
        rt.sizeDelta = new Vector2(w, h);
        return rt;
    }

    public static void Move(Graphic g, float x, float y)
    {
        g.rectTransform.anchoredPosition = new Vector2(x, -y);
    }

    /// <summary>A picture. Panels, buttons, cards, pills and slots stretch without bending their corners.</summary>
    public static Image Img(Transform parent, string sprite, float x, float y, float w, float h, Color color)
    {
        return Img(parent, Get(sprite), x, y, w, h, color, sprite);
    }

    public static Image Img(Transform parent, Sprite sprite, float x, float y, float w, float h, Color color, string name = null)
    {
        var rt = Rect(parent, name ?? (sprite ? sprite.name : "Image"), x, y, w, h);
        var im = rt.gameObject.AddComponent<Image>();
        im.sprite = sprite;
        im.color = color;
        im.raycastTarget = false;
        if (sprite && sprite.border != Vector4.zero) im.type = Image.Type.Sliced;
        else im.preserveAspect = true;
        return im;
    }

    /// <summary>Words in the game's bold font with a soft drop shadow. With fit, long words shrink to fit.</summary>
    public static Text Txt(Transform parent, string text, float x, float y, float w, float h, int size, Color color,
                           TextAnchor align = TextAnchor.MiddleLeft, bool fit = false)
    {
        var rt = Rect(parent, "Text", x, y, w, h);
        var t = rt.gameObject.AddComponent<Text>();
        t.font = Font;
        t.fontStyle = FontStyle.Bold;
        t.fontSize = size;
        t.color = color;
        t.alignment = align;
        t.raycastTarget = false;
        t.supportRichText = false;
        t.horizontalOverflow = fit ? HorizontalWrapMode.Wrap : HorizontalWrapMode.Overflow;
        t.verticalOverflow = fit ? VerticalWrapMode.Truncate : VerticalWrapMode.Overflow;
        t.lineSpacing = 0.9f;
        if (fit)
        {
            t.resizeTextForBestFit = true;
            t.resizeTextMinSize = Mathf.Max(8, size / 2);
            t.resizeTextMaxSize = size;
        }
        t.text = text;
        var shadow = rt.gameObject.AddComponent<Shadow>();
        shadow.effectColor = new Color(0f, 0f, 0f, 0.7f);
        shadow.effectDistance = new Vector2(Mathf.Max(1f, size * 0.06f), -Mathf.Max(1f, size * 0.06f));
        return t;
    }

    public static void Set(Text t, string text, Color color)
    {
        if (t.text != text) t.text = text;
        if (t.color != color) t.color = color;
    }

    /// <summary>A fill bar: a sunken slot with a coloured pill inside. Returns the pill (set it with SetBar).</summary>
    public static Image Bar(Transform parent, float x, float y, float w, float h, Color color)
    {
        var slot = Img(parent, "Inset", x, y, w, h, Color.white);
        var fill = Img(slot.transform, "Pill", 3f, 3f, w - 6f, h - 6f, color);
        return fill;
    }

    public static void SetBar(Image fill, float frac, Color color)
    {
        var slot = (RectTransform)fill.transform.parent;
        float full = slot.sizeDelta.x - 6f, h = fill.rectTransform.sizeDelta.y;
        frac = Mathf.Clamp01(frac);
        fill.enabled = frac > 0.001f;
        fill.rectTransform.sizeDelta = new Vector2(Mathf.Max(h, full * frac), h);
        fill.color = color;
    }

    /// <summary>Puts an icon just left of a right-aligned text (after the text changes).</summary>
    public static void IconBefore(Image icon, Text text, float gap = 8f)
    {
        var tr = text.rectTransform;
        float right = tr.anchoredPosition.x + tr.sizeDelta.x;
        var ir = icon.rectTransform;
        ir.anchoredPosition = new Vector2(right - text.preferredWidth - ir.sizeDelta.x - gap, ir.anchoredPosition.y);
    }

    /// <summary>Centres an icon and a left-aligned text together as one group around x = middle.</summary>
    public static void CenterPair(Image icon, Text text, float middle, float gap = 8f)
    {
        float iw = icon.enabled ? icon.rectTransform.sizeDelta.x + gap : 0f;
        float total = iw + text.preferredWidth;
        float left = middle - total * 0.5f;
        var ir = icon.rectTransform;
        ir.anchoredPosition = new Vector2(left, ir.anchoredPosition.y);
        var tr = text.rectTransform;
        tr.anchoredPosition = new Vector2(left + iw, tr.anchoredPosition.y);
    }

    // ------------------------------------------------------------------ real 3D items on the screens
    public static CaveWorld World => CaveWorld.Instance ? CaveWorld.Instance : Object.FindAnyObjectByType<CaveWorld>(FindObjectsInactive.Include);

    /// <summary>A box that shows a real 3D item (set what it shows with ShowOre / Show).</summary>
    public static ScreenItem Item(Transform parent, float x, float y, float w, float h)
    {
        var rt = Rect(parent, "Item", x, y, w, h);
        var item = rt.gameObject.AddComponent<ScreenItem>();
        item.Setup(w, h);
        return item;
    }

    /// <summary>
    /// A small lamp in front of a screen, up and to the left like a light over your shoulder, that lights only the
    /// 3D items on it (they'd look flat in the dark cave otherwise). It touches nothing else, so it's cheap.
    /// </summary>
    public static Light DisplayLight(Transform anchor, Vector2 sizeMm, float strength = 1f)
    {
        var go = new GameObject("Display Light");
        if (!Application.isPlaying) go.hideFlags = HideFlags.DontSave;
        go.transform.SetParent(anchor, false);
        float w = sizeMm.x * 0.001f, h = sizeMm.y * 0.001f, big = Mathf.Max(w, h);
        go.transform.localPosition = new Vector3(-w * 0.18f, h * 0.55f, -big * 0.5f - 0.12f);
        var l = go.AddComponent<Light>();
        l.type = LightType.Point;
        l.range = big * 1.6f + 0.4f;
        l.intensity = 3.4f * strength;
        l.color = new Color(1f, 0.93f, 0.84f);
        l.shadows = LightShadows.None;
        l.renderMode = LightRenderMode.ForcePixel;
        l.cullingMask = 1 << ScreenItem.Layer;
        return l;
    }

    /// <summary>A display copy of a piece of ore: the same model and material as the pieces you pick up.</summary>
    public static GameObject OreModel(Ore o)
    {
        var go = new GameObject("Ore " + CaveSave.Names[(int)o]);
        go.AddComponent<MeshFilter>().sharedMesh = ItemMeshes.OrePiece(o);
        var r = go.AddComponent<MeshRenderer>();
        var w = World;
        if (w && w.oreMaterials != null && (int)o < w.oreMaterials.Length) r.sharedMaterial = w.oreMaterials[(int)o];
        return go;
    }

    /// <summary>A display copy of a prefab (a pickaxe, the backpack, the head lamp): just its meshes, no scripts or physics.</summary>
    public static GameObject Copy(GameObject source)
    {
        if (!source) return null;
        var root = new GameObject(source.name);
        var w2l = source.transform.worldToLocalMatrix;
        foreach (var mf in source.GetComponentsInChildren<MeshFilter>(true))
        {
            var mr = mf.GetComponent<MeshRenderer>();
            if (!mr || !mf.sharedMesh) continue;
            var go = new GameObject(mf.name);
            go.transform.SetParent(root.transform, false);
            var m = w2l * mf.transform.localToWorldMatrix;
            go.transform.localPosition = m.GetColumn(3);
            go.transform.localRotation = m.rotation;
            go.transform.localScale = m.lossyScale;
            go.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
            go.AddComponent<MeshRenderer>().sharedMaterials = mr.sharedMaterials;
        }
        return root;
    }

    /// <summary>
    /// A big button for the finger: a shadow under it, a coloured face, its words (and an optional icon at the left).
    /// Poking it calls panel.Press(key).
    /// </summary>
    public static UiKey Button(Transform parent, CavePanel panel, string key, string label, float x, float y, float w, float h,
                               Color color, string icon = null, int size = 0)
    {
        var holder = Rect(parent, "Button " + key, x, y, w, h);
        Img(holder, "Button", 0f, 7f, w, h, new Color(0f, 0f, 0f, 0.6f));                      // its shadow
        var face = Img(holder, "Button", 0f, 0f, w, h, color);
        Image pic = null;
        float textX = 0f, textW = w;
        if (!string.IsNullOrEmpty(icon))
        {
            float s = h * 0.66f;
            pic = Img(face.transform, icon, h * 0.2f, (h - s) * 0.5f, s, s, Color.white);
            textX = h * 0.2f + s;
            textW = w - textX - h * 0.12f;
        }
        var text = Txt(face.transform, label, textX, 0f, textW, h, size > 0 ? size : Mathf.RoundToInt(h * 0.42f), Color.white, TextAnchor.MiddleCenter, true);
        var k = holder.gameObject.AddComponent<UiKey>();
        k.Setup(panel, key, face, text);
        var box = holder.gameObject.AddComponent<BoxCollider>();                                 // the poke box
        box.isTrigger = true;
        box.center = new Vector3(w * 0.5f, -h * 0.5f, -8f);
        box.size = new Vector3(w, h, 26f);
        return k;
    }
}
