using System.Windows.Input;

namespace SillyMIDI.ViewModels;

public sealed class BottomSheetMenuItem
{
    public BottomSheetMenuItem(string label, ICommand? command, bool isEnabled = true, bool isSeparator = false)
    {
        Label = label;
        Command = command;
        IsEnabled = isEnabled;
        IsSeparator = isSeparator;
    }

    public static BottomSheetMenuItem Separator() => new(string.Empty, null, isEnabled: false, isSeparator: true);

    public string Label { get; }
    public ICommand? Command { get; }
    public bool IsEnabled { get; }
    public bool IsSeparator { get; }
    public bool IsAction => !IsSeparator;
}
