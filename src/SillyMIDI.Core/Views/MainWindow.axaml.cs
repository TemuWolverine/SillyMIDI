using Avalonia;
using Avalonia.Controls;

namespace SillyMIDI.Views;

public partial class MainWindow : Window
{
    private const double TitleBarHeight = 36;

    public MainWindow()
    {
        InitializeComponent();
        UpdateContentMargin();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == OffScreenMarginProperty || change.Property == WindowDecorationMarginProperty)
        {
            UpdateContentMargin();
        }
    }

    private void UpdateContentMargin()
    {
        if (WindowRoot is null)
        {
            return;
        }

        var offScreen = OffScreenMargin;
        var deco = WindowDecorationMargin;
        WindowRoot.Margin = new Thickness(
            Math.Max(offScreen.Left, deco.Left),
            Math.Max(offScreen.Top + TitleBarHeight, deco.Top),
            Math.Max(offScreen.Right, deco.Right),
            Math.Max(offScreen.Bottom, deco.Bottom));
    }
}
