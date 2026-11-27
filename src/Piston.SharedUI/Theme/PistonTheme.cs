using MudBlazor;

namespace Piston.SharedUI.Theme;

/// <summary>Piston brand: dark graphite surfaces with a piston-orange accent.</summary>
public static class PistonTheme
{
    public const string Orange = "#F26B1D";
    public const string Graphite = "#1C1F23";

    public static MudTheme Create() => new()
    {
        PaletteDark = new PaletteDark
        {
            Primary = Orange,
            PrimaryContrastText = "#FFFFFF",
            Secondary = "#8A939E",
            Tertiary = "#3BA7A0",
            Background = Graphite,
            BackgroundGray = "#181A1E",
            Surface = "#2A2E34",
            AppbarBackground = "#16181B",
            AppbarText = "#F2F3F5",
            DrawerBackground = "#202328",
            DrawerText = "#C9CED4",
            DrawerIcon = "#9AA2AC",
            TextPrimary = "#F2F3F5",
            TextSecondary = "#A9B0B8",
            ActionDefault = "#A9B0B8",
            LinesDefault = "#3A3F46",
            TableLines = "#3A3F46",
            Divider = "#3A3F46",
            Success = "#3FB950",
            Warning = "#E3A008",
            Error = "#F85149",
            Info = "#58A6FF",
        },
        PaletteLight = new PaletteLight
        {
            Primary = "#D9560C",
            PrimaryContrastText = "#FFFFFF",
            Secondary = "#5B636D",
            Tertiary = "#24877F",
            Background = "#F4F5F7",
            Surface = "#FFFFFF",
            AppbarBackground = Graphite,
            AppbarText = "#F2F3F5",
            DrawerBackground = "#FFFFFF",
            DrawerText = "#2A2E34",
            TextPrimary = "#1C1F23",
            TextSecondary = "#5B636D",
        },
        LayoutProperties = new LayoutProperties
        {
            DefaultBorderRadius = "10px",
            DrawerWidthLeft = "248px",
        },
    };
}
