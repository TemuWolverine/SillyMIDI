namespace SillyMIDI.Services;

public sealed record TrackLyricsResult(string? PlainLyrics, string? SyncedLrcLyrics)
{
    public bool HasSyncedLyrics => !string.IsNullOrWhiteSpace(SyncedLrcLyrics);
    public bool HasPlainLyrics => !string.IsNullOrWhiteSpace(PlainLyrics);
    public bool HasAnyLyrics => HasSyncedLyrics || HasPlainLyrics;
}
