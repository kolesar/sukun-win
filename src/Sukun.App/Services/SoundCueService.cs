using System.Media;
using System.Reflection;
using Sukun.Core;
using Sukun.Core.Audio;

namespace Sukun.App.Services;

/// <summary>
/// Plays the synthesized chimes and optional spoken cues. Mirrors the macOS mute rules:
/// sounds are suppressed in calls / Focus unless explicitly urgent.
/// Speech uses SAPI 5 through late-bound COM so the app needs no extra packages.
/// </summary>
public sealed class SoundCueService : IDisposable
{
    private const int SvsFlagsAsync = 1;
    private const int SvsFlagsPurgeBeforeSpeak = 2;

    private readonly Dictionary<(SoundTheme Theme, SoundCueKind Cue, int GainBucket), byte[]> _cache = new();
    private readonly Type? _voiceType = Type.GetTypeFromProgID("SAPI.SpVoice");
    private object? _voice;
    private SoundPlayer? _player;
    private readonly object _gate = new();

    public void Play(SoundCueKind cue, ErgonomicPreferences preferences,
        bool isSuppressedByContext, bool sessionMuted = false, bool ignoreCallFocusSuppression = false)
    {
        if (sessionMuted || !preferences.SoundEnabled) return;
        if (!ignoreCallFocusSuppression && preferences.MuteSoundsInCallsOrFocus && isSuppressedByContext) return;

        var volume = Math.Clamp(preferences.SoundVolume, 0.05, 1.0);
        var bucket = (int)Math.Round(volume * 20);
        var key = (preferences.SoundTheme, cue, bucket);
        if (!_cache.TryGetValue(key, out var wav))
        {
            var gain = bucket / 20.0;
            wav = SoundCueSynth.Synthesize(cue, preferences.SoundTheme, gain) ?? Array.Empty<byte>();
            _cache[key] = wav;
        }
        if (wav.Length == 0) return;

        lock (_gate)
        {
            _player?.Dispose();
            var stream = new MemoryStream(wav, writable: false);
            _player = new SoundPlayer(stream);
            try
            {
                _player.Play();
            }
            catch
            {
                // Audio device may be unavailable (RDP, exclusive mode).
            }
        }
    }

    public void SpeakCue(string? text, ErgonomicPreferences preferences,
        bool isSuppressedByContext, bool sessionMuted = false)
    {
        var trimmed = (text ?? string.Empty).Trim();
        if (trimmed.Length == 0 || sessionMuted || !preferences.VoiceCoachEnabled) return;
        if (preferences.MuteSoundsInCallsOrFocus && isSuppressedByContext) return;

        try
        {
            var voice = EnsureVoice();
            if (voice is null || _voiceType is null) return;

            var volume = (int)Math.Clamp((preferences.SoundVolume + 0.15) * 100, 35, 95);
            _voiceType.InvokeMember("Volume", BindingFlags.SetProperty, null, voice, new object[] { volume });
            _voiceType.InvokeMember("Rate", BindingFlags.SetProperty, null, voice, new object[] { -2 });
            _voiceType.InvokeMember("Speak", BindingFlags.InvokeMethod, null, voice,
                new object[] { trimmed, SvsFlagsAsync | SvsFlagsPurgeBeforeSpeak });
        }
        catch
        {
            // Speech is optional; never let it break a break.
        }
    }

    public void StopSpeaking()
    {
        try
        {
            if (_voice is null || _voiceType is null) return;
            _voiceType.InvokeMember("Speak", BindingFlags.InvokeMethod, null, _voice,
                new object[] { string.Empty, SvsFlagsPurgeBeforeSpeak });
        }
        catch
        {
            // ignored
        }
    }

    private object? EnsureVoice()
    {
        if (_voice is not null) return _voice;
        if (_voiceType is null) return null;
        try
        {
            _voice = Activator.CreateInstance(_voiceType);
            return _voice;
        }
        catch
        {
            return null;
        }
    }

    public void Dispose()
    {
        StopSpeaking();
        lock (_gate)
        {
            _player?.Dispose();
            _player = null;
        }
        if (_voice is not null)
        {
            try
            {
                System.Runtime.InteropServices.Marshal.ReleaseComObject(_voice);
            }
            catch
            {
                // ignored
            }
            _voice = null;
        }
    }
}
