namespace EvidenceFit.Android;

/// <summary>The MAUI application: one window showing <see cref="MainPage"/>.</summary>
public sealed class App(MainPage page) : Microsoft.Maui.Controls.Application
{
    protected override Window CreateWindow(IActivationState? activationState) => new(page) { Title = "EvidenceFit" };
}
