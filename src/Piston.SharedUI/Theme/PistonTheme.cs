using MudBlazor;

namespace Piston.SharedUI.Theme;

/// <summary>
/// Piston look: plain black and white, in the style of Apple's system colours.
/// Light mode is black text on white; dark mode is white text on true black.
/// Every status uses a shade of grey; only errors keep a red so a failure is never missed.
/// </summary>
public static class PistonTheme
{
    public const string Ink = "#1D1D1F";
    public const string Paper = "#F5F5F7";

    private static readonly string[] FontStack =
        ["-apple-system", "BlinkMacSystemFont", "SF Pro Text", "Inter", "Segoe UI Variable Text", "Segoe UI", "Helvetica Neue", "Arial", "sans-serif"];

    /// <summary>Grey shades for charts, darkest first (one per series).</summary>
    public static readonly string[] ChartGreys = ["#1D1D1F", "#636366", "#8E8E93", "#AEAEB2", "#C7C7CC", "#48484A", "#D1D1D6"];

    /// <summary>The same idea for dark mode: lightest first so every bar shows on black.</summary>
    public static readonly string[] ChartGreysDark = ["#F5F5F7", "#AEAEB2", "#8E8E93", "#636366", "#D1D1D6", "#48484A", "#C7C7CC"];

    public static MudTheme Create() => new()
    {
        PaletteLight = new PaletteLight
        {
            Black = "#000000",
            White = "#FFFFFF",
            Primary = Ink,
            PrimaryContrastText = "#FFFFFF",
            Secondary = "#6E6E73",
            SecondaryContrastText = "#FFFFFF",
            Tertiary = "#48484A",
            TertiaryContrastText = "#FFFFFF",
            Info = "#636366",
            InfoContrastText = "#FFFFFF",
            Success = "#1D1D1F",
            SuccessContrastText = "#FFFFFF",
            Warning = "#8E8E93",
            WarningContrastText = "#FFFFFF",
            Error = "#D70015",
            ErrorContrastText = "#FFFFFF",
            Dark = "#000000",
            DarkContrastText = "#FFFFFF",
            Background = Paper,
            BackgroundGray = "#EBEBF0",
            Surface = "#FFFFFF",
            AppbarBackground = "rgba(255,255,255,0.85)",
            AppbarText = Ink,
            DrawerBackground = "#FBFBFD",
            DrawerText = Ink,
            DrawerIcon = "#6E6E73",
            TextPrimary = Ink,
            TextSecondary = "#6E6E73",
            TextDisabled = "#AEAEB2",
            ActionDefault = "#6E6E73",
            ActionDisabled = "#C7C7CC",
            ActionDisabledBackground = "#EBEBF0",
            LinesDefault = "#E5E5EA",
            LinesInputs = "#D1D1D6",
            TableLines = "#E5E5EA",
            TableStriped = "#FAFAFA",
            TableHover = "#F2F2F7",
            Divider = "#E5E5EA",
            DividerLight = "#F2F2F7",
            OverlayLight = "rgba(255,255,255,0.6)",
        },
        PaletteDark = new PaletteDark
        {
            Black = "#000000",
            White = "#FFFFFF",
            Primary = "#F5F5F7",
            PrimaryContrastText = "#000000",
            Secondary = "#A1A1A6",
            SecondaryContrastText = "#000000",
            Tertiary = "#C7C7CC",
            TertiaryContrastText = "#000000",
            Info = "#AEAEB2",
            InfoContrastText = "#000000",
            Success = "#F5F5F7",
            SuccessContrastText = "#000000",
            Warning = "#8E8E93",
            WarningContrastText = "#000000",
            Error = "#FF453A",
            ErrorContrastText = "#FFFFFF",
            Dark = "#3A3A3C",
            DarkContrastText = "#FFFFFF",
            Background = "#000000",
            BackgroundGray = "#0A0A0A",
            Surface = "#1C1C1E",
            AppbarBackground = "rgba(0,0,0,0.85)",
            AppbarText = "#F5F5F7",
            DrawerBackground = "#0A0A0A",
            DrawerText = "#F5F5F7",
            DrawerIcon = "#A1A1A6",
            TextPrimary = "#F5F5F7",
            TextSecondary = "#A1A1A6",
            TextDisabled = "#636366",
            ActionDefault = "#A1A1A6",
            ActionDisabled = "#48484A",
            ActionDisabledBackground = "#2C2C2E",
            LinesDefault = "#2C2C2E",
            LinesInputs = "#3A3A3C",
            TableLines = "#2C2C2E",
            TableStriped = "#141414",
            TableHover = "#2C2C2E",
            Divider = "#2C2C2E",
            DividerLight = "#1C1C1E",
            OverlayDark = "rgba(0,0,0,0.6)",
        },
        Typography = new Typography
        {
            Default = new DefaultTypography { FontFamily = FontStack, FontSize = ".9375rem", LineHeight = "1.5", LetterSpacing = "-.005em" },
            H3 = new H3Typography { FontFamily = FontStack, FontWeight = "700", LetterSpacing = "-.02em" },
            H4 = new H4Typography { FontFamily = FontStack, FontWeight = "700", FontSize = "2rem", LetterSpacing = "-.02em" },
            H5 = new H5Typography { FontFamily = FontStack, FontWeight = "600", FontSize = "1.5rem", LetterSpacing = "-.015em" },
            H6 = new H6Typography { FontFamily = FontStack, FontWeight = "600", FontSize = "1.125rem", LetterSpacing = "-.01em" },
            Subtitle1 = new Subtitle1Typography { FontFamily = FontStack, FontWeight = "500" },
            Subtitle2 = new Subtitle2Typography { FontFamily = FontStack, FontWeight = "600" },
            Body1 = new Body1Typography { FontFamily = FontStack, FontSize = ".9375rem" },
            Body2 = new Body2Typography { FontFamily = FontStack, FontSize = ".875rem" },
            Button = new ButtonTypography { FontFamily = FontStack, FontWeight = "500", TextTransform = "none", LetterSpacing = "0" },
            Caption = new CaptionTypography { FontFamily = FontStack, FontSize = ".78rem" },
            Overline = new OverlineTypography { FontFamily = FontStack, FontWeight = "600", LetterSpacing = ".06em" },
        },
        LayoutProperties = new LayoutProperties
        {
            DefaultBorderRadius = "12px",
            DrawerWidthLeft = "248px",
            AppbarHeight = "60px",
        },
        Shadows = new Shadow
        {
            Elevation = Enumerable.Range(0, 26)
                .Select(i => i == 0 ? "none" : "0 1px 2px rgba(0,0,0,.04), 0 4px 16px rgba(0,0,0,.06)")
                .ToArray(),
        },
    };
}
