using Microsoft.Extensions.Logging;
using SillyMIDI.Platform;
using Tmds.DBus.Protocol;

namespace SillyMIDI.Linux.Platform;

/// <summary>
/// Linux MPRIS (org.mpris.MediaPlayer2) integration using NativeAOT-safe Tmds.DBus.Protocol.
/// Enables desktop media keys, lock-screen controls, and playerctl integration.
/// </summary>
public sealed class LinuxMprisMediaIntegration : ISystemMediaIntegration
{
    private const string ObjectPath = "/org/mpris/MediaPlayer2";
    private const string BusNameBase = "org.mpris.MediaPlayer2.SillyMIDI";
    private const string MediaPlayer2Interface = "org.mpris.MediaPlayer2";
    private const string PlayerInterface = "org.mpris.MediaPlayer2.Player";
    private const string PropertiesInterface = "org.freedesktop.DBus.Properties";
    private const string TrackObjectPath = "/org/mpris/MediaPlayer2/Track/Current";

    private readonly ILogger<LinuxMprisMediaIntegration> _logger;
    private readonly Lock _stateLock = new();
    private DBusConnection? _connection;
    private MprisMethodHandler? _handler;
    private MediaMetadataSnapshot? _lastSnapshot;
    private string? _claimedBusName;
    private int _disposed;
    private volatile bool _connected;

    public LinuxMprisMediaIntegration(ILogger<LinuxMprisMediaIntegration> logger)
    {
        ArgumentNullException.ThrowIfNull(logger);
        _logger = logger;
    }

    public bool IsSupported => _connected;

    public event Action? PlayPauseRequested;
    public event Action? PlayRequested;
    public event Action? PauseRequested;
    public event Action? StopRequested;
    public event Action? NextRequested;
    public event Action? PreviousRequested;
    public event Action<TimeSpan>? SeekRequested;

    public void Initialize()
    {
        if (!OperatingSystem.IsLinux() || Volatile.Read(ref _disposed) != 0)
        {
            return;
        }

        lock (_stateLock)
        {
            if (_connection is not null)
            {
                return;
            }
        }

        _ = Task.Run(InitializeAsync);
    }

    private async Task InitializeAsync()
    {
        try
        {
            var sessionAddress = DBusAddress.Session;
            if (string.IsNullOrEmpty(sessionAddress))
            {
                _logger.LogDebug("D-Bus session address unavailable; Linux MPRIS disabled.");
                return;
            }

            var connection = new DBusConnection(sessionAddress);
            await connection.ConnectAsync().ConfigureAwait(false);

            if (Volatile.Read(ref _disposed) != 0)
            {
                connection.Dispose();
                return;
            }

            var handler = new MprisMethodHandler(this);
            connection.AddMethodHandler(handler);

            var busName = BusNameBase;
            try
            {
                await connection.RequestNameAsync(busName).ConfigureAwait(false);
            }
            catch
            {
                busName = $"{BusNameBase}.instance{Environment.ProcessId}";
                await connection.RequestNameAsync(busName).ConfigureAwait(false);
            }

            lock (_stateLock)
            {
                if (Volatile.Read(ref _disposed) != 0)
                {
                    connection.Dispose();
                    return;
                }

                _connection = connection;
                _handler = handler;
                _claimedBusName = busName;
                _connected = true;
            }

            _logger.LogInformation("Linux MPRIS registered on session bus as {BusName}.", busName);
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Failed to initialize Linux MPRIS integration.");
        }
    }

    public void UpdateState(MediaMetadataSnapshot snapshot)
    {
        DBusConnection? connection;
        lock (_stateLock)
        {
            _lastSnapshot = snapshot;
            connection = _connection;
        }

        if (connection is not null && Volatile.Read(ref _disposed) == 0)
        {
            EmitPlayerPropertiesChanged(connection, snapshot);
        }
    }

    public void Clear()
    {
        DBusConnection? connection;
        lock (_stateLock)
        {
            _lastSnapshot = null;
            connection = _connection;
        }

        if (connection is not null && Volatile.Read(ref _disposed) == 0)
        {
            EmitPlayerPropertiesChanged(connection, null);
        }
    }

    private MediaMetadataSnapshot? GetSnapshot()
    {
        lock (_stateLock)
        {
            return _lastSnapshot;
        }
    }

