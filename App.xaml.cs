using SingAlong.Mobile.Services;
using Microsoft.Maui.Storage;

namespace SingAlong.Mobile;

public partial class App : Application
{
    public App()
    {
        InitializeComponent();
        LocalText.Initialize();
        for (var index = 0; index < UiTextKeys.Xaml.Length; index++)
            Resources[$"ui_{index}"] = LocalText.T(UiTextKeys.Xaml[index]);
        UserAppTheme = Preferences.Default.Get("AppearanceMode", "System") switch
        {
            "Light" => AppTheme.Light,
            "Dark" => AppTheme.Dark,
            _ => AppTheme.Unspecified
        };
        ThemePalette.Apply(this, EffectiveTheme);
        RequestedThemeChanged += (_, args) => ThemePalette.Apply(this,
            UserAppTheme == AppTheme.Unspecified ? args.RequestedTheme : UserAppTheme);
    }

    private AppTheme EffectiveTheme => UserAppTheme == AppTheme.Unspecified ? RequestedTheme : UserAppTheme;

    public void SetAppearanceMode(AppTheme theme)
    {
        Preferences.Default.Set("AppearanceMode", theme switch
        {
            AppTheme.Light => "Light",
            AppTheme.Dark => "Dark",
            _ => "System"
        });
        UserAppTheme = theme;
        ThemePalette.Apply(this, EffectiveTheme);
    }

    public string AccentScheme => ThemePalette.NormalizeAccentScheme(
        Preferences.Default.Get("AccentScheme", ThemePalette.Forest));

    public double CurrentLyricFontSize => Math.Clamp(
        Preferences.Default.Get(ThemePalette.CurrentLyricFontSize, ThemePalette.DefaultCurrentLyricFontSize), 16, 36);

    public void SetAccentScheme(string scheme)
    {
        Preferences.Default.Set("AccentScheme", ThemePalette.NormalizeAccentScheme(scheme));
        ThemePalette.Apply(this, EffectiveTheme);
    }

    public void SetCurrentLyricFontSize(double size)
    {
        var value = Math.Clamp(size, 16, 36);
        Preferences.Default.Set(ThemePalette.CurrentLyricFontSize, value);
        Resources[ThemePalette.CurrentLyricFontSize] = value;
    }

    protected override Window CreateWindow(IActivationState? activationState)
    {
        var page = new MainPage();
        var navigationPage = new NavigationPage(page);
#if WINDOWS
        ThemePalette.Bind(navigationPage, NavigationPage.BarBackgroundColorProperty, ThemePalette.PageBackground);
        ThemePalette.Bind(navigationPage, NavigationPage.BarTextColorProperty, ThemePalette.PrimaryText);
#elif ANDROID
        ThemePalette.Bind(navigationPage, NavigationPage.BarBackgroundColorProperty, ThemePalette.Accent);
        ThemePalette.Bind(navigationPage, NavigationPage.BarTextColorProperty, ThemePalette.AccentText);
#endif
        return new Window(navigationPage);
    }
}
