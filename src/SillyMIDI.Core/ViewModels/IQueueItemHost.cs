using System.Windows.Input;

namespace SillyMIDI.ViewModels;

public interface IQueueItemHost
{
    ICommand PlayQueueItemCommand { get; }
    ICommand RemoveQueueItemCommand { get; }
    ICommand MoveQueueItemUpCommand { get; }
    ICommand MoveQueueItemDownCommand { get; }
}
