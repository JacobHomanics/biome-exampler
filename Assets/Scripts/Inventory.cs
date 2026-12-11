using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

[System.Serializable]
public class Item
{
    public string id, name, description;
    public int charges = -1, maxCharges = -1;   // -1 = not a charged item
    [Tooltip("Each sip grants this much movement speed (0.3 = +30%) for sipSpeedDuration seconds.")]
    public float sipSpeedBonus = 0f, sipSpeedDuration = 0f;
    [System.NonSerialized] public Texture2D icon;
    public bool HasCharges => maxCharges >= 0;
}

/// <summary>The player's bag. Press B (or the Bag button) to open it.</summary>
public class Inventory : MonoBehaviour
{
    public const string PouchId = "pouch", VerdantId = "pouch_verdant";
    public List<Item> items = new List<Item>();
    public bool Open;
    const int Slots = 10;

    void Awake()
    {
        if (items.Count == 0)
            items.Add(new Item
            {
                id = PouchId, name = "Hizzgig's Famous Pouch",
                description = "The world famous pouch of enormous proportion suite for all adventurer's travelin' on a hot summer day.",
                charges = 5, maxCharges = 5,
            });
        if (Find(VerdantId) == null)
            items.Add(new Item
            {
                id = VerdantId, name = "Hizzgig's Verdant Pouch",
                description = "An upgraded pouch stitched from living leaf-hide. Every sip quenches the heat and fills you with a burst of speed.",
                charges = 2, maxCharges = 2, sipSpeedBonus = 0.3f, sipSpeedDuration = 8f,
            });
        foreach (var it in items)
        {
            if (it.id == PouchId) it.icon = AbilityIcons.Pouch();
            else if (it.id == VerdantId) it.icon = AbilityIcons.Pouch(true);
        }
    }

    void Update()
    {
        var kb = Keyboard.current;
        if (kb != null && kb.bKey.wasPressedThisFrame) Open = !Open;
    }

    public Item Find(string id) => items.Find(i => i.id == id);
    /// <summary>Total sips left across every pouch in the bag.</summary>
    public int PouchCharges { get { int n = 0; foreach (var p in items) if (IsPouch(p)) n += Mathf.Max(0, p.charges); return n; } }
    static bool IsPouch(Item i) => i.id == PouchId || i.id == VerdantId;

    /// <summary>Takes a sip from a pouch that still has charges (the Verdant Pouch first). Returns the pouch used, or null.</summary>
    public Item TryDrinkPouch()
    {
        foreach (var id in new[] { VerdantId, PouchId })
        {
            var p = Find(id);
            if (p != null && p.charges > 0) { p.charges--; return p; }
        }
        return null;
    }

    // ---- UI ----
    void OnGUI()
    {
        Ui.Begin();
        GUI.depth = -5;   // the bag draws above the Character pane when both are open
        var bag = new Rect(148, 104, 100, 30);
        if (Ui.Button(bag, "Bag", Open, 13)) Open = !Open;
        Ui.KeyCap(new Rect(bag.xMax - 26, bag.y + 7, 16, 16), "B");
        if (!Open) return;

        const float slot = 56, gap = 8, pad = 16, cols = 5;
        float w = pad * 2 + cols * slot + (cols - 1) * gap;
        float h = pad + 34 + 2 * slot + gap + pad;
        var box = new Rect(Ui.W / 2f - w / 2f, 130, w, h);
        Ui.Panel(box, 14);
        Ui.Label(new Rect(box.x + pad, box.y + pad, w, 24), "Bag", 18, Ui.Text, true);
        var close = new Rect(box.xMax - pad - 24, box.y + pad, 24, 24);
        if (Ui.Button(close, "", false, 12)) Open = false;
        Ui.Label(close, "×", 18, Ui.Dim, false, TextAnchor.MiddleCenter, false);

        Item hovered = null; Rect hoverRect = default;
        for (int i = 0; i < Slots; i++)
        {
            var r = new Rect(box.x + pad + (i % 5) * (slot + gap), box.y + pad + 34 + (i / 5) * (slot + gap), slot, slot);
            Ui.Rounded(r, new Color(0, 0, 0, 0.35f), 10);
            Ui.Rounded(new Rect(r.x + 1, r.y + 1, r.width - 2, r.height - 2), new Color(1, 1, 1, 0.04f), 9);
            if (i >= items.Count) continue;
            var it = items[i];
            bool hov = r.Contains(Event.current.mousePosition);
            if (it.icon) GUI.DrawTexture(new Rect(r.x + 3, r.y + 3, slot - 6, slot - 6), it.icon, ScaleMode.StretchToFill, true, 0,
                                         it.HasCharges && it.charges <= 0 ? new Color(1, 1, 1, 0.4f) : Color.white, Vector4.zero, new Vector4(9, 9, 9, 9));
            if (hov) { Ui.Rounded(r, new Color(1, 1, 1, 0.12f), 10); hovered = it; hoverRect = r; }
            if (it.HasCharges) Ui.Label(new Rect(r.x, r.yMax - 18, slot - 6, 16), it.charges.ToString(), 13,
                                        it.charges > 0 ? Color.white : Ui.Bad, true, TextAnchor.MiddleRight);
        }
        if (hovered != null) DrawTooltip(hovered, hoverRect);
    }

    void DrawTooltip(Item it, Rect anchor)
    {
        const float w = 290, pad = 14;
        float bodyH = Ui.TextHeight(it.description, w - pad * 2, 13);
        float h = pad + 26 + (it.HasCharges ? 22 : 0) + bodyH + 12 + pad;
        var box = new Rect(Mathf.Clamp(anchor.x, 8, Ui.W - w - 8), anchor.yMax + 8, w, h);
        Ui.Panel(box, 12);
        float x = box.x + pad, y = box.y + pad, iw = w - pad * 2;
        Ui.Label(new Rect(x, y, iw, 24), it.name, 16, Ui.Gold, true); y += 26;
        if (it.HasCharges)
        {
            Ui.Label(new Rect(x, y, iw, 20), $"{it.charges} / {it.maxCharges} charges", 12, it.charges > 0 ? new Color(0.6f, 0.85f, 1f) : Ui.Bad, true); y += 22;
        }
        Ui.Divider(x, y + 1, iw);
        Ui.Label(new Rect(x, y + 8, iw, bodyH), it.description, 13, Ui.Text, false, TextAnchor.UpperLeft, true, true);
    }
}
