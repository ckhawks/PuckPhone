using UnityEngine;
using UnityEngine.UIElements;

namespace PuckPhone;

// T$ balance and recent transactions from puckstats. Read-only.
public class BankScreen : PhoneScreen
{
    public BankScreen(PhoneRuntime phone) : base(phone)
    {
        Phone.RequestBank();
    }

    protected override void Build()
    {
        Header("Bank");

        VisualElement card = Ui.Box();
        card.style.marginLeft = 12;
        card.style.marginRight = 12;
        card.style.marginBottom = 12;
        Ui.Padding(card, 18, 18);
        Ui.Radius(card, 18);
        card.style.backgroundImage = Textures.Vertical(Ui.Hex("#2fbf71"), Ui.Hex("#0f5c38"));
        Label caption = Ui.Label("BALANCE", 11, new Color(1, 1, 1, 0.75f), FontStyle.Bold);
        caption.style.letterSpacing = 1;
        card.Add(caption);
        BankInfo bank = Data.Bank;
        string amount = !bank.Loaded ? "..." : bank.Balance.HasValue ? "T$ " + bank.Balance.Value.ToString("N0") : "T$ 0";
        Label balance = Ui.Label(amount, 34, Color.white, FontStyle.Bold);
        balance.style.marginTop = 4;
        card.Add(balance);
        Label owner = Ui.Label(Data.MyName + "  ·  " + Data.MyNumber, 12, new Color(1, 1, 1, 0.8f));
        owner.style.marginTop = 6;
        card.Add(owner);
        Root.Add(card);

        List();
        if (!bank.Loaded)
        {
            Empty(Data.Connected ? "Loading..." : "No service");
            return;
        }
        if (bank.Transactions.Count == 0)
        {
            Empty("No transactions yet.");
            return;
        }
        SectionLabel("Recent");
        int i = 0;
        foreach (BankTransaction t in bank.Transactions)
        {
            string sign = t.Amount >= 0 ? "+" : "-";
            string when = t.At > 0 ? MessagesScreen.Ago(t.At) : "";
            string title = string.IsNullOrEmpty(t.Description) ? t.Type : t.Description;
            VisualElement row = ListRow(null, title, when, sign + "T$ " + System.Math.Abs(t.Amount).ToString("N0"), null, "t" + i++);
            Label trailing = row.Query<Label>().Last();
            trailing.style.color = t.Amount >= 0 ? Ui.Green : Ui.Red;
            trailing.style.fontSize = 13;
            trailing.style.unityFontStyleAndWeight = FontStyle.Bold;
        }
    }
}
