using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;

namespace SyTra.Windows.Services
{
    public static class ThemeService
    {
        private sealed record Palette(
            string AppBg,
            string CardBg,
            string SubCardBg,
            string Border,
            string Divider,
            string PrimaryText,
            string SecondaryText,
            string Accent,
            string AccentSoftBg,
            string Danger,
            string SecondaryBtnBg,
            string SecondaryBtnFg);

        private static readonly Dictionary<string, Palette> Palettes = new(StringComparer.OrdinalIgnoreCase)
        {
            ["Emerald Night"] = new("#071316", "#0D1E22", "#081417", "#1A3238", "#15282E", "#F1F5F9", "#6B8B94", "#00A878", "#0C2E26", "#F43F5E", "#13292F", "#D7E6EA"),
            ["White & Gold"] = new("#FAF8F5", "#FFFFFF", "#F4EFE6", "#E2D5BE", "#EAE0CE", "#1E1B16", "#7C705E", "#C59B27", "#F7EED3", "#DC2626", "#EFE7D8", "#3B3222"),
            ["Black & Gold"] = new("#09090B", "#121216", "#0D0D10", "#2A2518", "#221E14", "#FAF7F0", "#9E9175", "#D4A017", "#2B230B", "#F43F5E", "#1E1B14", "#FDE68A"),
            ["Nord Frost"] = new("#242933", "#2E3440", "#272C36", "#3B4252", "#353C4A", "#ECEFF4", "#94A3B8", "#4F98AD", "#233942", "#BF616A", "#3B4252", "#E5E9F0"),
            ["Catppuccin"] = new("#11111B", "#1E1E2E", "#181825", "#313244", "#28293A", "#CDD6F4", "#9399B2", "#8B5CF6", "#251E3E", "#F38BA8", "#313244", "#CDD6F4"),
            ["Tokyo Night"] = new("#13141C", "#1A1B26", "#16161E", "#292E42", "#222638", "#C0CAF5", "#787C99", "#4F7DF3", "#1D2847", "#F7768E", "#24283B", "#C0CAF5"),
            ["Royal Violet"] = new("#0E0A18", "#171126", "#110C1D", "#2D2148", "#231A38", "#F3EFFE", "#9B8AB8", "#8B5CF6", "#241744", "#F43F5E", "#221938", "#DDD6FE"),
            ["Crimson Carbon"] = new("#0B0B0D", "#151519", "#101014", "#2E1D21", "#24171B", "#F8FAFC", "#9A8A8E", "#E11D48", "#33101B", "#FB7185", "#24171B", "#FFE4E6"),
            ["Sage & Sand"] = new("#F3F2ED", "#FAF9F5", "#EAE8DF", "#D4D0C3", "#DFDCD0", "#232B24", "#657063", "#588157", "#DCE7DC", "#C94A4A", "#E0DDD2", "#2F3A2F"),
            ["Dark"] = new("#0F172A", "#1E293B", "#131C2E", "#334155", "#283548", "#F8FAFC", "#94A3B8", "#3B82F6", "#172554", "#EF4444", "#334155", "#E2E8F0"),
            ["Light"] = new("#F1F5F9", "#FFFFFF", "#F8FAFC", "#CBD5E1", "#E2E8F0", "#0F172A", "#64748B", "#2563EB", "#DBEAFE", "#E11D48", "#E2E8F0", "#1E293B"),
            ["Rose & Pearl"] = new("#FDF6F8", "#FFFFFF", "#F9ECF0", "#EAD2DA", "#F1DFE5", "#2D1B22", "#8A6A75", "#D9467A", "#FCE7F3", "#E11D48", "#F3DCE4", "#4A2532")
        };

        public static IReadOnlyList<string> ThemeNames { get; } = new[]
        {
            "White & Gold",
            "Black & Gold",
            "Emerald Night",
            "Nord Frost",
            "Catppuccin",
            "Tokyo Night",
            "Royal Violet",
            "Crimson Carbon",
            "Sage & Sand",
            "Dark",
            "Light",
            "Rose & Pearl"
        };

        public static void ApplyTheme(string? themeName)
        {
            if (string.IsNullOrWhiteSpace(themeName) || !Palettes.TryGetValue(themeName, out var p))
            {
                p = Palettes["Emerald Night"];
            }

            var dict = new ResourceDictionary();
            dict["AppBgBrush"] = CreateBrush(p.AppBg);
            dict["CardBgBrush"] = CreateBrush(p.CardBg);
            dict["SubCardBgBrush"] = CreateBrush(p.SubCardBg);
            dict["BorderBrushColor"] = CreateBrush(p.Border);
            dict["DividerBrushColor"] = CreateBrush(p.Divider);
            dict["PrimaryTextBrush"] = CreateBrush(p.PrimaryText);
            dict["SecondaryTextBrush"] = CreateBrush(p.SecondaryText);
            dict["AccentBrush"] = CreateBrush(p.Accent);
            dict["AccentSoftBgBrush"] = CreateBrush(p.AccentSoftBg);
            dict["DangerBrush"] = CreateBrush(p.Danger);
            dict["SecondaryBtnBgBrush"] = CreateBrush(p.SecondaryBtnBg);
            dict["SecondaryBtnFgBrush"] = CreateBrush(p.SecondaryBtnFg);

            var merged = Application.Current.Resources.MergedDictionaries;
            if (merged.Count > 0)
                merged[0] = dict;
            else
                merged.Add(dict);
        }

        private static SolidColorBrush CreateBrush(string hex)
        {
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            brush.Freeze();
            return brush;
        }
    }
}