using Avalonia.Headless;

namespace LingoCue.App.Tests;

/// <summary>Runs a test body on the UI thread of one shared headless Avalonia application.</summary>
internal static class Headless
{
    private static readonly Lazy<HeadlessUnitTestSession> s_session = new(() => HeadlessUnitTestSession.StartNew(typeof(TestApp)));

    public static Task Run(Action body)
        => s_session.Value.Dispatch(body, TestContext.Current.CancellationToken);

    public static Task Run(Func<Task> body)
        => s_session.Value.Dispatch(async () =>
        {
            await body();
            return true;
        }, TestContext.Current.CancellationToken);
}