    private static string GetPlaybackStatus(MediaMetadataSnapshot? snapshot)
    {
        if (snapshot is null || string.IsNullOrWhiteSpace(snapshot.Title) || !snapshot.CanControlPlayback)
        {
            return "Stopped";
        }

        return snapshot.IsPlaying ? "Playing" : "Paused";
    }

    private static long ToMicroseconds(TimeSpan ts)
        => ts <= TimeSpan.Zero ? 0L : (long)(ts.TotalMilliseconds * 1000.0);

    private static void WriteVariantStringArray(ref MessageWriter writer, string[] values)
    {
        writer.WriteSignature("as");
        var arrStart = writer.WriteArrayStart(DBusType.String);
        foreach (var value in values)
        {
            writer.WriteString(value);
        }
        writer.WriteArrayEnd(arrStart);
    }

    private static void WriteMetadataVariant(ref MessageWriter writer, MediaMetadataSnapshot? snapshot)
    {
        var dictStart = writer.WriteDictionaryStart();
        if (snapshot is not null && !string.IsNullOrWhiteSpace(snapshot.Title))
        {
            writer.WriteString("mpris:trackid");
            writer.WriteVariantObjectPath(TrackObjectPath);

            writer.WriteString("xesam:title");
            writer.WriteVariantString(snapshot.Title);

            if (!string.IsNullOrWhiteSpace(snapshot.Artist))
            {
                writer.WriteString("xesam:artist");
                WriteVariantStringArray(ref writer, [snapshot.Artist]);
            }

            if (!string.IsNullOrWhiteSpace(snapshot.Album))
            {
                writer.WriteString("xesam:album");
                writer.WriteVariantString(snapshot.Album);
            }

            if (!string.IsNullOrWhiteSpace(snapshot.ArtworkUrl))
            {
                writer.WriteString("mpris:artUrl");
                writer.WriteVariantString(snapshot.ArtworkUrl);
            }

            if (snapshot.Duration > TimeSpan.Zero)
            {
                writer.WriteString("mpris:length");
                writer.WriteVariantInt64(ToMicroseconds(snapshot.Duration));
            }
        }
        writer.WriteDictionaryEnd(dictStart);
    }

