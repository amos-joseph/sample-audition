using SampleAudition.Core.Playback;
using SampleAudition.Core.Waveform;
using SampleAudition.Desktop.Platform;

namespace SampleAudition.Desktop.Tests;

/// <summary>A platform whose locations are test folders and whose player records what it was asked to play.</summary>
internal sealed class FakePlatform(IReadOnlyList<ComputerLocation> locations, bool treeHasComputerNode = false) : PlatformServices
{
    public FakePlayer Player { get; } = new();

    public override string ComputerName => treeHasComputerNode ? "This PC" : "This Mac";
    public override string LocationNoun => "location";
    public override bool TreeHasComputerNode => treeHasComputerNode;
    public override IReadOnlyList<ComputerLocation> GetLocations() => locations;
    public override IAudioPlayer CreatePlayer() => Player;

    public override WaveformPeaks LoadWaveform(string path, CancellationToken cancellationToken) =>
        new([-0.5f, -0.25f], [0.5f, 0.25f]);
}

internal sealed class FakePlayer : IAudioPlayer
{
    public List<string> Started { get; } = [];
    public string? Playing { get; private set; }

    public event EventHandler<PlaybackEndedEventArgs>? PlaybackEnded;

    public Task<IPreparedAudio> PrepareAsync(string path, CancellationToken cancellationToken) =>
        Task.FromResult<IPreparedAudio>(new Prepared(path));

    public Task StartAsync(IPreparedAudio audio, TimeSpan startPosition)
    {
        Playing = audio.Path;
        Started.Add(audio.Path);
        return Task.CompletedTask;
    }

    public void Stop() => Playing = null;

    public void Finish()
    {
        Playing = null;
        PlaybackEnded?.Invoke(this, new PlaybackEndedEventArgs(null));
    }

    public TimeSpan Position => TimeSpan.Zero;
    public TimeSpan Duration => TimeSpan.FromSeconds(1);
    public void Seek(TimeSpan position) { }
    public float Volume { get; set; }
    public bool Loop { get; set; }
    public void Dispose() { }

    private sealed record Prepared(string Path) : IPreparedAudio
    {
        public TimeSpan Duration => TimeSpan.FromSeconds(1);
        public void Dispose() { }
    }
}
