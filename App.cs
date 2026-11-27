namespace CifrasApp;

public class App : Application
{
    protected override Window CreateWindow(IActivationState state) => new Window(new NavigationPage(new MainPage()));
}
