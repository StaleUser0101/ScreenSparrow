using System.IO;
using ScreenRecorderLib;

namespace ScreenSparrow.Core;

public sealed record AudioCaptureReport(
    bool SystemAudioRequested,
    string PlaybackDeviceName,
    long SystemAudioPackets,
    long SystemAudioActivePackets,
    double HighestSystemAudioLevel)
{
    public string ActivityDescription => !SystemAudioRequested
        ? "System audio was not selected."
        : SystemAudioPackets == 0 ? "Audio activity could not be verified (no source packets received)."
        : SystemAudioActivePackets == 0 ? "No system audio activity detected in the recording stream."
        : "System audio activity detected in the recording stream.";
}

public sealed class RecordingService : IDisposable
{
    private Recorder? _recorder;
    private string? _temporaryFile;
    private string? _destinationFile;
    private bool _systemAudioRequested;
    private string _playbackDeviceName = "";
    private string? _loopbackSourceId;
    private long _systemAudioPackets;
    private long _systemAudioActivePackets;
    private double _highestSystemAudioLevel;


    public event Action<string, AudioCaptureReport>? Completed;
    public event Action<string>? Failed;
    public event Action<RecorderStatus>? StatusChanged;

    public bool IsActive => _recorder is not null;

    public void Start(CaptureChoice choice, Preferences prefs)
    {
        if (_recorder is not null) throw new InvalidOperationException("A recording is already active.");
        var source = CaptureCatalog.Resolve(choice, prefs.IncludeCursor);
        var output = Path.GetFullPath(prefs.DestinationFolder);
        Directory.CreateDirectory(output);
        VerifyDestination(output);

        // Always resolve the playback device immediately before starting so that docking
        // and undocking between recordings updates the automatic device selection.
        _systemAudioRequested = prefs.AudioMode is "Both" or "System";
        _playbackDeviceName = "";
        _loopbackSourceId = null;
        Interlocked.Exchange(ref _systemAudioPackets, 0);
        Interlocked.Exchange(ref _systemAudioActivePackets, 0);
        Interlocked.Exchange(ref _highestSystemAudioLevel, 0);
        var audioSources = new List<AudioSourceBase>();
        if (_systemAudioRequested)
        {
            var devices = Recorder.GetSystemAudioLoopbackDevices();
            var selected = string.IsNullOrEmpty(prefs.SystemAudioDeviceId)
                ? devices.FirstOrDefault(x => x.IsDefaultDevice)
                : devices.FirstOrDefault(x => x.DeviceName == prefs.SystemAudioDeviceId);
            if (selected is null)
                throw new InvalidOperationException(string.IsNullOrEmpty(prefs.SystemAudioDeviceId)
                    ? "No default Windows playback device was found. Check Windows Sound settings."
                    : "The selected system audio output is not connected. Open Settings and choose Windows default.");
            // Pass the exact endpoint selected by the Windows recorder enumeration,
            // rather than asking the library to resolve its default a second time.
            selected.Volume = (float)Math.Clamp(prefs.SystemVolume, 0d, 2d);
            _loopbackSourceId = selected.ID;
            _playbackDeviceName = selected.FriendlyName;
            audioSources.Add(selected);
        }
        if (prefs.AudioMode is "Both" or "Microphone")
        {
            if (!Recorder.GetSystemAudioCaptureDevices().Any(x => x.IsDefaultDevice))
                throw new InvalidOperationException("Windows has no default microphone. Connect one or select a different audio mode.");
            var mic = CaptureAudioSource.Default;
            // Allow a modest, user-adjustable boost for low-output laptop microphones.
            // More than 1.0x can clip, so keep the maximum bounded and test by listening.
            mic.Volume = (float)Math.Clamp(prefs.MicrophoneVolume, 0d, 4d);
            audioSources.Add(mic);
        }

        var (fps, bitrate) = prefs.Quality switch
        {
            "Standard" => (30, 4_000_000),
            "Maximum" => (60, 14_000_000),
            _ => (60, 8_000_000)
        };

        var options = RecorderOptions.Default;
        options.SourceOptions = new SourceOptions { RecordingSources = new List<RecordingSourceBase> { source } };
        options.OutputOptions = new OutputOptions
        {
            RecorderMode = RecorderMode.Video,
            OutputFrameSize = new ScreenSize(1920, 1080),
            Stretch = prefs.FitMode == "Crop" ? StretchMode.UniformToFill : StretchMode.Uniform
        };
        options.AudioOptions = new AudioOptions
        {
            IsAudioEnabled = audioSources.Count > 0,
            AudioSources = audioSources,
            Channels = AudioChannels.Stereo,
            Bitrate = AudioBitrate.bitrate_128kbps,
            // Enables stream-level audio activity diagnostics; only summary values
            // are retained, never raw captured audio buffers.
            IsAudioPacketPreviewEnabled = _systemAudioRequested
        };
        options.VideoEncoderOptions = new VideoEncoderOptions
        {
            Encoder = new H264VideoEncoder { BitrateMode = H264BitrateControlMode.CBR, EncoderProfile = H264Profile.Main },
            Framerate = fps,
            Bitrate = bitrate,
            // This is a normal, bounded MP4 recording. In v0.1.3, forcing a
            // frame every interval coincided with intermittent frozen video when
            // both audio sources were enabled; allow natural frame pacing.
            IsFixedFramerate = false,
            IsHardwareEncodingEnabled = prefs.HardwareEncoding,
            // Standard MP4 for finished recordings. Fragmented MP4 together
            // with fixed FPS is implicated in upstream 7.0.x stalls.
            // Interrupted files may be harder to recover in this test build.
            IsFragmentedMp4Enabled = false,
            IsThrottlingDisabled = false
        };
        options.MouseOptions = new MouseOptions
        {
            IsMousePointerEnabled = prefs.IncludeCursor,
            IsMouseClicksDetected = prefs.HighlightClicks,
            MouseClickDetectionMode = MouseDetectionMode.Polling,
            MouseClickDetectionRadius = 22,
            MouseClickDetectionDuration = 180
        };
        options.LogOptions = new LogOptions { IsLogEnabled = false };

        var staging = Path.Combine(output, ".ScreenSparrow-in-progress");
        Directory.CreateDirectory(staging);
        _temporaryFile = Path.Combine(staging, Guid.NewGuid().ToString("N") + ".mp4");
        _destinationFile = UniqueDestination(output);
        try
        {
            _recorder = Recorder.CreateRecorder(options);
            _recorder.OnRecordingComplete += OnRecordingComplete;
            _recorder.OnRecordingFailed += OnRecordingFailed;
            if (_systemAudioRequested)
                _recorder.OnAudioPacketRecorded += OnAudioPacketRecorded;
            _recorder.OnStatusChanged += (_, e) => StatusChanged?.Invoke(e.Status);
            _recorder.Record(_temporaryFile);
        }
        catch
        {
            ReleaseRecorder();
            // On a startup failure only remove an empty staging folder. Never
            // delete a possibly recoverable file already created by the recorder.
            RecordingRecovery.CleanupEmpty(output);
            throw;
        }
    }

