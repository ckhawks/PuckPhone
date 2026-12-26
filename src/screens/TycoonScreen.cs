using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.UIElements;

namespace PuckPhone;

// "Zam Tycoon": an idle game about running a rink empire. Enter on the Zamboni card resurfaces
// the ice for cash; the rows below buy things that earn on their own, even while the phone is
// down (income is credited from timestamps). Left/Right switch between buying 1, 10 or max.
public class TycoonScreen : PhoneScreen
{
    enum RowKind
    {
        Scrape,
        Shovel,
        Generator,
        Teaser,
        Prestige,
        Reset,
    }

    class RowRef
    {
        public RowKind Kind;
        public int Generator;
        public VisualElement Element;
        public Label Title;
        public Label Sub;
        public Label Cost;
        public Label Owned;
        public bool Selected;
    }

    static readonly string[] Headlines =
    {
        "Local beer leaguer insists he could have gone pro.",
        "Zamboni driver voted most attractive person in the building, again.",
        "Goalie seen talking to the posts. Posts decline to comment.",
        "Rink hot dog declared structurally sound by engineers.",
        "Gary the Walrus denies any involvement in missing pucks.",
        "Economists baffled as slush prices hit an all-time high.",
        "Man who called ice \"just frozen water\" banned from all rinks.",
        "Area dad still believes he can do a hockey stop.",
        "Report: nobody has ever cleaned the penalty box.",
        "Skate sharpener asks how you want them. Customer: \"sharp\".",
        "Zamboni completes a lap. Crowd goes absolutely feral.",
        "Scientists confirm the ice is, in fact, slippery.",
        "Beer league team celebrates first win since 2009 with nachos.",
        "Fan catches puck, immediately sells it to you for profit.",
    };

    static readonly int[] BuyModes = { 1, 10, 0 };

    const float GOLDEN_SECONDS = 8f;
    const float SAVE_EVERY = 10f;

    readonly IdleState state;
    readonly List<RowRef> rows = new List<RowRef>();
    readonly System.Random random = new System.Random();

    int buyMode;
    int shownCount = -1;
    Label balance;
    Label rate;
    Label banners;
    Label ticker;
    Label modePill;
    VisualElement scrapeCard;
    VisualElement zamboni;

    float nextRefresh;
    float nextHeadline;
    int headline;
    float savedAt;
    bool dirty;
    float goldenAt;
    float goldenUntil = -1;
    bool pulsing;
    float sellArmedUntil = -1;
    float resetArmedUntil = -1;
    string welcome;
    float welcomeUntil = -1;

    public TycoonScreen(PhoneRuntime phone) : base(phone)
    {
        state = Load();
        double away = (NowMs() - state.SavedAtMs) / 1000.0;
        double earned = Accrue();
        if (away > 60 && earned > 0)
        {
            welcome = $"Welcome back. In {IdleEconomy.FormatDuration(away)} away your rink made ${IdleEconomy.Format(earned)}.";
            welcomeUntil = Time.unscaledTime + 9f;
        }
        Save();
        headline = random.Next(Headlines.Length);
        goldenAt = Time.unscaledTime + 30f + (float)random.NextDouble() * 40f;
    }

