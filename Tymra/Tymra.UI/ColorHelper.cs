using System;

namespace Tymra.UI;

public static class ColorHelper
{
    public static Windows.UI.Color ParseHexColor(string? hex, byte defaultR = 0, byte defaultG = 120, byte defaultB = 212)
    {
        if (string.IsNullOrWhiteSpace(hex))
        {
            return Windows.UI.Color.FromArgb(255, defaultR, defaultG, defaultB);
        }

        string clean = hex.Trim().TrimStart('#');
        if (clean.Length is not (6 or 8))
        {
            return Windows.UI.Color.FromArgb(255, defaultR, defaultG, defaultB);
        }

        foreach (char c in clean)
        {
            if (!char.IsAsciiHexDigit(c))
            {
                return Windows.UI.Color.FromArgb(255, defaultR, defaultG, defaultB);
            }
        }

        try
        {
            if (clean.Length == 6)
            {
                byte r = Convert.ToByte(clean[..2], 16);
                byte g = Convert.ToByte(clean.Substring(2, 2), 16);
                byte b = Convert.ToByte(clean.Substring(4, 2), 16);
                return Windows.UI.Color.FromArgb(255, r, g, b);
            }
            if (clean.Length == 8)
            {
                byte a = Convert.ToByte(clean[..2], 16);
                byte r = Convert.ToByte(clean.Substring(2, 2), 16);
                byte g = Convert.ToByte(clean.Substring(4, 2), 16);
                byte b = Convert.ToByte(clean.Substring(6, 2), 16);
                return Windows.UI.Color.FromArgb(a, r, g, b);
            }
        }
        catch (Exception)
        {
            // Fall through to default color
        }

        return Windows.UI.Color.FromArgb(255, defaultR, defaultG, defaultB);
    }
}