    public void Pause() => _recorder?.Pause();
    public void Resume() => _recorder?.Resume();
    public void Stop() => _recorder?.Stop();

    // Gain reports actual audio returned by the recorder, not merely the Windows speaker meter.
    // The event runs on a recording thread; do not marshal raw audio or store audio packets.
    private void OnAudioPacketRecorded(object? sender, AudioDataRecordedEventArgs e)
    {
        try
        {
            var source = e.AudioData?.Sources?.FirstOrDefault(x => x.Id == _loopbackSourceId);
            if (source is null) return;
            Interlocked.Increment(ref _systemAudioPackets);
            var gain = Math.Max(0, source.Gain);
            if (gain > 0.003) Interlocked.Increment(ref _systemAudioActivePackets);
            double old;
            do
            {
                old = Interlocked.CompareExchange(ref _highestSystemAudioLevel, 0, 0);
                if (gain <= old) break;
            } while (Interlocked.CompareExchange(ref _highestSystemAudioLevel, gain, old) != old);
        }
        catch { /* Never let optional diagnostic processing break a recording. */ }
    }

    private void OnRecordingComplete(object? sender, RecordingCompleteEventArgs args)
    {
        try
        {
            var source = string.IsNullOrWhiteSpace(args.FilePath) ? _temporaryFile : args.FilePath;
            if (source is null || !File.Exists(source))
                throw new IOException("The video file could not be found after recording.");
            var final = _destinationFile ?? throw new IOException("No destination was reserved.");
            // Explicit overwrite=false: even races or conflicts must never overwrite an existing file.
            File.Move(source, final, false);
            // Remove only an EMPTY staging folder. Other interrupted recordings
            // remain untouched for the recovery review on the next launch.
            RecordingRecovery.CleanupEmpty(Path.GetDirectoryName(final)!);
            var report = new AudioCaptureReport(
                _systemAudioRequested,
                _playbackDeviceName,
                Interlocked.Read(ref _systemAudioPackets),
                Interlocked.Read(ref _systemAudioActivePackets),
                Interlocked.CompareExchange(ref _highestSystemAudioLevel, 0, 0));
            Completed?.Invoke(final, report);
        }
        catch (Exception ex)
        {
            Failed?.Invoke($"The recording could not be moved to its final folder: {ex.Message}. Check the in-progress folder before deleting anything.");
        }
        finally { ReleaseRecorder(); }
    }

    private void OnRecordingFailed(object? sender, RecordingFailedEventArgs args)
    {
        Failed?.Invoke($"Recording stopped unexpectedly: {args.Error}. A partial file may remain in the in-progress folder.");
        ReleaseRecorder();
    }

    private void ReleaseRecorder()
    {
        _recorder = null;
        _temporaryFile = null;
        _destinationFile = null;
    }

    private static string UniqueDestination(string directory)
    {
        var stamp = DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss");
        for (var i = 0; i < 1000; i++)
        {
            var suffix = i == 0 ? "" : $"_{i:D3}";
            var candidate = Path.Combine(directory, $"Recording_{stamp}{suffix}.mp4");
            if (!File.Exists(candidate)) return candidate;
        }
        return Path.Combine(directory, $"Recording_{stamp}_{Guid.NewGuid():N}.mp4");
    }

    private static void VerifyDestination(string folder)
    {
        // A short write check catches permissions and disconnected destinations early.
        var test = Path.Combine(folder, $".ss-write-test-{Guid.NewGuid():N}");
        try { using (File.Create(test)) { } }
        finally { if (File.Exists(test)) File.Delete(test); }

        var root = Path.GetPathRoot(folder);
        if (!string.IsNullOrEmpty(root))
        {
            try
            {
                var drive = new DriveInfo(root);
                if (drive.IsReady && drive.AvailableFreeSpace < 512L * 1024 * 1024)
                    throw new IOException("Less than 512 MB of storage is available. Free space before recording.");
            }
            catch (ArgumentException) { /* Network path: the write test above is authoritative for now. */ }
        }
    }

    public void Dispose() => _recorder?.Stop();
}
