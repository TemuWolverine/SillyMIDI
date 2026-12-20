using CommunityToolkit.Mvvm.ComponentModel;
using SillyMIDI.MusicAssistant.Models.Enums;

namespace SillyMIDI.ViewModels;

public sealed class FilterCheckOptionViewModel : ObservableObject
{
    private readonly Action _onChanged;
    private bool _isSelected;

    public FilterCheckOptionViewModel(
        string key,
        string label,
        Action onChanged,
        bool isSelected = false,
        int? genreId = null,
        AlbumType? albumType = null)
    {
        Key = key;
        Label = label;
        _onChanged = onChanged;
        _isSelected = isSelected;
        GenreId = genreId;
        AlbumType = albumType;
    }

    public string Key { get; }
    public string Label { get; }
    public int? GenreId { get; }
    public AlbumType? AlbumType { get; }

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (SetProperty(ref _isSelected, value))
            {
                _onChanged();
            }
        }
    }

    internal void SetSelectedSilently(bool value)
    {
        SetProperty(ref _isSelected, value, nameof(IsSelected));
    }
}