    protected override void Build()
    {
        rows.Clear();

        VisualElement header = Ui.Row();
        header.style.justifyContent = Justify.SpaceBetween;
        Ui.Padding(header, 4, 16);
        header.Add(Ui.Label("Zam Tycoon", 22, Ui.Text, FontStyle.Bold));
        modePill = Ui.Label("", 11, Color.white, FontStyle.Bold);
        Ui.Padding(modePill, 3, 9);
        Ui.Radius(modePill, 10);
        modePill.style.backgroundColor = Ui.SurfaceRaised;
        header.Add(modePill);
        Root.Add(header);

        VisualElement card = Ui.Box();
        card.style.marginLeft = 12;
        card.style.marginRight = 12;
        card.style.marginTop = 4;
        Ui.Padding(card, 12, 16);
        Ui.Radius(card, 18);
        card.style.backgroundImage = Textures.Vertical(Ui.Hex("#3aa0ff"), Ui.Hex("#1b3fae"));
        balance = Ui.Label("", 30, Color.white, FontStyle.Bold);
        card.Add(balance);
        VisualElement line = Ui.Row(8);
        line.style.marginTop = 2;
        rate = Ui.Label("", 12, new Color(1, 1, 1, 0.85f), FontStyle.Bold);
        line.Add(rate);
        banners = Ui.Label("", 11, Ui.Amber, FontStyle.Bold);
        line.Add(banners);
        card.Add(line);
        Root.Add(card);

        // Two lines tall either way, so the list below doesn't jump as headlines change.
        ticker = Ui.Wrapped(Ui.Label("", 11, Ui.Muted));
        ticker.style.height = 28;
        ticker.style.unityTextAlign = TextAnchor.MiddleLeft;
        // Rebuilds keep showing the current headline instead of going blank until the next one.
        if (nextHeadline > 0)
        {
            ticker.text = "BREAKING  " + Headlines[headline];
        }
        ticker.style.marginLeft = 18;
        ticker.style.marginRight = 18;
        ticker.style.marginTop = 6;
        ticker.style.marginBottom = 6;
        Root.Add(ticker);

        BuildScrapeCard();

        List();
        ShovelRow();
        int highest = -1;
        for (int i = 0; i < IdleEconomy.Generators.Length; i++)
        {
            if (state.Owned[i] > 0)
            {
                highest = i;
            }
        }
        // Everything up to one past the best owned is for sale; the next one is a mystery.
        int shown = Math.Min(IdleEconomy.Generators.Length, Math.Max(highest + 2, 1));
        for (int i = 0; i < shown; i++)
        {
            GeneratorRow(i, false);
        }
        if (shown < IdleEconomy.Generators.Length)
        {
            GeneratorRow(shown, true);
        }
        shownCount = shown;
        if (IdleEconomy.BannersToClaim(state) > 0 || state.Banners > 0)
        {
            PrestigeRow();
        }
        ResetRow();
        Ui.ApplyGaps(Root);
        Refresh();
    }

    void BuildScrapeCard()
    {
        scrapeCard = Ui.Row(12);
        scrapeCard.style.marginLeft = 12;
        scrapeCard.style.marginRight = 12;
        scrapeCard.style.marginBottom = 6;
        Ui.Padding(scrapeCard, 10, 12);
        Ui.Radius(scrapeCard, 16);
        Ui.Border(scrapeCard, 2, new Color(1, 1, 1, 0));
        scrapeCard.style.backgroundColor = Ui.Surface;

        VisualElement tile = Ui.Box();
        Ui.Size(tile, 46, 46);
        Ui.Radius(tile, 12);
        tile.style.backgroundImage = Textures.Vertical(Ui.Hex("#5ee7df"), Ui.Hex("#2a9db8"));
        tile.style.alignItems = Align.Center;
        tile.style.justifyContent = Justify.Center;
        zamboni = Icons.Make(Glyph.Zamboni, 32, Color.white);
        tile.Add(zamboni);
        scrapeCard.Add(tile);

        VisualElement text = Ui.Box();
        text.style.flexGrow = 1;
        text.style.flexShrink = 1;
        Label title = Ui.Label("Resurface the ice", 15, Ui.Text, FontStyle.Bold);
        Label sub = Ui.Label("", 12, Ui.Muted);
        sub.style.marginTop = 2;
        text.Add(title);
        text.Add(sub);
        scrapeCard.Add(text);
        Root.Add(scrapeCard);

        RowRef row = new RowRef { Kind = RowKind.Scrape, Element = scrapeCard, Title = title, Sub = sub };
        rows.Add(row);
        AddItem(scrapeCard, Scrape, (element, on) =>
        {
            row.Selected = on;
            Ui.Border(element, 2, on ? Color.white : new Color(1, 1, 1, 0));
            Refresh();
        }, "scrape");
    }

