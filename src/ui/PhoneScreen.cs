using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace PuckPhone;

public enum Nav
{
    Up,
    Down,
    Left,
    Right,
}

// One screen of the phone. Subclasses fill Root in Build() and register the selectable
// items with AddItem(); arrow keys move the selection and Enter runs the item's action.
// Build() runs again whenever the phone data changes, keeping the selected index.
public abstract class PhoneScreen
{
    public readonly VisualElement Root = Ui.Box();
    protected readonly PhoneRuntime Phone;
    protected PhoneView View => Phone.View;
    protected PhoneData Data => Phone.Data;

    // How many items per row; above 1 the items are a grid and Left/Right move within a row.
    protected int Columns = 1;
    protected ScrollView Scroll;

    readonly List<(VisualElement element, Action action, Action<VisualElement, bool> highlight, string key)> items = new List<(VisualElement, Action, Action<VisualElement, bool>, string)>();
    // Items whose value Left and Right change, by index.
    readonly Dictionary<int, Action<int>> adjusters = new Dictionary<int, Action<int>>();
    int selected;

    // Dark screens get the light status bar text; the wallpaper home screen sets this too.
    public virtual bool DarkBackground => true;

    // Screens with their own colored header under the status bar can pick its text color.
    public virtual Color? StatusBarColor => null;

    // A screen that reads letter keys itself while visible (the piano). The game gets no input then.
    public virtual bool CapturesKeyboard => false;

    // Turns the phone on its side while this screen shows. Lay out from PhoneShape.ContentSize then.
    public virtual bool Landscape => false;

    // Whether changes to the phone's data (a text, someone coming online) rebuild this screen.
    public virtual bool FollowsPhoneData => true;

    protected PhoneScreen(PhoneRuntime phone)
    {
        Phone = phone;
        Root.style.flexGrow = 1;
    }

    // Lists re-sort when data changes, so the selection follows the item's key, not its index.
    public void Rebuild()
    {
        string selectedKey = selected >= 0 && selected < items.Count ? items[selected].key : null;
        items.Clear();
        adjusters.Clear();
        Root.Clear();
        Scroll = null;
        Build();
        Ui.ApplyGaps(Root);
        if (selectedKey != null && !forceSelection)
        {
            int byKey = items.FindIndex(item => item.key == selectedKey);
            if (byKey >= 0)
            {
                selected = byKey;
            }
        }
        forceSelection = false;
        if (items.Count > 0)
        {
            selected = Mathf.Clamp(selected, 0, items.Count - 1);
        }
        ApplySelection(false);
    }

    protected abstract void Build();

    public virtual void Tick()
    {
    }

    // Return true when the screen handled Backspace itself.
    public virtual bool OnBack()
    {
        return false;
    }

    // Return true when the screen used Escape itself, so the pause menu stays shut.
    public virtual bool OnEscape()
    {
        return false;
    }

    // The screen left the stack for good.
    public virtual void OnClosed()
    {
    }

    protected void AddItem(VisualElement element, Action action, Action<VisualElement, bool> highlight = null, string key = null)
    {
        items.Add((element, action, highlight ?? RowHighlight, key ?? "#" + items.Count));
    }

    // Called from Build() to choose the selection; wins over the remembered key.
    protected void Select(int index)
    {
        selected = index;
        forceSelection = true;
    }

    bool forceSelection;

    protected int SelectedIndex => selected;
    protected int ItemCount => items.Count;

    // Moves the highlight to an item, for screens with their own arrow-key layout.
    protected void MoveTo(int index)
    {
        if (index < 0 || index >= items.Count || index == selected)
        {
            return;
        }
        selected = index;
        ApplySelection(true);
        Phone.Audio.Tap();
    }

    public virtual void Navigate(Nav direction)
    {
        if (items.Count == 0)
        {
            return;
        }
        if ((direction == Nav.Left || direction == Nav.Right) && adjusters.TryGetValue(selected, out Action<int> adjust))
        {
            adjust(direction == Nav.Left ? -1 : 1);
            return;
        }
        int next = selected;
        switch (direction)
        {
            case Nav.Up:
                next -= Columns;
                break;
            case Nav.Down:
                next += Columns;
                // The last row can be shorter: land on its last item rather than getting stuck above it.
                if (next >= items.Count && selected / Columns < (items.Count - 1) / Columns)
                {
                    next = items.Count - 1;
                }
                break;
            case Nav.Left:
                next -= Columns > 1 ? 1 : 0;
                break;
            case Nav.Right:
                next += Columns > 1 ? 1 : 0;
                break;
        }
        // Moving off the edge does nothing, rather than sliding sideways in a grid.
        if (next < 0 || next >= items.Count)
        {
            return;
        }
        if (next != selected)
        {
            selected = next;
            ApplySelection(true);
            Phone.Audio.Tap();
        }
    }

    public virtual void Activate()
    {
        if (selected >= 0 && selected < items.Count)
        {
            Phone.Audio.Tap();
            items[selected].action?.Invoke();
        }
    }

