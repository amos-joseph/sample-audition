using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using SampleAudition.Core.Listing;
using SampleAudition.Core.Metadata;
using SampleAudition.Core.Waveform;

namespace SampleAudition.Desktop.ViewModels;

public enum EntryKind
{
    Drive,
    Home,
    Folder,
    Sample,
}

/// <summary>One row in the sample list: a location (drive, volume, home), a subfolder, or an audio file.</summary>
public sealed partial class EntryViewModel(EntryKind kind, string name, string fullPath, long? sizeBytes = null)
    : ObservableObject, ISortableEntry
{
    public EntryKind Kind { get; } = kind;
    public string Name { get; } = name;
    public string FullPath { get; } = fullPath;
    public long? SizeBytes { get; } = sizeBytes;

    public bool IsFolder => Kind != EntryKind.Sample;
    public bool IsSample => Kind == EntryKind.Sample;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DurationText), nameof(SampleRateText), nameof(BitDepthText),
        nameof(ChannelsText), nameof(BpmText), nameof(KeyText))]
    public partial SampleMetadata? Metadata { get; set; }

    /// <summary>Why the file can't be read or played; null when it's fine.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsBroken), nameof(Glyph))]
    public partial string? Error { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Glyph))]
    public partial bool IsPlaying { get; set; }

    /// <summary>Cached waveform, computed the first time the sample is selected.</summary>
    public WaveformPeaks? Peaks { get; set; }

    public bool IsBroken => Error is not null;

    public Geometry? Glyph => Kind switch
    {
        EntryKind.Drive => Glyphs.Drive,
        EntryKind.Home => Glyphs.Home,
        EntryKind.Folder => Glyphs.Folder,
        _ when IsPlaying => Glyphs.Playing,
        _ when IsBroken => Glyphs.Warning,
        _ => Glyphs.Audio,
    };

    public string DurationText => DisplayFormat.Duration(Metadata?.Duration);
    public string SampleRateText => DisplayFormat.SampleRate(Metadata?.SampleRate);
    public string BitDepthText => DisplayFormat.BitDepth(Metadata?.BitDepth);
    public string ChannelsText => DisplayFormat.Channels(Metadata?.Channels);
    public string BpmText => DisplayFormat.Bpm(Metadata?.Bpm);
    public string KeyText => Metadata?.Key ?? "";
    public string SizeText => DisplayFormat.FileSize(SizeBytes);
}
