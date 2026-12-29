using Avalonia;
using Avalonia.Headless;
using Avalonia.Markup.Xaml;

namespace LingoCue.App.Tests;

public sealed partial class TestApp : Application
{
    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<TestApp>().UseHeadless(new AvaloniaHeadlessPlatformOptions());

    public override void Initialize() => AvaloniaXamlLoader.Load(this);
}
