using System.Globalization;
using System.Runtime.CompilerServices;

namespace LingoCue.Tests;

/// <summary>
/// The tests expect the Turkish texts and numbers, on every computer: the build machines are English.
/// Compiled into each test project by tests/Directory.Build.props.
/// </summary>
internal static class TurkishInterface
{
    [ModuleInitializer]
    internal static void Use()
    {
        var turkish = CultureInfo.GetCultureInfo("tr-TR");
        CultureInfo.DefaultThreadCurrentCulture = turkish;
        CultureInfo.DefaultThreadCurrentUICulture = turkish;
        CultureInfo.CurrentCulture = turkish;
        CultureInfo.CurrentUICulture = turkish;
    }
}
