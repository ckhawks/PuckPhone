using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace PuckPhone;

// "amazin", a shopping app parody for browsing Workshop reskin packs. Read-only: the listings,
// stars and counts come from puckstats, every pack is free, and Buy Now opens its Workshop page.
public static class ShopUi
{
    public static readonly Color Navy = Ui.Hex("#131921");
    public static readonly Color NavyLight = Ui.Hex("#232f3e");
    public static readonly Color Strip = Ui.Hex("#37475a");
    public static readonly Color Orange = Ui.Hex("#ff9900");
    public static readonly Color Yellow = Ui.Hex("#ffd814");
    public static readonly Color Page = Ui.Hex("#eaeded");
    public static readonly Color Card = Color.white;
    public static readonly Color Ink = Ui.Hex("#0f1111");
    public static readonly Color Gray = Ui.Hex("#565959");
    public static readonly Color Price = Ui.Hex("#b12704");
    public static readonly Color Link = Ui.Hex("#007185");
    public static readonly Color Star = Ui.Hex("#ffa41c");
    public static readonly Color Prime = Ui.Hex("#00a8e1");
    public static readonly Color InStock = Ui.Hex("#007600");

    public static int CartCount;
    static int jokeIndex;

    static readonly string[] cartJokes =
    {
        "Added to cart. Checkout is the Steam Workshop, and it's free.",
        "Added to cart. Your cart is now heavier than your stick.",
        "Added. Free shipping: it teleports into your locker.",
        "Added to cart. Estimated delivery: next time you load in.",
        "Added. Customers who bought this also forgot to backcheck.",
    };

    public static string CartJoke() => cartJokes[jokeIndex++ % cartJokes.Length];

    static int Hash(string text)
    {
        int hash = 23;
        foreach (char c in text ?? "")
        {
            hash = hash * 31 + c;
        }
        return Math.Abs(hash);
    }

    // Workshop packs are free. The struck-through list price is fake but stable: bigger packs
    // "used to" cost more.
    public static float PriceOf(ShopPack pack)
    {
        return 0f;
    }

    public static float ListPriceOf(ShopPack pack)
    {
        int count = Mathf.Max(1, pack.SkinCount);
        return Mathf.Floor(6 + Mathf.Sqrt(count) * 6 + Hash(pack.WorkshopId) % 12) + 0.99f;
    }

    // The pack's Workshop page, in the Steam overlay when it is on, else in the Steam client.
    public static void OpenWorkshop(string workshopId)
    {
        string url = "https://steamcommunity.com/sharedfiles/filedetails/?id=" + workshopId;
        try
        {
            if (Steamworks.SteamUtils.IsOverlayEnabled())
            {
                Steamworks.SteamFriends.ActivateGameOverlayToWebPage(url);
                return;
            }
        }
        catch (Exception e)
        {
            Plugin.LogError($"Steam overlay: {e.Message}");
        }
        Application.OpenURL("steam://url/CommunityFilePage/" + workshopId);
    }

    public static string Money(float amount) => "T$ " + amount.ToString("N2");

    // Stars from real data: Workshop subscriptions set the base, and a pack that people are
    // still equipping lately (recent vs lifetime equips) gets a bump.
    public static float Rating(ShopPack pack)
    {
        float popularity = Mathf.Clamp01(Mathf.Log10(pack.Subscriptions + 1) / 4.3f);
        float freshness = pack.LifetimeEquips > 0 ? Mathf.Clamp01(pack.RecentEquips / (float)pack.LifetimeEquips) : 0f;
        float rating = 2.6f + 1.9f * popularity + 0.5f * freshness;
        return Mathf.Round(Mathf.Clamp(rating, 1f, 5f) * 10f) / 10f;
    }

    public static VisualElement Stars(float rating, float size)
    {
        VisualElement row = Ui.Row(1);
        for (int i = 0; i < 5; i++)
        {
            float fill = Mathf.Clamp01(rating - i);
            VisualElement cell = Ui.Box();
            Ui.Size(cell, size, size);
            cell.Add(StarShape(size, Ui.Hex("#d5d9d9")));
            VisualElement clip = Ui.Abs(Ui.Box(), top: 0, left: 0, bottom: 0);
            clip.style.width = size * fill;
            clip.style.overflow = Overflow.Hidden;
            clip.Add(StarShape(size, Star));
            cell.Add(clip);
            row.Add(cell);
        }
        Ui.ApplyGaps(row);
        return row;
    }

