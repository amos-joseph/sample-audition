using NAudio.Wave;
using SampleAudition.Core.Playback;

namespace SampleAudition.Core.Tests;

public class PlaybackControllerTests
{
    private readonly FakePlayer _player = new();
    private readonly PlaybackController _controller;

    public PlaybackControllerTests() => _controller = new PlaybackController(_player);

    [Fact]
    public async Task Play_starts_the_sample()
    {
        await _controller.PlayAsync("/s/kick.wav");

        Assert.Equal("/s/kick.wav", _player.Playing);
        Assert.Equal("/s/kick.wav", _controller.CurrentPath);
    }

    [Fact]
    public async Task Toggle_on_another_sample_replaces_the_current_one()
    {
        await _controller.ToggleAsync("/s/kick.wav");
        await _controller.ToggleAsync("/s/snare.wav");

        Assert.Equal("/s/snare.wav", _player.Playing);
        Assert.Equal(["/s/kick.wav", "/s/snare.wav"], _player.Started);
    }

    [Fact]
    public async Task Toggle_on_the_playing_sample_stops_it()
    {
        await _controller.ToggleAsync("/s/kick.wav");
        await _controller.ToggleAsync("/s/kick.wav");

        Assert.Null(_player.Playing);
        Assert.False(_controller.IsPlaying);
    }

    [Fact]
    public async Task Natural_end_clears_current_sample()
    {
        await _controller.PlayAsync("/s/kick.wav");
        int changes = 0;
        _controller.StateChanged += (_, _) => changes++;

        _player.FinishPlayback();

        Assert.False(_controller.IsPlaying);
        Assert.Equal(1, changes);
        // After it ends, a click plays it again rather than "stopping" it.
        await _controller.ToggleAsync("/s/kick.wav");
        Assert.Equal("/s/kick.wav", _player.Playing);
    }

    [Fact]
    public async Task Only_the_latest_of_several_rapid_requests_plays()
    {
        _player.HoldPrepares = true;
        var first = _controller.PlayAsync("/s/1.wav");
        var second = _controller.PlayAsync("/s/2.wav");
        var third = _controller.PlayAsync("/s/3.wav");

        // Complete the prepares out of order.
        _player.CompletePrepare("/s/3.wav");
        _player.CompletePrepare("/s/1.wav");
        _player.CompletePrepare("/s/2.wav");
        await Task.WhenAll(first, second, third);

        Assert.Equal(["/s/3.wav"], _player.Started);
        Assert.Equal("/s/3.wav", _controller.CurrentPath);
        Assert.All(_player.Prepared.Where(p => p.Path != "/s/3.wav"), p => Assert.True(p.Disposed));
    }

    [Fact]
    public async Task Stop_while_preparing_prevents_playback()
    {
        _player.HoldPrepares = true;
        var play = _controller.PlayAsync("/s/1.wav");

        _controller.Stop();
        _player.CompletePrepare("/s/1.wav");
        await play;

        Assert.Empty(_player.Started);
        Assert.False(_controller.IsPlaying);
    }

    [Fact]
    public async Task Failure_to_open_raises_PlaybackFailed_and_clears_state()
    {
        _player.FailPaths.Add("/s/bad.wav");
        PlaybackFailedEventArgs? failure = null;
        _controller.PlaybackFailed += (_, e) => failure = e;

        await _controller.PlayAsync("/s/bad.wav");

        Assert.NotNull(failure);
        Assert.Equal("/s/bad.wav", failure.Path);
        Assert.False(_controller.IsPlaying);
    }

    [Fact]
    public async Task Playback_error_raises_PlaybackFailed()
    {
        await _controller.PlayAsync("/s/kick.wav");
        PlaybackFailedEventArgs? failure = null;
        _controller.PlaybackFailed += (_, e) => failure = e;

        _player.FinishPlayback(new InvalidOperationException("device gone"));

        Assert.Equal("device gone", failure?.Error.Message);
    }

    [Fact]
    public async Task Play_can_start_from_a_position()
    {
        await _controller.PlayAsync("/s/kick.wav", TimeSpan.FromSeconds(1.5));

        Assert.Equal(TimeSpan.FromSeconds(1.5), _player.StartPosition);
    }

