using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace PuckPhone;

// Your TRL emotes as a grid. Pick one to send it to the thread (it shows big on its own).
public class EmotePickerScreen : PhoneScreen
{
    const int COLUMNS = 4;
    readonly string peer;

    public EmotePickerScreen(PhoneRuntime phone, string peer) : base(phone)
    {
        this.peer = peer;
        Columns = COLUMNS;
        Phone.Emotes.Want(Data.MySteamId);
    }

    protected override void Build()
    {
        Header("Emotes");
        List();
        List<string> names = Phone.Emotes.NamesOf(Data.MySteamId);
        if (names == null)
        {
            Empty(Data.Connected ? "Loading your emotes..." : "No service");
            return;
        }
        if (names.Count == 0)
        {
            Empty("You have no emotes yet. Add some to your set on puckstats.io.");
            return;
        }
        VisualElement grid = Ui.Box();
        grid.style.flexDirection = FlexDirection.Row;
        grid.style.flexWrap = Wrap.Wrap;
        Scroll.Add(grid);
        foreach (string name in names)
        {
            VisualElement cell = Ui.Box();
            cell.style.width = Length.Percent(100f / COLUMNS);
            cell.style.alignItems = Align.Center;
            Ui.Padding(cell, 6, 2);
            Ui.Radius(cell, 12);
            cell.Add(Phone.Emotes.Make(Data.MySteamId, name, 40));
            Label label = Ui.Label(name, 11, Ui.Muted);
            label.style.marginTop = 3;
            label.style.maxWidth = 60;
            cell.Add(label);
            grid.Add(cell);
            string pick = name;
            AddItem(cell, () =>
            {
                Phone.SendText(peer, ":" + pick + ":");
                View.Pop();
            }, null, "emote:" + name);
        }
    }
}