    RowRef MakeRow(RowKind kind, int generator, string key, Action action, VisualElement lead)
    {
        VisualElement element = Ui.Row(10);
        Ui.Padding(element, 8, 10);
        Ui.Radius(element, 12);
        element.style.marginBottom = 2;
        element.Add(lead);

        VisualElement text = Ui.Box();
        text.style.flexGrow = 1;
        text.style.flexShrink = 1;
        text.style.minWidth = 0;
        Label title = Ui.Label("", 14, Ui.Text, FontStyle.Bold);
        Label sub = Ui.Wrapped(Ui.Label("", 11, Ui.Muted));
        sub.style.marginTop = 1;
        text.Add(title);
        text.Add(sub);
        element.Add(text);

        Label cost = Ui.Label("", 12, Ui.Muted, FontStyle.Bold);
        cost.style.flexShrink = 0;
        element.Add(cost);
        Scroll.Add(element);

        RowRef row = new RowRef { Kind = kind, Generator = generator, Element = element, Title = title, Sub = sub, Cost = cost };
        rows.Add(row);
        AddItem(element, action, (e, on) =>
        {
            row.Selected = on;
            e.style.backgroundColor = on ? Ui.Blue : new Color(0, 0, 0, 0);
            Refresh();
        }, key);
        return row;
    }

    static VisualElement Tile(string seed, Glyph? glyph, out Label count)
    {
        (Color top, Color bottom) = Ui.AvatarColors(seed);
        VisualElement tile = Ui.Box();
        Ui.Size(tile, 38, 38);
        Ui.Radius(tile, 10);
        tile.style.backgroundImage = Textures.Vertical(top, bottom);
        tile.style.alignItems = Align.Center;
        tile.style.justifyContent = Justify.Center;
        count = null;
        if (glyph.HasValue)
        {
            tile.Add(Icons.Make(glyph.Value, 22, Color.white));
        }
        else
        {
            count = Ui.Label("0", 14, Color.white, FontStyle.Bold);
            count.style.overflow = Overflow.Visible;
            tile.Add(count);
        }
        return tile;
    }

    void ShovelRow()
    {
        MakeRow(RowKind.Shovel, -1, "shovel", BuyShovel, Tile("shovel", Glyph.Plus, out _));
    }

    void GeneratorRow(int index, bool teaser)
    {
        IdleEconomy.Generator g = IdleEconomy.Generators[index];
        VisualElement tile = Tile(teaser ? "?" : g.Name, null, out Label count);
        if (teaser)
        {
            count.text = "?";
            tile.style.backgroundImage = Textures.Vertical(Ui.SurfaceRaised, Ui.Surface);
        }
        RowRef row = MakeRow(teaser ? RowKind.Teaser : RowKind.Generator, index, "g" + index, () => BuyGenerator(index), tile);
        row.Owned = teaser ? null : count;
    }

    void PrestigeRow()
    {
        MakeRow(RowKind.Prestige, -1, "prestige", Sell, Tile("banner", Glyph.Bank, out _));
    }

    void ResetRow()
    {
        MakeRow(RowKind.Reset, -1, "reset", ArmReset, Tile("reset", Glyph.Cross, out _));
    }

    // ---- Updating labels ----

