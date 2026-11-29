using System.Text.Json;
using Sukun.Core;

namespace Sukun.App.Services;

/// <summary>
/// Single-file JSON persistence in <c>%LOCALAPPDATA%\Sukun</c>. Writes are atomic and
/// debounced so a crash can never leave a truncated state document behind.
/// </summary>
public sealed class PersistenceStore : IDisposable
{
    private readonly string _directory;
    private readonly string _statePath;
    private readonly System.Threading.Timer _flushTimer;
    private readonly object _gate = new();
    private SukunState _state = new();
    private bool _dirty;
    private DateTime _lastSave = DateTime.MinValue;

    public PersistenceStore(string? directory = null)
    {
        _directory = directory
                     ?? Environment.GetEnvironmentVariable("SUKUN_DATA_DIR")
                     ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Sukun");
        Directory.CreateDirectory(_directory);
        _statePath = Path.Combine(_directory, "sukun-state.json");
        _flushTimer = new System.Threading.Timer(_ => Flush(), null, Timeout.Infinite, Timeout.Infinite);
        Load();
    }

    public string DirectoryPath => _directory;
    public string StatePath => _statePath;
    public string PrayerCacheDirectory => Path.Combine(_directory, "prayer-cache");

    public SukunState State
    {
        get
        {
            lock (_gate) return _state;
        }
    }

    public void Load()
    {
        try
        {
            if (!File.Exists(_statePath)) return;
            var json = File.ReadAllText(_statePath);
            if (string.IsNullOrWhiteSpace(json)) return;
            var loaded = JsonSerializer.Deserialize<SukunState>(json, SukunJson.Options);
            if (loaded is null) return;
            loaded.Preferences ??= new ErgonomicPreferences();
            loaded.Preferences.Normalize();
            loaded.Stats ??= new DailyErgonomicStats();
            loaded.History ??= new ErgonomicHistory();
            loaded.Adaptation ??= new AdaptationProfile();
            loaded.Integrations ??= new Sukun.Core.Integrations.IntegrationPreferences();
            loaded.Integrations.Normalize();
            lock (_gate) _state = loaded;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            // A corrupt document must never block startup: keep defaults and preserve the bad file.
            TryBackupCorruptFile();
        }
    }

    public void Save(SukunState state)
    {
        lock (_gate)
        {
            _state = state;
            _dirty = true;
        }
        _flushTimer.Change(600, Timeout.Infinite);
    }

    public void MarkDirty()
    {
        lock (_gate) _dirty = true;
        _flushTimer.Change(600, Timeout.Infinite);
    }

    public void Flush()
    {
        SukunState snapshot;
        lock (_gate)
        {
            if (!_dirty) return;
            _dirty = false;
            snapshot = _state;
            _lastSave = DateTime.UtcNow;
        }

        try
        {
            var json = JsonSerializer.Serialize(snapshot, SukunJson.Options);
            var tempPath = _statePath + ".tmp";
            File.WriteAllText(tempPath, json);
            File.Move(tempPath, _statePath, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            lock (_gate) _dirty = true;
        }
    }

    public DateTime LastSaveUtc
    {
        get
        {
            lock (_gate) return _lastSave;
        }
    }

    private void TryBackupCorruptFile()
    {
        try
        {
            if (!File.Exists(_statePath)) return;
            var backup = _statePath + ".corrupt-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
            File.Copy(_statePath, backup, overwrite: true);
        }
        catch
        {
            // Best effort only.
        }
    }

    public void Dispose()
    {
        Flush();
        _flushTimer.Dispose();
    }
}
