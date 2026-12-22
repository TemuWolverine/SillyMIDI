using System.Windows.Input;

namespace SillyMIDI.ViewModels;

public interface IMediaCardHost
{
    ICommand OpenCardCommand { get; }
}
