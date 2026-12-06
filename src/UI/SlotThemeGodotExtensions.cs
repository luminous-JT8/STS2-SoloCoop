using Godot;

namespace SoloCoop.UI;

internal static class SlotThemeGodotExtensions
{
    public static Color ToGodotColor(this RgbColor rgb, float alpha = 1f)
    {
        return new Color(rgb.RFloat, rgb.GFloat, rgb.BFloat, alpha);
    }
}
