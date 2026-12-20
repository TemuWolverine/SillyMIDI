using AsyncImageLoader;
using Avalonia;
using Avalonia.Controls;

namespace SillyMIDI.Controls;

public partial class AsyncArtworkImage : UserControl
{
    public static readonly StyledProperty<string?> ImageUrlProperty =
        AvaloniaProperty.Register<AsyncArtworkImage, string?>(nameof(ImageUrl));

    public static readonly StyledProperty<int> DecodeWidthProperty =
        AvaloniaProperty.Register<AsyncArtworkImage, int>(nameof(DecodeWidth), defaultValue: 256);

    public static readonly StyledProperty<CornerRadius> ArtworkCornerRadiusProperty =
        AvaloniaProperty.Register<AsyncArtworkImage, CornerRadius>(nameof(ArtworkCornerRadius), new CornerRadius(14));

    public AsyncArtworkImage()
    {
        InitializeComponent();
        ArtworkImage.PropertyChanged += OnArtworkImagePropertyChanged;
    }

    public string? ImageUrl
    {
        get => GetValue(ImageUrlProperty);
        set => SetValue(ImageUrlProperty, value);
    }

    public int DecodeWidth
    {
        get => GetValue(DecodeWidthProperty);
        set => SetValue(DecodeWidthProperty, value);
    }

    public CornerRadius ArtworkCornerRadius
    {
        get => GetValue(ArtworkCornerRadiusProperty);
        set => SetValue(ArtworkCornerRadiusProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == ArtworkCornerRadiusProperty)
        {
            ArtworkBorder.CornerRadius = ArtworkCornerRadius;
            return;
        }

        if (change.Property == ImageUrlProperty)
        {
            if (!string.IsNullOrWhiteSpace(ImageUrl))
            {
                ImageLoader.SetSource(ArtworkImage, null);
            }

            ImageLoader.SetSource(ArtworkImage, ImageUrl);
            UpdatePlaceholderVisibility();
        }
    }

    private void OnArtworkImagePropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == Image.SourceProperty)
        {
            UpdatePlaceholderVisibility();
        }
    }

    private void UpdatePlaceholderVisibility()
    {
        PlaceholderIcon.IsVisible = ArtworkImage.Source is null;
    }
}
