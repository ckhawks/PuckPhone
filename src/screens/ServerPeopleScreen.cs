using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace PuckPhone;

// Everyone on the current server. Players with PuckPhone can be added with Enter;
// the rest are listed dimmed so it is clear who is missing the mod.
public class ServerPeopleScreen : PhoneScreen
{
    float nextLookup;

    public ServerPeopleScreen(PhoneRuntime phone) : base(phone)
    {
        Data.ServerPeopleLoaded = false;
        Phone.LookupServerPeople();
        nextLookup = Time.unscaledTime + 5f;
    }

    protected override void Build()
    {
        Header("On this server");
        ErrorLine();
        List();

        if (!GameWatcher.InGame)
        {
            Empty("Join a server to see who is here.");
            return;
        }
        List<Player> players = PlayerRegistry.GetPlayers()
            .Where(p => p != null && !p.IsBot && !p.IsLocalPlayer && !string.IsNullOrEmpty(p.SteamId))
            .ToList();
        if (players.Count == 0)
        {
            Empty("Nobody else is here.");
            return;
        }
        if (!Data.ServerPeopleLoaded)
        {
            Empty("Checking who has PuckPhone...");
            return;
        }

        List<Player> withPhone = players.Where(p => Data.ServerPeople.ContainsKey(p.SteamId)).OrderBy(p => p.Username, System.StringComparer.OrdinalIgnoreCase).ToList();
        List<Player> without = players.Where(p => !Data.ServerPeople.ContainsKey(p.SteamId)).OrderBy(p => p.Username, System.StringComparer.OrdinalIgnoreCase).ToList();

        foreach (Player player in withPhone)
        {
            Contact person = Data.ServerPeople[player.SteamId];
            string steamId = player.SteamId;
            string name = player.Username;
            bool added = Data.Contacts.ContainsKey(steamId);
            string trailing = added ? "Added" : Data.OutgoingRequests.ContainsKey(steamId) ? "Requested" : Data.IncomingRequests.ContainsKey(steamId) ? "Accept" : "Add";
            ListRow(Ui.Avatar(steamId, name, 36), name, person.Number, trailing, () =>
            {
                if (Data.Contacts.ContainsKey(steamId))
                {
                    View.Push(new ContactScreen(Phone, steamId));
                }
                else if (Data.IncomingRequests.ContainsKey(steamId))
                {
                    Phone.RespondToRequest(steamId, true);
                }
                else if (!Data.OutgoingRequests.ContainsKey(steamId))
                {
                    Phone.AddContact(person.Number);
                }
            }, steamId);
        }

        if (without.Count > 0)
        {
            Label title = Ui.Label("NO PUCKPHONE", 11, Ui.Muted, FontStyle.Bold);
            title.style.letterSpacing = 1;
            title.style.marginTop = 10;
            title.style.marginBottom = 4;
            title.style.marginLeft = 10;
            Scroll.Add(title);
            foreach (Player player in without)
            {
                VisualElement row = Ui.Row(10);
                Ui.Padding(row, 6, 10);
                row.style.opacity = 0.45f;
                row.Add(Ui.Avatar(player.SteamId, player.Username, 30));
                row.Add(Ui.Label(player.Username, 13, Ui.Text));
                Scroll.Add(row);
            }
        }
    }

    public override void Tick()
    {
        // People join and leave; refresh while the screen is open.
        if (Time.unscaledTime >= nextLookup)
        {
            nextLookup = Time.unscaledTime + 5f;
            Phone.LookupServerPeople();
        }
    }
}