    static VisualElement StarShape(float size, Color color)
    {
        VisualElement star = Ui.Box();
        Ui.Size(star, size, size);
        star.generateVisualContent += context =>
        {
            Painter2D p = context.painter2D;
            p.fillColor = color;
            p.BeginPath();
            float r = size * 0.5f;
            Vector2 c = new Vector2(r, r * 1.05f);
            for (int k = 0; k < 10; k++)
            {
                float radius = k % 2 == 0 ? r : r * 0.45f;
                float angle = -Mathf.PI / 2 + k * Mathf.PI / 5;
                Vector2 point = c + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
                if (k == 0)
                {
                    p.MoveTo(point);
                }
                else
                {
                    p.LineTo(point);
                }
            }
            p.ClosePath();
            p.Fill();
        };
        return star;
    }

    // The brand: lowercase wordmark with the orange smile under it.
    public static VisualElement Logo(float size)
    {
        VisualElement logo = Ui.Box();
        logo.Add(Ui.Label("amazin", size, Color.white, FontStyle.Bold));
        VisualElement smile = Ui.Box();
        Ui.Size(smile, size * 2.6f, size * 0.4f);
        smile.style.marginTop = -size * 0.15f;
        smile.style.marginLeft = size * 0.3f;
        smile.generateVisualContent += context =>
        {
            Painter2D p = context.painter2D;
            float w = size * 2.6f;
            float h = size * 0.4f;
            p.strokeColor = Orange;
            p.lineWidth = Mathf.Max(1.5f, size * 0.11f);
            p.lineCap = LineCap.Round;
            p.BeginPath();
            p.MoveTo(new Vector2(w * 0.05f, h * 0.2f));
            p.QuadraticCurveTo(new Vector2(w * 0.5f, h * 1.1f), new Vector2(w * 0.88f, h * 0.25f));
            p.Stroke();
            p.BeginPath();
            p.MoveTo(new Vector2(w * 0.8f, h * 0.05f));
            p.LineTo(new Vector2(w * 0.9f, h * 0.22f));
            p.LineTo(new Vector2(w * 0.76f, h * 0.42f));
            p.Stroke();
        };
        logo.Add(smile);
        return logo;
    }

    // Product photo, or a gray box with a puck while it loads (or if it can't be decoded).
    public static VisualElement Photo(PhoneRuntime phone, ShopPack pack, float width, float height, int pixels)
    {
        VisualElement photo = Ui.Box();
        Ui.Size(photo, width, height);
        Ui.Radius(photo, 6);
        photo.style.overflow = Overflow.Hidden;
        photo.style.backgroundColor = Ui.Hex("#f3f3f3");
        photo.style.alignItems = Align.Center;
        photo.style.justifyContent = Justify.Center;
        Texture2D image = ReskinShop.Image(phone, pack.PreviewUrl, pixels);
        if (image != null)
        {
            photo.style.backgroundImage = new StyleBackground(image);
            photo.style.backgroundSize = new BackgroundSize(BackgroundSizeType.Contain);
        }
        else
        {
            VisualElement puck = Ui.Box();
            Ui.Size(puck, width * 0.4f, width * 0.16f);
            Ui.Radius(puck, width * 0.08f);
            puck.style.backgroundColor = Ui.Hex("#c8c8c8");
            photo.Add(puck);
        }
        return photo;
    }

    public static VisualElement PrimeBadge()
    {
        VisualElement row = Ui.Row();
        row.Add(Ui.Label("puck", 10, Orange, FontStyle.Bold));
        row.Add(Ui.Label("prime", 10, Prime, FontStyle.Italic));
        return row;
    }

