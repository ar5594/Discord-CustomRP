using System.Windows;
using MultiCustomRP.App.Services;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;

namespace MultiCustomRP.App;

public partial class App : Application
{
    public static App? CurrentApp => Current as App;

    protected override void OnStartup(StartupEventArgs e)
    {
        if (e.Args.Length >= 2 && e.Args[0] == PresenceHelper.Argument &&
            int.TryParse(e.Args[1], out int parentProcessId))
        {
            PresenceHelper.Run(parentProcessId);
            return;
        }

        base.OnStartup(e);

        bool showInputsDemo = e.Args.Any(a => string.Equals(a, "--inputs-demo", StringComparison.OrdinalIgnoreCase));
        Window window = showInputsDemo ? new InputsDemoWindow() : new MainWindow();
        MainWindow = window;
        window.Show();
    }

    public void ApplyTheme(bool dark)
    {
        ReplaceDictionary("Resources/Theme.", dark ? "Resources/Theme.Dark.xaml" : "Resources/Theme.Light.xaml");
        ApplicationThemeManager.Apply(dark ? ApplicationTheme.Dark : ApplicationTheme.Light, WindowBackdropType.Mica, true);
    }

    public void ApplyLanguage(string language)
    {
        ReplaceDictionary("Resources/Strings.", language == "en" ? "Resources/Strings.en.xaml" : "Resources/Strings.ar.xaml");
    }

    private void ReplaceDictionary(string marker, string relativeUri)
    {
        var merged = Resources.MergedDictionaries;
        var replacement = new ResourceDictionary
        {
            Source = new Uri("pack://application:,,,/MultiCustomRP;component/" + relativeUri, UriKind.Absolute),
        };

        for (int i = 0; i < merged.Count; i++)
        {
            Uri? source = merged[i].Source;
            if (source is not null && source.OriginalString.Contains(marker, StringComparison.OrdinalIgnoreCase))
            {
                merged[i] = replacement;
                return;
            }
        }

        merged.Add(replacement);
    }
}