    void ApplySelection(bool scroll)
    {
        for (int i = 0; i < items.Count; i++)
        {
            items[i].highlight(items[i].element, i == selected);
        }
        if (Scroll != null && selected < items.Count && items[selected].element.panel != null && Scroll.contentContainer.Contains(items[selected].element))
        {
            VisualElement target = items[selected].element;
            Scroll.schedule.Execute(() => Scroll.ScrollTo(target));
        }
    }

    // Blue background with every label turned white, so gray hints stay readable. Each label's
    // own color (red for missed calls, green amounts) is remembered and restored.
    public static void HighlightWithText(VisualElement element, bool on)
    {
        element.style.backgroundColor = on ? Ui.Blue : new Color(0, 0, 0, 0);
        element.Query<Label>().ForEach(label =>
        {
            if (!(label.userData is Color original))
            {
                original = label.resolvedStyle.color;
                StyleColor inline = label.style.color;
                if (inline.keyword == StyleKeyword.Undefined)
                {
                    original = inline.value;
                }
                label.userData = original;
            }
            label.style.color = on ? Ui.OnAccent : original;
        });
    }

    public static void RowHighlight(VisualElement element, bool on)
    {
        element.style.backgroundColor = on ? Ui.Blue : new Color(0, 0, 0, 0);
    }

    // ---- Shared building blocks ----

    protected VisualElement Header(string title)
    {
        VisualElement header = Ui.Box();
        Ui.Padding(header, 6, 16);
        header.style.paddingBottom = 10;
        header.Add(Ui.Label(title, 24, Ui.Text, FontStyle.Bold));
        Root.Add(header);
        return header;
    }

    protected ScrollView List()
    {
        Scroll = new ScrollView(ScrollViewMode.Vertical);
        Scroll.pickingMode = PickingMode.Ignore;
        Scroll.verticalScrollerVisibility = ScrollerVisibility.Hidden;
        Scroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
        Scroll.style.flexGrow = 1;
        Scroll.contentContainer.style.paddingLeft = 8;
        Scroll.contentContainer.style.paddingRight = 8;
        Scroll.contentContainer.style.paddingBottom = 12;
        Root.Add(Scroll);
        return Scroll;
    }

    // A tappable list row: optional leading element, a title, a subtitle and a trailing label.
    protected Label LastSubtitle;

    protected VisualElement ListRow(VisualElement lead, string title, string subtitle, string trailing, Action action, string key = null)
    {
        LastSubtitle = null;
        VisualElement row = Ui.Row(10);
        Ui.Padding(row, 8, 10);
        Ui.Radius(row, 12);
        row.style.marginBottom = 2;
        if (lead != null)
        {
            row.Add(lead);
        }
        VisualElement text = Ui.Box();
        text.style.flexGrow = 1;
        text.style.flexShrink = 1;
        text.style.minWidth = 0;
        text.Add(Ui.Wrapped(Ui.Label(title, 15, Ui.Text, FontStyle.Bold)));
        if (!string.IsNullOrEmpty(subtitle))
        {
            // Wraps instead of cutting off long hints.
            Label sub = Ui.Wrapped(Ui.Label(subtitle, 12, Ui.Muted));
            sub.style.marginTop = 2;
            text.Add(sub);
            LastSubtitle = sub;
        }
        row.Add(text);
        if (!string.IsNullOrEmpty(trailing))
        {
            Label trail = Ui.Label(trailing, 11, Ui.Muted);
            trail.style.flexShrink = 0;
            row.Add(trail);
        }
        Scroll.Add(row);
        AddItem(row, action, HighlightWithText, key);
        return row;
    }

    // A setting: Left and Right step through its values, Enter goes to the next one and around.
    // wrap lets Left and Right go around too, for values with no low or high end.
    protected void ChoiceRow(VisualElement lead, string title, string subtitle, string value, int index, int count, Action<int> set, string key, bool wrap = false)
    {
        ListRow(lead, title, subtitle, "<  " + value + "  >", () => set((index + 1) % count), key);
        adjusters[items.Count - 1] = step =>
        {
            int next = index + step;
            if (wrap)
            {
                next = (next + count) % count;
            }
            if (next < 0 || next >= count)
            {
                return;
            }
            Phone.Audio.Tap();
            set(next);
        };
    }

    protected Label Empty(string text)
    {
        Label label = Ui.Wrapped(Ui.Label(text, 13, Ui.Muted));
        label.style.unityTextAlign = TextAnchor.MiddleCenter;
        label.style.marginTop = 30;
        label.style.marginLeft = 20;
        label.style.marginRight = 20;
        (Scroll ?? Root).Add(label);
        return label;
    }

    // Small caps heading inside a list.
    protected void SectionLabel(string title)
    {
        Label label = Ui.Label(title.ToUpperInvariant(), 10, Ui.Muted, FontStyle.Bold);
        label.style.letterSpacing = 1;
        label.style.marginTop = 10;
        label.style.marginBottom = 4;
        label.style.marginLeft = 10;
        (Scroll ?? Root).Add(label);
    }

    protected Label ErrorLine()
    {
        if (string.IsNullOrEmpty(Data.LastError))
        {
            return null;
        }
        Label label = Ui.Wrapped(Ui.Label(Data.LastError, 12, Ui.Red));
        label.style.marginLeft = 18;
        label.style.marginRight = 18;
        label.style.marginBottom = 6;
        Root.Add(label);
        return label;
    }
}