    // Navy bar that runs under the status bar, with the logo and cart.
    public static VisualElement TopBar(string under)
    {
        VisualElement bar = Ui.Box();
        bar.style.backgroundImage = Textures.Vertical(NavyLight, Navy);
        // Pull up under the status bar so the navy reaches the top of the screen.
        bar.style.marginTop = -PhoneShape.Current.StatusHeight;
        bar.style.paddingTop = PhoneShape.Current.StatusHeight;
        bar.style.paddingLeft = 12;
        bar.style.paddingRight = 12;
        bar.style.paddingBottom = 8;
        VisualElement row = Ui.Row();
        row.style.justifyContent = Justify.SpaceBetween;
        row.Add(Logo(20));
        VisualElement cart = Ui.Row(4);
        cart.Add(Ui.Label("Cart", 12, Color.white, FontStyle.Bold));
        VisualElement count = Ui.Box();
        Ui.Padding(count, 1, 6);
        Ui.Radius(count, 8);
        count.style.backgroundColor = Orange;
        count.Add(Ui.Label(CartCount.ToString(), 11, Navy, FontStyle.Bold));
        cart.Add(count);
        row.Add(cart);
        bar.Add(row);
        if (!string.IsNullOrEmpty(under))
        {
            VisualElement search = Ui.Row(6);
            search.style.marginTop = 6;
            search.style.height = 28;
            Ui.Padding(search, 0, 10);
            Ui.Radius(search, 8);
            search.style.backgroundColor = Color.white;
            search.Add(Ui.Label(under, 12, Gray));
            bar.Add(search);
        }
        return bar;
    }

    public static string TypeName(string type)
    {
        switch (type)
        {
            case "stick_attacker":
                return "Skater stick";
            case "stick_goalie":
                return "Goalie stick";
            case "net":
                return "Net";
            case "puck":
                return "Puck";
            case "rink_ice":
                return "Ice";
            case "jersey_torso":
                return "Jersey";
            case "jersey_groin":
                return "Pants";
            case "legpad":
                return "Leg pads";
            case "helmet":
                return "Helmet";
            case "goalie_mask":
                return "Goalie mask";
            case "tape_attacker_blade":
            case "tape_attacker_shaft":
            case "tape_goalie_blade":
            case "tape_goalie_shaft":
                return "Tape";
            default:
                return string.IsNullOrEmpty(type) ? "Reskin" : type;
        }
    }

    // White card with an orange outline when selected.
    public static void CardHighlight(VisualElement element, bool on)
    {
        Ui.Border(element, 2, on ? Orange : new Color(0, 0, 0, 0));
    }
}

public class ShopScreen : PhoneScreen
{
    static readonly string[] departments =
    {
        "Best Sellers",
        "Trending",
        "New Releases",
        "Most Wished For",
    };
    static int department;

    public ShopScreen(PhoneRuntime phone) : base(phone)
    {
        Phone.RequestBank();
    }

    public override Color? StatusBarColor => Color.white;

    protected override void Build()
    {
        Root.style.backgroundColor = ShopUi.Page;
        Root.Add(ShopUi.TopBar("Search Puck reskins"));

        VisualElement deliver = Ui.Row();
        Ui.Padding(deliver, 5, 12);
        deliver.style.backgroundColor = ShopUi.Strip;
        string balance = Data.Bank.Loaded && Data.Bank.Balance.HasValue ? "  ·  Balance " + ShopUi.Money((float)Data.Bank.Balance.Value) : "";
        deliver.Add(Ui.Label("Deliver to " + Ui.Shorten(Data.MyName, 14) + balance, 10, Color.white));
        Root.Add(deliver);

        // Departments: Left/Right flips through them.
        VisualElement tabs = Ui.Row();
        tabs.style.justifyContent = Justify.SpaceBetween;
        Ui.Padding(tabs, 7, 12);
        tabs.style.backgroundColor = Color.white;
        Label left = Ui.Label("‹", 16, ShopUi.Gray, FontStyle.Bold);
        Label right = Ui.Label("›", 16, ShopUi.Gray, FontStyle.Bold);
        Label title = Ui.Label(departments[department] + " in Reskins", 13, ShopUi.Ink, FontStyle.Bold);
        tabs.Add(left);
        tabs.Add(title);
        tabs.Add(right);
        Root.Add(tabs);

        List();
        Scroll.contentContainer.style.paddingTop = 6;
        string sort = ReskinShop.Sorts[department];
        List<ShopPack> packs = ReskinShop.List(Phone, sort);
        if (packs == null)
        {
            Status("Loading deals...");
            return;
        }
        if (packs.Count == 0)
        {
            Status(ReskinShop.LastError != "" ? ReskinShop.LastError : "Nothing in stock.");
            return;
        }
        for (int i = 0; i < packs.Count; i++)
        {
            Product(packs[i], i);
        }
    }

