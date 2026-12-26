using Avalonia.Controls;
using SillyMIDI.ViewModels;

namespace SillyMIDI.Views;

public partial class MobileShellView : UserControl, IBottomSheetMenuHost
{
    public MobileShellView()
    {
        InitializeComponent();
    }

    public void ShowBottomSheet(IReadOnlyList<BottomSheetMenuItem> items) =>
        BottomSheetOverlay.Show(items);
}
