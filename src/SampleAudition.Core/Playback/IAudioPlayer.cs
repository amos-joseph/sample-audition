namespace SampleAudition.Core.Playback;

/// <summary>An opened, decoded audio file that is ready to start playing.</summary>
public interface IPreparedAudio : IDisposable
{
    string Path { get; }
    TimeSpan Duration { get; }
}

/// <summary>
/// Audio output abstraction. The real implementations live in the desktop app (NAudio on Windows, Core Audio on macOS);
/// tests use a fake. All members except <see cref="PrepareAsync"/> are called on the UI thread.
/// </summary>
public interface IAudioPlayer : IDisposable
{
    /// <summary>Opens and decodes the file off the UI thread. Throws if the file can't be played.</summary>
    Task<IPreparedAudio> PrepareAsync(string path, CancellationToken cancellationToken);

    /// <summary>Starts playing <paramref name="audio"/>, replacing anything already playing. Takes ownership of it.</summary>
    Task StartAsync(IPreparedAudio audio, TimeSpan startPosition);

    /// <summary>Stops playback, if any.</summary>
    void Stop();

    /// <summary>Raised on the UI thread when playback reaches the end or fails. Not raised by <see cref="Stop"/>.</summary>
    event EventHandler<PlaybackEndedEventArgs>? PlaybackEnded;

    TimeSpan Position { get; }
    TimeSpan Duration { get; }
    void Seek(TimeSpan position);

    /// <summary>0 to 1.</summary>
    float Volume { get; set; }

    bool Loop { get; set; }
}

public sealed class PlaybackEndedEventArgs(Exception? error) : EventArgs
{
    /// <summary>Set when playback stopped because of an error (e.g. the device disappeared).</summary>
    public Exception? Error { get; } = error;
}
