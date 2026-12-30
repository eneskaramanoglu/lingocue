using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using LingoCue.App.Services;
using LingoCue.App.ViewModels;
using LingoCue.App.Views;
using Microsoft.Extensions.DependencyInjection;

namespace LingoCue.App;

public partial class App : Application
{
    private readonly IServiceProvider? _services;

    // Used by the XAML previewer.
    public App()
        : this(services: null)
    {
    }

    internal App(IServiceProvider? services)
    {
        _services = services;
    }

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
        NativeMenu.SetMenu(this, AppMenu.CreateApplicationMenu());
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            if (_services is null)
            {
                desktop.MainWindow = new MainWindow { DataContext = MainViewModel.CreateDesignInstance() };
            }
            else
            {
                var window = _services.GetRequiredService<MainWindow>();
                var startup = StartupArguments.Parse(desktop.Args);
                if (window.DataContext is MainViewModel main)
                {
                    // Errors no handler caught: logged, shown with a diagnostics offer; the app keeps
                    // running so unsaved work can be saved. One dialog at a time.
                    var reporting = false;
                    Avalonia.Threading.Dispatcher.UIThread.UnhandledException += async (_, e) =>
                    {
                        e.Handled = true;
                        if (reporting)
                        {
                            return;
                        }

                        reporting = true;
                        try
                        {
                            await main.ReportUnexpectedErrorAsync(e.Exception);
                        }
                        finally
                        {
                            reporting = false;
                        }
                    };

                    // Work a crash left behind comes first: the file the app was started with would take its place.
                    window.Opened += async (_, _) =>
                    {
                        if (!await main.OfferRecoveryAsync() && startup.FilePath is { } file)
                        {
                            await main.OpenFileAsync(file);
                        }
                    };

                    // A few seconds after start-up, so the check never slows the first window down.
                    window.Opened += async (_, _) =>
                    {
                        await Task.Delay(TimeSpan.FromSeconds(4));
                        await main.CheckForUpdatesOnStartupAsync();
                    };
                }

                desktop.MainWindow = window;

                // An error that ends the process: what was edited in the last seconds is written first.
                var recovery = _services.GetRequiredService<RecoveryWriter>();
                AppDomain.CurrentDomain.UnhandledException += (_, _) => recovery.WriteNow();

                // Raised before macOS terminates the process (see Program.LogStopped).
                desktop.Exit += (_, _) =>
                {
                    recovery.Dispose();
                    Program.LogStopped();
                };
            }
        }

        base.OnFrameworkInitializationCompleted();
    }
}
