using System;
using System.Threading.Tasks;
using System.Windows;

namespace Desktop_Frames.Widgets;

public interface IWidgetBrowser : IDisposable
{
    FrameworkElement View { get; }
    event Action<string?>? StatusChanged;
    Task InitializeAsync(string profileName);
    void Navigate(WidgetSettings settings);
    void Reload();
    void Back();
    void Forward();
}
