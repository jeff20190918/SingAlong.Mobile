using Microsoft.Maui.Storage;

namespace SingAlong.Mobile.Services;

internal static class ThemePalette
{
    public const string Forest = "Forest";
    public const string Ocean = "Ocean";
    public const string Violet = "Violet";
    public const string Terracotta = "Terracotta";
    public const string Berry = "Berry";
    public const string PageBackground = "PageBackground";
    public const string Surface = "Surface";
    public const string PlayerSurface = "PlayerSurface";
    public const string PrimaryText = "PrimaryText";
    public const string SecondaryText = "SecondaryText";
    public const string MutedText = "MutedText";
    public const string SubtleText = "SubtleText";
    public const string Border = "Border";
    public const string BorderBrush = "BorderBrush";
    public const string ListItem = "ListItem";
    public const string ActionSurface = "ActionSurface";
    public const string ActionText = "ActionText";
    public const string Accent = "Accent";
    public const string AccentBrush = "AccentBrush";
    public const string AccentText = "AccentText";
    public const string Gold = "Gold";
    public const string GoldText = "GoldText";
    public const string PlayerText = "PlayerText";
    public const string PlayerSecondaryText = "PlayerSecondaryText";
    public const string PlayerMutedText = "PlayerMutedText";
    public const string EditorSurface = "EditorSurface";
    public const string CurrentLyricFontSize = "CurrentLyricFontSize";
#if ANDROID
    public const double DefaultCurrentLyricFontSize = 21;
#else
    public const double DefaultCurrentLyricFontSize = 18;
#endif

    public static string NormalizeAccentScheme(string? value) => value switch
    {
        Ocean => Ocean,
        Violet => Violet,
        Terracotta => Terracotta,
        Berry => Berry,
        _ => Forest
    };

    public static Color GetAccentColor(string? scheme, bool dark) => (NormalizeAccentScheme(scheme), dark) switch
    {
        (Ocean, true) => Color.FromArgb("#0062CE"),
        (Ocean, false) => Color.FromArgb("#0062CE"),
        (Violet, true) => Color.FromArgb("#7137A5"),
        (Violet, false) => Color.FromArgb("#7137A5"),
        (Terracotta, true) => Color.FromArgb("#A33B1F"),
        (Terracotta, false) => Color.FromArgb("#A33B1F"),
        (Berry, true) => Color.FromArgb("#A3264A"),
        (Berry, false) => Color.FromArgb("#A3264A"),
        (_, true) => Color.FromArgb("#1F7A4A"),
        _ => Color.FromArgb("#1F7A4A")
    };

    public static void Apply(Application app, AppTheme theme)
    {
        var dark = theme == AppTheme.Dark;
        var scheme = NormalizeAccentScheme(Preferences.Default.Get("AccentScheme", Forest));
        var resources = app.Resources;
        resources[CurrentLyricFontSize] = Math.Clamp(
            Preferences.Default.Get(CurrentLyricFontSize, DefaultCurrentLyricFontSize), 16, 36);
        resources[PageBackground] = Color.FromArgb((scheme, dark) switch
        {
            (_, true) => "#000000",
            _ => "#F2F2F7"
        });
        resources[Surface] = Color.FromArgb((scheme, dark) switch
        {
            (_, true) => "#1C1C1E",
            _ => "#FFFFFF"
        });
        resources[PlayerSurface] = Color.FromArgb((scheme, dark) switch
        {
            (Ocean, true) => "#0A2A43",
            (Ocean, false) => "#103B5C",
            (Violet, true) => "#241536",
            (Violet, false) => "#3B2461",
            (Terracotta, true) => "#3A1D16",
            (Terracotta, false) => "#672A1C",
            (Berry, true) => "#3B1425",
            (Berry, false) => "#6E1F3D",
            (_, true) => "#0C2C25",
            _ => "#124C3D"
        });
        resources[PrimaryText] = Color.FromArgb(dark ? "#F2F2F7" : "#1C1C1E");
        resources[SecondaryText] = Color.FromArgb(dark ? "#D1D1D6" : "#3C3C43");
        resources[MutedText] = Color.FromArgb((scheme, dark) switch
        {
            (_, true) => "#AEAEB2",
            _ => "#636366"
        });
        resources[SubtleText] = Color.FromArgb((scheme, dark) switch
        {
            (_, true) => "#D1D1D6",
            _ => "#3C3C43"
        });
        resources[Border] = Color.FromArgb((scheme, dark) switch
        {
            (_, true) => "#48484A",
            _ => "#D1D1D6"
        });
        resources[BorderBrush] = new SolidColorBrush((Color)resources[Border]);
        resources[ListItem] = Color.FromArgb((scheme, dark) switch
        {
            (_, true) => "#2C2C2E",
            _ => "#FFFFFF"
        });
        resources[ActionSurface] = Color.FromArgb((scheme, dark) switch
        {
            (_, true) => "#2C2C2E",
            _ => "#E5E5EA"
        });
        resources[ActionText] = Color.FromArgb(dark ? "#F2F2F7" : "#1C1C1E");
        resources[Accent] = GetAccentColor(scheme, dark);
        resources[AccentBrush] = new SolidColorBrush((Color)resources[Accent]);
        resources[AccentText] = Colors.White;
        resources[Gold] = Color.FromArgb("#FFB340");
        resources[GoldText] = Color.FromArgb("#1C1C1E");
        resources[PlayerText] = Color.FromArgb("#FFFFFF");
        resources[PlayerSecondaryText] = Color.FromArgb("#D9E7F2");
        resources[PlayerMutedText] = Color.FromArgb("#B8CBD8");
        resources[EditorSurface] = Color.FromArgb((scheme, dark) switch
        {
            (_, true) => "#242426",
            _ => "#F8F8FA"
        });
    }

    public static void Bind(Element target, BindableProperty property, string resourceKey) =>
        target.SetDynamicResource(property, resourceKey);
}
