using SillyMIDI.ViewModels;

namespace SillyMIDI.Views;

public interface IBottomSheetMenuHost
{
    void ShowBottomSheet(IReadOnlyList<BottomSheetMenuItem> items);
}
