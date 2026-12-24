using System;
using System.Globalization;
using System.Numerics;

namespace NaviFantasy;

/// <summary>The fairy's colour as text: "#RRGGBB". Blank = her original art.</summary>
public static class FairyColor
{
    /// <summary>The colour of the original art, shown by the picker while no other one is chosen.</summary>
    public const string Original = "#94EBFF";

    /// <summary>Reads "#RRGGBB" or "RRGGBB" into components from 0 to 1.</summary>
    public static bool TryParse(string? text, out Vector3 color)
    {
        color = Vector3.One;
        var hex = text?.Trim().TrimStart('#');
        if (hex is not { Length: 6 } || !uint.TryParse(hex, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var value))
            return false;

        color = new Vector3((value >> 16) & 0xFF, (value >> 8) & 0xFF, value & 0xFF) / 255f;
        return true;
    }

    public static string ToHex(int r, int g, int b)
        => $"#{Math.Clamp(r, 0, 255):X2}{Math.Clamp(g, 0, 255):X2}{Math.Clamp(b, 0, 255):X2}";
}
