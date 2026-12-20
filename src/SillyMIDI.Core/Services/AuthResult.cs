namespace SillyMIDI.Services;

public sealed record AuthResult(bool Success, string? Token = null, string? ErrorMessage = null);