    void Refresh()
    {
        if (balance == null)
        {
            return;
        }
        double total = IdleEconomy.TotalRate(state);
        balance.text = "$" + IdleEconomy.Format(state.Cash);
        rate.text = "+$" + IdleEconomy.Format(total, true) + " / sec";
        banners.text = state.Banners > 0 ? $"{IdleEconomy.Format(state.Banners)} banners  +{IdleEconomy.Format(state.Banners * 10.0)}%" : "";
        modePill.text = BuyModes[buyMode] == 0 ? "Buy MAX" : "Buy x" + BuyModes[buyMode];

        bool golden = GoldenActive;
        foreach (RowRef row in rows)
        {
            Color main = row.Selected && row.Kind != RowKind.Scrape ? Color.white : Ui.Text;
            Color muted = row.Selected && row.Kind != RowKind.Scrape ? new Color(1, 1, 1, 0.8f) : Ui.Muted;
            row.Title.style.color = main;
            row.Sub.style.color = muted;
            switch (row.Kind)
            {
                case RowKind.Scrape:
                    row.Title.text = golden ? "GOLDEN PUCK! Grab it!" : "Resurface the ice";
                    row.Title.style.color = golden ? Ui.Amber : Ui.Text;
                    row.Sub.text = golden ? "Enter before it slides away" : $"+${IdleEconomy.Format(IdleEconomy.ScrapeValue(state), true)} per lap  ·  {state.Scrapes:N0} laps";
                    scrapeCard.style.backgroundColor = golden ? new Color(0.35f, 0.27f, 0.05f, 1f) : Ui.Surface;
                    break;
                case RowKind.Shovel:
                    {
                        double cost = IdleEconomy.ShovelCost(state.ShovelLevel);
                        row.Title.text = state.ShovelLevel == 0 ? "Bigger Shovel" : $"Bigger Shovel  Lv {state.ShovelLevel}";
                        row.Sub.text = "Doubles what each lap pays.";
                        SetCost(row, cost, state.Cash >= cost);
                        break;
                    }
                case RowKind.Generator:
                    {
                        IdleEconomy.Generator g = IdleEconomy.Generators[row.Generator];
                        int owned = state.Owned[row.Generator];
                        int count = BuyCount(row.Generator);
                        double cost = IdleEconomy.CostOf(row.Generator, owned, Math.Max(1, count));
                        row.Title.text = g.Name;
                        int next = IdleEconomy.NextMilestone(owned);
                        string each = "$" + IdleEconomy.Format(g.BaseRate * IdleEconomy.MilestoneMultiplier(owned) * IdleEconomy.BannerMultiplier(state.Banners), true) + "/s each";
                        row.Sub.text = owned == 0 ? g.Flavor : next > 0 ? $"{each}  ·  2x at {next}" : each;
                        row.Owned.text = owned.ToString();
                        string amount = count > 1 ? $"x{count} " : "";
                        SetCost(row, cost, count > 0 && state.Cash >= cost, amount);
                        break;
                    }
                case RowKind.Teaser:
                    {
                        double cost = IdleEconomy.Cost(row.Generator, 0);
                        row.Title.text = "???";
                        row.Sub.text = "Buy the one above to find out.";
                        SetCost(row, cost, false);
                        break;
                    }
                case RowKind.Prestige:
                    {
                        int claim = IdleEconomy.BannersToClaim(state);
                        bool armed = Time.unscaledTime < sellArmedUntil;
                        row.Title.text = armed ? "Sure? Enter again to sell" : "Sell the Rink";
                        if (claim > 0)
                        {
                            row.Sub.text = $"Start over with +{IdleEconomy.Format(claim)} championship banners. Each one is +10% forever.";
                        }
                        else if (state.Banners >= IdleEconomy.MAX_BANNERS)
                        {
                            row.Sub.text = "You have won every banner there is.";
                        }
                        else
                        {
                            row.Sub.text = "Earn more to win a banner. Next one at $" + IdleEconomy.Format(Math.Pow(IdleEconomy.BannersEarned(state.Lifetime) + 1.0, 2) * IdleEconomy.BANNER_UNIT) + " all-time.";
                        }
                        row.Cost.text = claim > 0 ? "+" + IdleEconomy.Format(claim) : "";
                        row.Cost.style.color = row.Selected ? Color.white : Ui.Amber;
                        break;
                    }
                case RowKind.Reset:
                    {
                        if (!row.Selected)
                        {
                            resetArmedUntil = -1;
                        }
                        bool armed = Time.unscaledTime < resetArmedUntil;
                        row.Title.text = armed ? "Erase everything?" : "Start Over";
                        row.Sub.text = armed ? "Press Right to erase. This can't be undone." : "Erases it all, banners included.";
                        break;
                    }
            }
        }
    }

    void SetCost(RowRef row, double cost, bool affordable, string prefix = "")
    {
        row.Cost.text = prefix + "$" + IdleEconomy.Format(cost);
        row.Cost.style.color = row.Selected ? (affordable ? Color.white : new Color(1, 1, 1, 0.55f)) : affordable ? Ui.Green : Ui.Muted;
    }

    int BuyCount(int generator)
    {
        int mode = BuyModes[buyMode];
        if (mode == 0)
        {
            return IdleEconomy.MaxAffordable(generator, state.Owned[generator], state.Cash);
        }
        return mode;
    }

    bool GoldenActive => Time.unscaledTime < goldenUntil;

    // ---- Actions ----

    public override void Navigate(Nav direction)
    {
        // A different key from the one that asks, so mashing Enter can never erase a game.
        if (direction == Nav.Right && Time.unscaledTime < resetArmedUntil && FindRow(RowKind.Reset, -1)?.Selected == true)
        {
            ResetGame();
            return;
        }
        if (direction == Nav.Left || direction == Nav.Right)
        {
            resetArmedUntil = -1;
            buyMode = (buyMode + (direction == Nav.Right ? 1 : BuyModes.Length - 1)) % BuyModes.Length;
            Phone.Audio.Tap();
            Paint.Bump(modePill, 0.15f);
            Refresh();
            return;
        }
        base.Navigate(direction);
    }