    void Status(string text)
    {
        Label label = Ui.Wrapped(Ui.Label(text, 13, ShopUi.Gray));
        label.style.unityTextAlign = TextAnchor.MiddleCenter;
        label.style.marginTop = 40;
        Scroll.Add(label);
    }

    void Product(ShopPack pack, int rank)
    {
        VisualElement card = Ui.Row(10);
        card.style.alignItems = Align.FlexStart;
        Ui.Padding(card, 8, 8);
        Ui.Radius(card, 8);
        card.style.marginBottom = 6;
        card.style.backgroundColor = ShopUi.Card;
        card.Add(ShopUi.Photo(Phone, pack, 76, 76, 160));

        VisualElement text = Ui.Box();
        text.style.flexGrow = 1;
        text.style.flexShrink = 1;
        text.style.minWidth = 0;
        if (rank == 0 && department == 0)
        {
            VisualElement badge = Ui.Box();
            badge.style.alignSelf = Align.FlexStart;
            Ui.Padding(badge, 1, 5);
            Ui.Radius(badge, 2);
            badge.style.backgroundColor = Ui.Hex("#e47911");
            badge.style.marginBottom = 2;
            badge.Add(Ui.Label("#1 Best Seller", 9, Color.white, FontStyle.Bold));
            text.Add(badge);
        }
        Label name = Ui.Wrapped(Ui.Label(pack.Name, 13, ShopUi.Ink));
        name.style.maxHeight = 34;
        text.Add(name);

        VisualElement rating = Ui.Row(4);
        rating.style.marginTop = 2;
        float stars = ShopUi.Rating(pack);
        rating.Add(Ui.Label(stars.ToString("0.0"), 10, ShopUi.Ink));
        rating.Add(ShopUi.Stars(stars, 10));
        rating.Add(Ui.Label("(" + pack.Subscriptions.ToString("N0") + ")", 10, ShopUi.Link));
        text.Add(rating);

        VisualElement price = Ui.Row(5);
        price.style.marginTop = 2;
        price.Add(Ui.Label(ShopUi.Money(ShopUi.PriceOf(pack)), 15, ShopUi.Ink, FontStyle.Bold));
        Label list = Ui.Label("<s>" + ShopUi.Money(ShopUi.ListPriceOf(pack)) + "</s>", 10, ShopUi.Gray);
        list.enableRichText = true;
        price.Add(list);
        text.Add(price);

        VisualElement prime = Ui.Row(5);
        prime.Add(ShopUi.PrimeBadge());
        prime.Add(Ui.Label(pack.SkinCount + " items", 10, ShopUi.Gray));
        text.Add(prime);
        card.Add(text);

        Scroll.Add(card);
        string id = pack.WorkshopId;
        AddItem(card, () => View.Push(new ShopPackScreen(Phone, id)), ShopUi.CardHighlight, "pack:" + id);
    }

    public override void Navigate(Nav direction)
    {
        if (direction == Nav.Left || direction == Nav.Right)
        {
            department = (department + (direction == Nav.Right ? 1 : departments.Length - 1)) % departments.Length;
            Phone.Audio.Tap();
            Select(0);
            Rebuild();
            return;
        }
        base.Navigate(direction);
    }
}

public class ShopPackScreen : PhoneScreen
{
    readonly string workshopId;
    string toastText = "";
    float toastUntil;
    VisualElement toast;

    public ShopPackScreen(PhoneRuntime phone, string workshopId) : base(phone)
    {
        this.workshopId = workshopId;
    }

    public override Color? StatusBarColor => Color.white;