    private sealed class FakePlayer : IAudioPlayer
    {
        private readonly Dictionary<string, TaskCompletionSource> _held = [];

        public bool HoldPrepares { get; set; }
        public HashSet<string> FailPaths { get; } = [];
        public List<FakeAudio> Prepared { get; } = [];
        public List<string> Started { get; } = [];
        public string? Playing { get; private set; }
        public TimeSpan StartPosition { get; private set; }

        public event EventHandler<PlaybackEndedEventArgs>? PlaybackEnded;

        public async Task<IPreparedAudio> PrepareAsync(string path, CancellationToken cancellationToken)
        {
            if (HoldPrepares)
            {
                var tcs = new TaskCompletionSource();
                _held[path] = tcs;
                await tcs.Task;
            }
            if (FailPaths.Contains(path)) throw new InvalidDataException("bad file");
            var audio = new FakeAudio(path);
            Prepared.Add(audio);
            return audio;
        }

        public void CompletePrepare(string path) => _held[path].SetResult();

        public Task StartAsync(IPreparedAudio audio, TimeSpan startPosition)
        {
            Started.Add(audio.Path);
            Playing = audio.Path;
            StartPosition = startPosition;
            return Task.CompletedTask;
        }

        public void Stop() => Playing = null;

        public void FinishPlayback(Exception? error = null)
        {
            Playing = null;
            PlaybackEnded?.Invoke(this, new PlaybackEndedEventArgs(error));
        }

        public TimeSpan Position => TimeSpan.Zero;
        public TimeSpan Duration => TimeSpan.FromSeconds(1);
        public void Seek(TimeSpan position) { }
        public float Volume { get; set; }
        public bool Loop { get; set; }
        public void Dispose() { }
    }

    private sealed class FakeAudio(string path) : IPreparedAudio
    {
        public string Path { get; } = path;
        public TimeSpan Duration => TimeSpan.FromSeconds(1);
        public bool Disposed { get; private set; }
        public void Dispose() => Disposed = true;
    }
}

public class LoopingSampleProviderTests
{
    [Fact]
    public void Plays_once_when_not_looping()
    {
        var source = new ArraySampleProvider([1, 2, 3]);
        var looping = new LoopingSampleProvider(source, source.Rewind);

        var buffer = new float[8];
        Assert.Equal(3, looping.Read(buffer));
        Assert.Equal(0, looping.Read(buffer));
    }

    [Fact]
    public void Repeats_seamlessly_when_looping()
    {
        var source = new ArraySampleProvider([1, 2, 3]);
        var looping = new LoopingSampleProvider(source, source.Rewind) { Loop = true };

        var buffer = new float[8];
        Assert.Equal(8, looping.Read(buffer));
        Assert.Equal([1, 2, 3, 1, 2, 3, 1, 2], buffer);
    }

    [Fact]
    public void Turning_loop_off_lets_playback_finish()
    {
        var source = new ArraySampleProvider([1, 2, 3]);
        var looping = new LoopingSampleProvider(source, source.Rewind) { Loop = true };
        var buffer = new float[2];
        looping.Read(buffer);

        looping.Loop = false;

        Assert.Equal(1, looping.Read(buffer)); // the remaining "3"
        Assert.Equal(0, looping.Read(buffer));
    }

    [Fact]
    public void Empty_source_does_not_spin_forever()
    {
        var source = new ArraySampleProvider([]);
        var looping = new LoopingSampleProvider(source, source.Rewind) { Loop = true };

        Assert.Equal(0, looping.Read(new float[4]));
    }
}

/// <summary>A mono in-memory sample source.</summary>
internal sealed class ArraySampleProvider(float[] samples, int channels = 1) : ISampleProvider
{
    private int _position;

    public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(44100, channels);

    public int Read(Span<float> buffer)
    {
        int n = Math.Min(buffer.Length, samples.Length - _position);
        samples.AsSpan(_position, n).CopyTo(buffer);
        _position += n;
        return n;
    }

    public void Rewind() => _position = 0;
}