    public override bool OnBack()
    {
        Accrue();
        Save();
        return false;
    }

    void Scrape()
    {
        Accrue();
        if (GoldenActive)
        {
            double prize = Math.Max(IdleEconomy.TotalRate(state) * 90, IdleEconomy.ScrapeValue(state) * 25);
            state.Earn(prize);
            goldenUntil = -1;
            Phone.Audio.Receive();
            Paint.Popup(scrapeCard, "+$" + IdleEconomy.Format(prize), new Vector2(150, 10), Ui.Amber, 18);
            Paint.Bump(balance, 0.2f);
        }
        else
        {
            double value = IdleEconomy.ScrapeValue(state);
            state.Earn(value);
            state.Scrapes++;
            Paint.Popup(scrapeCard, "+$" + IdleEconomy.Format(value, true), new Vector2(40 + (float)random.NextDouble() * 200, 8), Color.white, 14);
            Paint.Bump(zamboni, 0.2f);
        }
        dirty = true;
        Refresh();
    }

    void BuyShovel()
    {
        Accrue();
        double cost = IdleEconomy.ShovelCost(state.ShovelLevel);
        if (state.Cash < cost)
        {
            Deny();
            return;
        }
        state.Cash -= cost;
        state.ShovelLevel++;
        Bought(FindRow(RowKind.Shovel, -1), "Bigger!");
    }

    void BuyGenerator(int index)
    {
        Accrue();
        int owned = state.Owned[index];
        int count = BuyCount(index);
        double cost = IdleEconomy.CostOf(index, owned, count);
        if (count <= 0 || state.Cash < cost)
        {
            Deny();
            return;
        }
        state.Cash -= cost;
        state.Owned[index] += count;
        int before = IdleEconomy.NextMilestone(owned);
        bool milestone = before > 0 && state.Owned[index] >= before;
        RowRef row = FindRow(RowKind.Generator, index);
        Bought(row, milestone ? "2x SPEED!" : "+" + count);
        if (row?.Owned != null)
        {
            Paint.Bump(row.Owned, 0.35f);
        }
    }

    void Bought(RowRef row, string popup)
    {
        Phone.Audio.Send();
        if (row != null)
        {
            Paint.Popup(row.Element, popup, new Vector2(200, 6), Ui.Green, 14);
        }
        Save();
        // A first purchase unlocks the next row (and the teaser after it).
        if (ShownCountChanged())
        {
            Rebuild();
        }
        else
        {
            Refresh();
        }
    }

    bool ShownCountChanged()
    {
        int highest = -1;
        for (int i = 0; i < IdleEconomy.Generators.Length; i++)
        {
            if (state.Owned[i] > 0)
            {
                highest = i;
            }
        }
        bool prestigeShown = FindRow(RowKind.Prestige, -1) != null;
        bool prestigeWanted = IdleEconomy.BannersToClaim(state) > 0 || state.Banners > 0;
        return Math.Min(IdleEconomy.Generators.Length, Math.Max(highest + 2, 1)) != shownCount || prestigeShown != prestigeWanted;
    }

    void Sell()
    {
        if (IdleEconomy.BannersToClaim(state) <= 0)
        {
            Deny();
            return;
        }
        if (Time.unscaledTime >= sellArmedUntil)
        {
            sellArmedUntil = Time.unscaledTime + 3f;
            Refresh();
            return;
        }
        sellArmedUntil = -1;
        Accrue();
        IdleEconomy.Prestige(state);
        Phone.Audio.Receive();
        Save();
        Select(0);
        Rebuild();
    }

    void ArmReset()
    {
        resetArmedUntil = Time.unscaledTime + 5f;
        Refresh();
    }

    void ResetGame()
    {
        resetArmedUntil = -1;
        sellArmedUntil = -1;
        goldenUntil = -1;
        welcomeUntil = -1;
        // Keep the old game next to the save, in case someone regrets it and asks.
        Accrue();
        Save();
        try
        {
            File.Copy(SavePath, SavePath + ".bak", true);
        }
        catch (Exception e)
        {
            Plugin.LogError($"Could not back up Zam Tycoon before starting over: {e.Message}");
        }
        state.Reset(NowMs());
        Save();
        Phone.Audio.Receive();
        Select(0);
        Rebuild();
    }