    protected override void Build()
    {
        Root.style.backgroundColor = Color.white;
        Root.Add(ShopUi.TopBar(null));
        List();
        Scroll.contentContainer.style.paddingLeft = 12;
        Scroll.contentContainer.style.paddingRight = 12;
        Scroll.contentContainer.style.paddingTop = 8;

        ShopPack pack = ReskinShop.Detail(Phone, workshopId) ?? ReskinShop.Known(workshopId);
        if (pack == null)
        {
            Label loading = Ui.Label("Loading...", 13, ShopUi.Gray);
            loading.style.marginTop = 40;
            loading.style.alignSelf = Align.Center;
            Scroll.Add(loading);
            return;
        }

        string store = string.IsNullOrEmpty(pack.CreatorName) ? "Visit the Workshop store" : "Visit the " + pack.CreatorName + " Store";
        Scroll.Add(Ui.Label(store, 11, ShopUi.Link));
        Label name = Ui.Wrapped(Ui.Label(pack.Name, 16, ShopUi.Ink, FontStyle.Bold));
        name.style.marginTop = 2;
        Scroll.Add(name);
        VisualElement rating = Ui.Row(4);
        rating.style.marginTop = 3;
        float stars = ShopUi.Rating(pack);
        rating.Add(Ui.Label(stars.ToString("0.0"), 11, ShopUi.Ink));
        rating.Add(ShopUi.Stars(stars, 12));
        rating.Add(Ui.Label(pack.Subscriptions.ToString("N0") + " ratings", 11, ShopUi.Link));
        Scroll.Add(rating);

        VisualElement photo = ShopUi.Photo(Phone, pack, View.ScreenWidth - 24, Mathf.Min(190, (View.ScreenWidth - 24) * 0.75f), 400);
        photo.style.marginTop = 8;
        photo.style.marginBottom = 8;
        Scroll.Add(photo);

        float price = ShopUi.PriceOf(pack);
        float listPrice = ShopUi.ListPriceOf(pack);
        VisualElement priceRow = Ui.Row(8);
        int off = listPrice > 0 ? Mathf.RoundToInt((1f - price / listPrice) * 100f) : 100;
        priceRow.Add(Ui.Label("-" + off + "%", 18, ShopUi.Price));
        priceRow.Add(Ui.Label(ShopUi.Money(price), 20, ShopUi.Ink, FontStyle.Bold));
        Scroll.Add(priceRow);
        Label list = Ui.Label("List Price: <s>" + ShopUi.Money(listPrice) + "</s>", 10, ShopUi.Gray);
        list.enableRichText = true;
        Scroll.Add(list);
        VisualElement prime = Ui.Row(6);
        prime.style.marginTop = 4;
        prime.Add(ShopUi.PrimeBadge());
        prime.Add(Ui.Label("FREE Returns (it was free)", 10, ShopUi.Gray));
        Scroll.Add(prime);
        Label stock = Ui.Label("In Stock. Ships via Steam Workshop.", 12, ShopUi.InStock, FontStyle.Bold);
        stock.style.marginTop = 6;
        Scroll.Add(stock);

        Button("Add to Cart", ShopUi.Yellow, () =>
        {
            ShopUi.CartCount++;
            Toast(ShopUi.CartJoke());
        });
        string buyId = pack.WorkshopId;
        Button("Buy Now", ShopUi.Orange, () =>
        {
            Toast("Checking out on the Steam Workshop...");
            ShopUi.OpenWorkshop(buyId);
        });

        Heading("About this item");
        Bullet((pack.SkinCount > 0 ? pack.SkinCount.ToString() : "Some") + " reskins in one pack");
        if (pack.Skins != null && pack.Skins.Count > 0)
        {
            IEnumerable<string> kinds = pack.Skins.GroupBy(s => ShopUi.TypeName(s.Type)).OrderByDescending(g => g.Count()).Take(4).Select(g => g.Count() + " " + g.Key.ToLowerInvariant());
            Bullet("Includes " + string.Join(", ", kinds));
        }
        Bullet(pack.Subscriptions.ToString("N0") + " Workshop subscribers, " + pack.Favorites.ToString("N0") + " favorites");
        if (pack.LifetimeEquips > 0)
        {
            Bullet("Equipped " + pack.LifetimeEquips.ToString("N0") + " times by players with ToasterReskinLoader");
        }
        if (pack.Updated.HasValue)
        {
            Bullet("Last updated " + pack.Updated.Value.ToString("MMM d, yyyy"));
        }
        Bullet("To get it: subscribe on the Steam Workshop (item " + pack.WorkshopId + "), then pick it in ToasterReskinLoader");

        if (pack.Skins != null && pack.Skins.Count > 0)
        {
            Heading("Most popular in this pack");
            foreach (ShopSkin skin in pack.Skins.Take(6))
            {
                VisualElement row = Ui.Row(8);
                row.style.marginBottom = 4;
                VisualElement chip = Ui.Box();
                Ui.Padding(chip, 1, 5);
                Ui.Radius(chip, 3);
                chip.style.backgroundColor = Ui.Hex("#f0f2f2");
                chip.Add(Ui.Label(ShopUi.TypeName(skin.Type), 9, ShopUi.Gray, FontStyle.Bold));
                row.Add(chip);
                Label skinName = Ui.Label(skin.Name, 12, ShopUi.Ink);
                skinName.style.flexGrow = 1;
                skinName.style.flexShrink = 1;
                row.Add(skinName);
                if (skin.LifetimeEquips > 0)
                {
                    row.Add(Ui.Label(skin.LifetimeEquips.ToString("N0") + " worn", 10, ShopUi.Gray));
                }
                Scroll.Add(row);
            }
        }

        if (pack.AlsoBought != null && pack.AlsoBought.Count > 0)
        {
            Heading("Customers who wore this also wore");
            foreach (ShopPack other in pack.AlsoBought.Take(5))
            {
                VisualElement card = Ui.Row(10);
                Ui.Padding(card, 6, 6);
                Ui.Radius(card, 8);
                card.style.marginBottom = 4;
                card.style.backgroundColor = ShopUi.Page;
                card.Add(ShopUi.Photo(Phone, other, 44, 44, 120));
                VisualElement text = Ui.Box();
                text.style.flexShrink = 1;
                text.style.minWidth = 0;
                text.Add(Ui.Wrapped(Ui.Label(other.Name ?? "A pack", 12, ShopUi.Link)));
                if (other.Subscriptions > 0)
                {
                    text.Add(ShopUi.Stars(ShopUi.Rating(other), 9));
                    text.Add(Ui.Label(ShopUi.Money(ShopUi.PriceOf(other)), 12, ShopUi.Ink, FontStyle.Bold));
                }
                card.Add(text);
                Scroll.Add(card);
                string otherId = other.WorkshopId;
                AddItem(card, () => View.Push(new ShopPackScreen(Phone, otherId)), ShopUi.CardHighlight, "also:" + otherId);
            }
        }

        // Toast over the bottom of the page.
        toast = Ui.Abs(Ui.Box(), left: 12, right: 12, bottom: 22);
        Ui.Padding(toast, 9, 12);
        Ui.Radius(toast, 10);
        toast.style.backgroundColor = new Color(0.07f, 0.1f, 0.13f, 0.95f);
        toast.Add(Ui.Wrapped(Ui.Label(toastText, 12, Color.white)));
        toast.style.display = Time.unscaledTime < toastUntil ? DisplayStyle.Flex : DisplayStyle.None;
        Root.Add(toast);
    }

