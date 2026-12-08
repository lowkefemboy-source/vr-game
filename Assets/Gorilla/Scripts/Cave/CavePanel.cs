using UnityEngine;

/// <summary>
/// A machine in the mine with a touch screen: the crusher, the stash chest and the shop. The screen is real game UI
/// (icons, bars, cards, big buttons) built when the game starts, and it redraws whenever your save changes.
/// </summary>
public abstract class CavePanel : MonoBehaviour
{
    [Tooltip("The middle of the screen. The screen faces the same way as this does (its back, -Z, toward the player).")]
    public Transform uiAnchor;
    [Tooltip("The screen's size in millimetres.")]
    public Vector2 uiSize = new Vector2(600f, 400f);

    protected RectTransform Root { get; private set; }
    bool m_Built;

    protected virtual void OnEnable()
    {
        CaveSave.Changed += Redraw;
        Redraw();
    }

    protected virtual void OnDisable() => CaveSave.Changed -= Redraw;

    public abstract void Press(string key);

    /// <summary>Builds the screen the first time, then fills it in from the save.</summary>
    public void Redraw()
    {
        if (!m_Built)
        {
            m_Built = true;
            Root = MineUI.Screen(uiAnchor ? uiAnchor : transform, uiSize);
            MineUI.DisplayLight(uiAnchor ? uiAnchor : transform, uiSize);
            Build();
        }
        Draw();
    }

    protected abstract void Build();

    protected abstract void Draw();

    protected UiKey Button(Transform parent, string key, string label, float x, float y, float w, float h, Color color, string icon = null, int size = 0)
        => MineUI.Button(parent, this, key, label, x, y, w, h, color, icon, size);
}