    private void EmitPlayerPropertiesChanged(DBusConnection connection, MediaMetadataSnapshot? snapshot)
    {
        try
        {
            var writer = connection.GetMessageWriter();
            try
            {
                writer.WriteSignalHeader(
                    path: ObjectPath,
                    @interface: PropertiesInterface,
                    member: "PropertiesChanged",
                    signature: "sa{sv}as");

                writer.WriteString(PlayerInterface);

                var dictStart = writer.WriteDictionaryStart();

                writer.WriteString("PlaybackStatus");
                writer.WriteVariantString(GetPlaybackStatus(snapshot));

                writer.WriteString("Metadata");
                writer.WriteSignature("a{sv}");
                WriteMetadataVariant(ref writer, snapshot);

                writer.WriteString("Position");
                writer.WriteVariantInt64(ToMicroseconds(snapshot?.Position ?? TimeSpan.Zero));

                writer.WriteDictionaryEnd(dictStart);

                var invalidStart = writer.WriteArrayStart(DBusType.String);
                writer.WriteArrayEnd(invalidStart);

                connection.TrySendMessage(writer.CreateMessage());
            }
            finally
            {
                writer.Dispose();
            }
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Failed to emit MPRIS PropertiesChanged signal.");
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        _connected = false;
        DBusConnection? connection;
        MprisMethodHandler? handler;
        string? busName;
        lock (_stateLock)
        {
            connection = _connection;
            handler = _handler;
            busName = _claimedBusName;
            _connection = null;
            _handler = null;
            _claimedBusName = null;
            _lastSnapshot = null;
        }

        if (connection is not null)
        {
            try
            {
                if (handler is not null)
                {
                    connection.RemoveMethodHandler(handler.Path);
                }

                if (!string.IsNullOrEmpty(busName))
                {
                    _ = connection.ReleaseNameAsync(busName);
                }
            }
            catch
            {
                // Best-effort cleanup on shutdown.
            }
            finally
            {
                connection.Dispose();
            }
        }
    }

    private sealed class MprisMethodHandler : IPathMethodHandler
    {
        private readonly LinuxMprisMediaIntegration _owner;

        public MprisMethodHandler(LinuxMprisMediaIntegration owner)
        {
            _owner = owner;
        }

        public string Path => ObjectPath;

        public bool HandlesChildPaths => false;

        public ValueTask HandleMethodAsync(MethodContext context)
        {
            var iface = context.Request.InterfaceAsString;
            var member = context.Request.MemberAsString;

            if (string.Equals(iface, PlayerInterface, StringComparison.Ordinal))
            {
                switch (member)
                {
                    case "Play":
                        if (_owner.PlayRequested is { } play) play();
                        else _owner.PlayPauseRequested?.Invoke();
                        ReplyVoid(context);
                        return ValueTask.CompletedTask;
                    case "Pause":
                        if (_owner.PauseRequested is { } pause) pause();
                        else _owner.PlayPauseRequested?.Invoke();
                        ReplyVoid(context);
                        return ValueTask.CompletedTask;
                    case "PlayPause":
                        _owner.PlayPauseRequested?.Invoke();
                        ReplyVoid(context);
                        return ValueTask.CompletedTask;
                    case "Stop":
                        _owner.StopRequested?.Invoke();
                        ReplyVoid(context);
                        return ValueTask.CompletedTask;
                    case "Next":
                        _owner.NextRequested?.Invoke();
                        ReplyVoid(context);
                        return ValueTask.CompletedTask;
                    case "Previous":
                        _owner.PreviousRequested?.Invoke();
                        ReplyVoid(context);
                        return ValueTask.CompletedTask;
                    case "Seek":
                        {
                            var reader = context.Request.GetBodyReader();
                            var offsetUs = reader.ReadInt64();
                            var current = _owner.GetSnapshot()?.Position ?? TimeSpan.Zero;
                            var target = current + TimeSpan.FromTicks(offsetUs * 10L);
                            if (target < TimeSpan.Zero) target = TimeSpan.Zero;
                            _owner.SeekRequested?.Invoke(target);
                            ReplyVoid(context);
                            return ValueTask.CompletedTask;
                        }
                    case "SetPosition":
                        {
                            var reader = context.Request.GetBodyReader();
                            _ = reader.ReadObjectPathAsString();
                            var posUs = reader.ReadInt64();
                            var target = posUs < 0 ? TimeSpan.Zero : TimeSpan.FromTicks(posUs * 10L);
                            _owner.SeekRequested?.Invoke(target);
                            ReplyVoid(context);
                            return ValueTask.CompletedTask;
                        }
                }
            }
            else if (string.Equals(iface, PropertiesInterface, StringComparison.Ordinal))
            {
                var reader = context.Request.GetBodyReader();
                var propIface = reader.ReadString();

                if (string.Equals(member, "Get", StringComparison.Ordinal))
                {
                    var propName = reader.ReadString();
                    ReplyGetProperty(context, propIface, propName);
                    return ValueTask.CompletedTask;
                }

                if (string.Equals(member, "GetAll", StringComparison.Ordinal))
                {
                    ReplyGetAllProperties(context, propIface);
                    return ValueTask.CompletedTask;
                }

                if (string.Equals(member, "Set", StringComparison.Ordinal))
                {
                    ReplyVoid(context);
                    return ValueTask.CompletedTask;
                }
            }

            context.ReplyUnknownMethodError();
            return ValueTask.CompletedTask;
        }

        private static void ReplyVoid(MethodContext context)
        {
            using var writer = context.CreateReplyWriter(null);
            context.Reply(writer.CreateMessage());
        }

        private void ReplyGetProperty(MethodContext context, string propIface, string propName)
        {
            var snapshot = _owner.GetSnapshot();
            var writer = context.CreateReplyWriter("v");
            try
            {
                if (string.Equals(propIface, MediaPlayer2Interface, StringComparison.Ordinal))
                {
                    switch (propName)
                    {
                        case "Identity":
                            writer.WriteVariantString("SillyMIDI");
                            break;
                        case "CanQuit":
                        case "CanRaise":
                        case "HasTrackList":
                            writer.WriteVariantBool(false);
                            break;
                        case "SupportedUriSchemes":
                        case "SupportedMimeTypes":
                            WriteVariantStringArray(ref writer, []);
                            break;
                        default:
                            context.ReplyError("org.freedesktop.DBus.Error.UnknownProperty", $"Unknown property '{propName}'.");
                            return;
                    }

                    context.Reply(writer.CreateMessage());
                    return;
                }

                if (string.Equals(propIface, PlayerInterface, StringComparison.Ordinal))
                {
                    switch (propName)
                    {
                        case "PlaybackStatus":
                            writer.WriteVariantString(GetPlaybackStatus(snapshot));
                            break;
                        case "Metadata":
                            writer.WriteSignature("a{sv}");
                            WriteMetadataVariant(ref writer, snapshot);
                            break;
                        case "Position":
                            writer.WriteVariantInt64(ToMicroseconds(snapshot?.Position ?? TimeSpan.Zero));
                            break;
                        case "Rate":
                        case "MinimumRate":
                        case "MaximumRate":
                        case "Volume":
                            writer.WriteVariantDouble(1.0);
                            break;
                        case "CanGoNext":
                        case "CanGoPrevious":
                        case "CanPlay":
                        case "CanPause":
                        case "CanSeek":
                        case "CanControl":
                            writer.WriteVariantBool(true);
                            break;
                        default:
                            context.ReplyError("org.freedesktop.DBus.Error.UnknownProperty", $"Unknown property '{propName}'.");
                            return;
                    }

                    context.Reply(writer.CreateMessage());
                    return;
                }

                context.ReplyError("org.freedesktop.DBus.Error.UnknownProperty", $"Unknown interface '{propIface}'.");
            }
            finally
            {
                writer.Dispose();
            }
        }

        private void ReplyGetAllProperties(MethodContext context, string propIface)
        {
            var snapshot = _owner.GetSnapshot();
            var writer = context.CreateReplyWriter("a{sv}");
            try
            {
                var dictStart = writer.WriteDictionaryStart();

                if (string.Equals(propIface, MediaPlayer2Interface, StringComparison.Ordinal))
                {
                    writer.WriteString("Identity");
                    writer.WriteVariantString("SillyMIDI");
                    writer.WriteString("CanQuit");
                    writer.WriteVariantBool(false);
                    writer.WriteString("CanRaise");
                    writer.WriteVariantBool(false);
                    writer.WriteString("HasTrackList");
                    writer.WriteVariantBool(false);
                    writer.WriteString("SupportedUriSchemes");
                    WriteVariantStringArray(ref writer, []);
                    writer.WriteString("SupportedMimeTypes");
                    WriteVariantStringArray(ref writer, []);
                }
                else if (string.Equals(propIface, PlayerInterface, StringComparison.Ordinal))
                {
                    writer.WriteString("PlaybackStatus");
                    writer.WriteVariantString(GetPlaybackStatus(snapshot));
                    writer.WriteString("Metadata");
                    writer.WriteSignature("a{sv}");
                    WriteMetadataVariant(ref writer, snapshot);
                    writer.WriteString("Position");
                    writer.WriteVariantInt64(ToMicroseconds(snapshot?.Position ?? TimeSpan.Zero));
                    writer.WriteString("Rate");
                    writer.WriteVariantDouble(1.0);
                    writer.WriteString("MinimumRate");
                    writer.WriteVariantDouble(1.0);
                    writer.WriteString("MaximumRate");
                    writer.WriteVariantDouble(1.0);
                    writer.WriteString("Volume");
                    writer.WriteVariantDouble(1.0);
                    writer.WriteString("CanGoNext");
                    writer.WriteVariantBool(true);
                    writer.WriteString("CanGoPrevious");
                    writer.WriteVariantBool(true);
                    writer.WriteString("CanPlay");
                    writer.WriteVariantBool(true);
                    writer.WriteString("CanPause");
                    writer.WriteVariantBool(true);
                    writer.WriteString("CanSeek");
                    writer.WriteVariantBool(true);
                    writer.WriteString("CanControl");
                    writer.WriteVariantBool(true);
                }

                writer.WriteDictionaryEnd(dictStart);
                context.Reply(writer.CreateMessage());
            }
            finally
            {
                writer.Dispose();
            }
        }
    }
}