    void Button(string text, Color color, Action action)
    {
        VisualElement button = Ui.Box();
        button.style.height = 34;
        button.style.marginTop = 8;
        Ui.Radius(button, 17);
        button.style.backgroundColor = color;
        button.style.alignItems = Align.Center;
        button.style.justifyContent = Justify.Center;
        button.Add(Ui.Label(text, 13, ShopUi.Ink));
        Scroll.Add(button);
        AddItem(button, action, (element, on) => Ui.Border(element, 2, on ? ShopUi.Link : new Color(0, 0, 0, 0)), "button:" + text);
    }

    void Heading(string text)
    {
        Label label = Ui.Label(text, 14, ShopUi.Ink, FontStyle.Bold);
        label.style.marginTop = 14;
        label.style.marginBottom = 5;
        Scroll.Add(label);
    }

    void Bullet(string text)
    {
        VisualElement row = Ui.Row(6);
        row.style.alignItems = Align.FlexStart;
        row.style.marginBottom = 3;
        VisualElement dot = Ui.Box();
        Ui.Size(dot, 4, 4);
        Ui.Radius(dot, 2);
        dot.style.marginTop = 6;
        dot.style.backgroundColor = ShopUi.Ink;
        row.Add(dot);
        Label body = Ui.Wrapped(Ui.Label(text, 11, ShopUi.Ink));
        body.style.flexShrink = 1;
        row.Add(body);
        Scroll.Add(row);
    }

    void Toast(string text)
    {
        toastText = text;
        toastUntil = Time.unscaledTime + 3f;
        Rebuild();
    }

    public override void Tick()
    {
        if (toast != null && toast.resolvedStyle.display == DisplayStyle.Flex && Time.unscaledTime >= toastUntil)
        {
            toast.style.display = DisplayStyle.None;
        }
    }
}
