using SampleAudition.Core.Browsing;

namespace SampleAudition.Core.Playback;

public sealed class PlaybackFailedEventArgs(string path, Exception error) : EventArgs
{
    public string Path { get; } = path;
    public Exception Error { get; } = error;
}

/// <summary>
/// Preview rules: one sample at a time. Playing a sample replaces whatever is playing;
/// toggling the sample that's already playing stops it.
/// Rapid requests (e.g. holding an arrow key) are safe: only the most recent request starts playing.
/// Call from the UI thread only.
/// </summary>
public sealed class PlaybackController : IDisposable
{
    private readonly IAudioPlayer _player;
    private CancellationTokenSource? _pending;

    public PlaybackController(IAudioPlayer player)
    {
        _player = player;
        _player.PlaybackEnded += OnPlaybackEnded;
    }

    /// <summary>The sample that is playing or about to play, or null when nothing is.</summary>
    public string? CurrentPath { get; private set; }

    public bool IsPlaying => CurrentPath is not null;

    public bool IsPlayingPath(string path) => FolderBrowser.PathsEqual(CurrentPath, path);

    /// <summary>Raised when <see cref="CurrentPath"/> changes.</summary>
    public event EventHandler? StateChanged;

    public event EventHandler<PlaybackFailedEventArgs>? PlaybackFailed;

    public TimeSpan Position => IsPlaying ? _player.Position : TimeSpan.Zero;
    public TimeSpan Duration => IsPlaying ? _player.Duration : TimeSpan.Zero;

    public Task ToggleAsync(string path)
    {
        if (IsPlayingPath(path))
        {
            Stop();
            return Task.CompletedTask;
        }
        return PlayAsync(path);
    }

    public async Task PlayAsync(string path, TimeSpan startPosition = default)
    {
        _pending?.Cancel();
        var cts = new CancellationTokenSource();
        _pending = cts;

        _player.Stop();
        SetCurrent(path);

        IPreparedAudio? audio = null;
        try
        {
            audio = await _player.PrepareAsync(path, cts.Token);
            if (cts.IsCancellationRequested)
            {
                audio.Dispose();
                return;
            }

            await _player.StartAsync(audio, startPosition);
            audio = null; // the player owns it now
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
            // Superseded by a newer request.
        }
        catch (Exception ex)
        {
            audio?.Dispose();
            if (cts.IsCancellationRequested) return;
            SetCurrent(null);
            PlaybackFailed?.Invoke(this, new PlaybackFailedEventArgs(path, ex));
        }
        finally
        {
            if (ReferenceEquals(_pending, cts)) _pending = null;
            cts.Dispose();
        }
    }

    public void Stop()
    {
        _pending?.Cancel();
        _player.Stop();
        SetCurrent(null);
    }

    public void Seek(TimeSpan position)
    {
        if (IsPlaying) _player.Seek(position);
    }

    private void OnPlaybackEnded(object? sender, PlaybackEndedEventArgs e)
    {
        var path = CurrentPath;
        SetCurrent(null);
        if (e.Error is not null && path is not null)
            PlaybackFailed?.Invoke(this, new PlaybackFailedEventArgs(path, e.Error));
    }

    private void SetCurrent(string? path)
    {
        if (path == CurrentPath) return;
        CurrentPath = path;
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    public void Dispose()
    {
        _player.PlaybackEnded -= OnPlaybackEnded;
        _pending?.Cancel();
    }
}
