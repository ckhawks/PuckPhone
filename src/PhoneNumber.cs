using System.Text;

namespace PuckPhone;

// Numbers look like TRL-48217: a 2-4 letter area tag, a hyphen, 5 digits.
// Deliberately unlike a real phone number.
public static class PhoneNumber
{
    public const int DIGITS = 5;

    // Accepts "trl-48217", "TRL 48217" or "trl48217". Returns the canonical form, or null.
    public static string Normalize(string input)
    {
        if (string.IsNullOrEmpty(input))
        {
            return null;
        }
        StringBuilder letters = new StringBuilder();
        StringBuilder digits = new StringBuilder();
        foreach (char raw in input.Trim())
        {
            char c = char.ToUpperInvariant(raw);
            if (c >= 'A' && c <= 'Z')
            {
                if (digits.Length > 0)
                {
                    return null;
                }
                letters.Append(c);
            }
            else if (c >= '0' && c <= '9')
            {
                digits.Append(c);
            }
            else if (c != '-' && c != ' ')
            {
                return null;
            }
        }
        if (letters.Length < 2 || letters.Length > 4 || digits.Length != DIGITS)
        {
            return null;
        }
        return letters + "-" + digits;
    }

    public static string Tag(string number)
    {
        if (string.IsNullOrEmpty(number))
        {
            return "";
        }
        int dash = number.IndexOf('-');
        return dash > 0 ? number.Substring(0, dash) : "";
    }
}