    void Deny()
    {
        Phone.Audio.Back();
        RowRef row = rows.Find(r => r.Selected);
        if (row == null)
        {
            return;
        }
        // A short head shake: not enough money.
        var animation = row.Element.experimental.animation.Start(0f, 1f, 280, (target, t) =>
        {
            target.style.translate = new Translate(Mathf.Sin(t * Mathf.PI * 6) * 6f * (1f - t), 0);
        });
        animation.easingCurve = x => x;
    }

    RowRef FindRow(RowKind kind, int generator)
    {
        return rows.Find(r => r.Kind == kind && (generator < 0 || r.Generator == generator));
    }

    // ---- Per frame ----

    public override void Tick()
    {
        if (balance == null || balance.panel == null)
        {
            return;
        }
        float now = Time.unscaledTime;
        if (now >= nextRefresh)
        {
            nextRefresh = now + 0.1f;
            Accrue();
            if (ShownCountChanged())
            {
                Rebuild();
            }
            else
            {
                Refresh();
            }
        }
        if (welcomeUntil > now)
        {
            ticker.text = welcome;
            ticker.style.color = Ui.Amber;
        }
        else if (now >= nextHeadline)
        {
            nextHeadline = now + 7f;
            headline = (headline + 1) % Headlines.Length;
            ticker.text = "BREAKING  " + Headlines[headline];
            ticker.style.color = Ui.Muted;
            ticker.style.opacity = 0;
            ticker.experimental.animation.Start(0f, 1f, 400, (target, t) => target.style.opacity = t);
        }

        // A golden puck slides by now and then, only while you are looking.
        if (now >= goldenAt)
        {
            goldenAt = now + 60f + (float)random.NextDouble() * 90f;
            goldenUntil = now + GOLDEN_SECONDS;
            Phone.Audio.Receive();
        }
        if (GoldenActive)
        {
            float pulse = 1f + 0.03f * Mathf.Sin(now * 12f);
            scrapeCard.style.scale = new Scale(new Vector2(pulse, pulse));
            pulsing = true;
        }
        else if (pulsing)
        {
            scrapeCard.style.scale = new Scale(Vector2.one);
            pulsing = false;
            Refresh();
        }

        if (now - savedAt >= SAVE_EVERY || (dirty && now - savedAt >= 3f))
        {
            Save();
        }
    }

    // ---- Income and saving ----

    static long NowMs() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    // Credits income from the last credited moment up to now, whether or not the phone was open.
    double Accrue()
    {
        long now = NowMs();
        double seconds = (now - state.SavedAtMs) / 1000.0;
        double earned = 0;
        if (state.SavedAtMs > 0 && seconds > 0)
        {
            earned = IdleEconomy.OfflineEarnings(IdleEconomy.TotalRate(state), seconds);
            state.Earn(earned);
        }
        // A clock that went backwards just restarts the count.
        state.SavedAtMs = now;
        return earned;
    }

    static string SavePath => Path.Combine(PhoneConfig.Directory, "zam-tycoon.json");

    static IdleState Load()
    {
        try
        {
            if (File.Exists(SavePath))
            {
                IdleState loaded = JsonConvert.DeserializeObject<IdleState>(File.ReadAllText(SavePath));
                if (loaded != null)
                {
                    loaded.Normalize();
                    return loaded;
                }
            }
        }
        catch (Exception e)
        {
            Plugin.LogError($"Could not read Zam Tycoon save, starting over: {e.Message}");
            try
            {
                File.Copy(SavePath, SavePath + ".bad", true);
            }
            catch
            {
            }
        }
        IdleState fresh = new IdleState();
        fresh.SavedAtMs = NowMs();
        return fresh;
    }

    void Save()
    {
        savedAt = Time.unscaledTime;
        dirty = false;
        try
        {
            Directory.CreateDirectory(PhoneConfig.Directory);
            string temp = SavePath + ".tmp";
            File.WriteAllText(temp, JsonConvert.SerializeObject(state));
            if (File.Exists(SavePath))
            {
                File.Replace(temp, SavePath, null);
            }
            else
            {
                File.Move(temp, SavePath);
            }
        }
        catch (Exception e)
        {
            Plugin.LogError($"Could not save Zam Tycoon: {e.Message}");
        }
    }
}
