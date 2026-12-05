// ⠀
// StorageService.cs
// TiAnomalyInstaller.Logic.Services
// 
// Created by the_timick on 17.01.2026.
// ⠀

using System.Collections.Concurrent;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using System.Text.Json;
using Ardalis.SmartEnum;
using TiAnomalyInstaller.Logic.Services.IO;
using TiAnomalyInstaller.Logic.Services.Paths;

namespace TiAnomalyInstaller.Logic.Services;

/// <summary>
/// Доступные ключи для Storage
/// </summary>
public class StorageServiceKey: SmartEnum<StorageServiceKey>
{
    public static readonly StorageServiceKey ProfileUrl = new(nameof(ProfileUrl), 0);
    public static readonly StorageServiceKey Version = new(nameof(Version), 1);
    public static readonly StorageServiceKey InstallationIncomplete = new(nameof(InstallationIncomplete), 2);
    public static readonly StorageServiceKey InstalledProfileUrl = new(nameof(InstalledProfileUrl), 3);

    // ─────────────── Lifecycle ───────────────

    private StorageServiceKey(string name, int value) : base(name, value) { }
}

/// <summary>
/// Интерфейс для работы с хранилищем данных.
/// Предоставляет методы для установки, получения, удаления и управления данными в хранилище.
/// </summary>
public interface IStorageService
{
    void ApplyAndSave(IReadOnlyDictionary<StorageServiceKey, object?> changes);
    /// <summary>
    /// Устанавливает значение для указанного ключа.
    /// </summary>
    /// <typeparam name="T">Тип значения.</typeparam>
    /// <param name="key">Ключ, по которому будет сохранено значение.</param>
    /// <param name="value">Значение для сохранения. Если значение null, ключ будет удалён из хранилища.</param>
    void Set<T>(StorageServiceKey key, T? value);

    /// <summary>
    /// Получает значение из хранилища по указанному ключу.
    /// </summary>
    /// <typeparam name="T">Ожидаемый тип значения.</typeparam>
    /// <param name="key">Ключ, по которому будет получено значение.</param>
    /// <param name="defaultValue">Значение по умолчанию, возвращаемое, если ключ отсутствует.</param>
    /// <returns>Значение, связанное с ключом, или значение по умолчанию, если ключ отсутствует.</returns>
    T? Get<T>(StorageServiceKey key, T? defaultValue = default);

    /// <summary>
    /// Получает строковое значение из хранилища по указанному ключу.
    /// </summary>
    /// <param name="key">Ключ, по которому будет получено значение.</param>
    /// <param name="defaultValue">Значение по умолчанию, возвращаемое, если ключ отсутствует.</param>
    /// <returns>Строковое значение, связанное с ключом, или значение по умолчанию, если ключ отсутствует.</returns>
    string? GetString(StorageServiceKey key, string? defaultValue = null);

    /// <summary>
    /// Получает целочисленное значение из хранилища по указанному ключу.
    /// </summary>
    /// <param name="key">Ключ, по которому будет получено значение.</param>
    /// <param name="defaultValue">Значение по умолчанию, возвращаемое, если ключ отсутствует.</param>
    /// <returns>Целочисленное значение, связанное с ключом, или значение по умолчанию, если ключ отсутствует.</returns>
    int GetInt(StorageServiceKey key, int defaultValue = 0);

    /// <summary>
    /// Получает значение типа long из хранилища по указанному ключу.
    /// </summary>
    /// <param name="key">Ключ, по которому будет получено значение.</param>
    /// <param name="defaultValue">Значение по умолчанию, возвращаемое, если ключ отсутствует.</param>
    /// <returns>Значение типа long, связанное с ключом, или значение по умолчанию, если ключ отсутствует.</returns>
    long GetLong(StorageServiceKey key, long defaultValue = 0);

    /// <summary>
    /// Получает значение типа double из хранилища по указанному ключу.
    /// </summary>
    /// <param name="key">Ключ, по которому будет получено значение.</param>
    /// <param name="defaultValue">Значение по умолчанию, возвращаемое, если ключ отсутствует.</param>
    /// <returns>Значение типа double, связанное с ключом, или значение по умолчанию, если ключ отсутствует.</returns>
    double GetDouble(StorageServiceKey key, double defaultValue = 0);

    /// <summary>
    /// Получает булево значение из хранилища по указанному ключу.
    /// </summary>
    /// <param name="key">Ключ, по которому будет получено значение.</param>
    /// <param name="defaultValue">Значение по умолчанию, возвращаемое, если ключ отсутствует.</param>
    /// <returns>Булево значение, связанное с ключом, или значение по умолчанию, если ключ отсутствует.</returns>
    bool GetBool(StorageServiceKey key, bool defaultValue = false);

    /// <summary>
    /// Получает значение типа DateTime из хранилища по указанному ключу.
    /// </summary>
    /// <param name="key">Ключ, по которому будет получено значение.</param>
    /// <param name="defaultValue">Значение по умолчанию, возвращаемое, если ключ отсутствует.</param>
    /// <returns>Значение типа DateTime, связанное с ключом, или значение по умолчанию, если ключ отсутствует.</returns>
    DateTime GetDateTime(StorageServiceKey key, DateTime defaultValue = default);

    /// <summary>
    /// Проверяет, существует ли значение для указанного ключа в хранилище.
    /// </summary>
    /// <param name="key">Ключ для проверки.</param>
    /// <returns>True, если значение существует, иначе False.</returns>
    bool Contains(StorageServiceKey key);

    /// <summary>
    /// Удаляет значение из хранилища по указанному ключу.
    /// </summary>
    /// <param name="key">Ключ, значение которого нужно удалить.</param>
    void Remove(StorageServiceKey key);

    /// <summary>
    /// Очищает все данные из хранилища.
    /// </summary>
    void Clear();

    /// <summary>
    /// Сохраняет текущее состояние хранилища в файл.
    /// </summary>
    void Save();

    /// <summary>
    /// Перезагружает данные из файла в хранилище.
    /// </summary>
    void Reload();
}

public partial class StorageService: IDisposable
{
    private readonly string _filePath;
    private readonly IInstallationPaths _paths;
    private readonly IInstallationPathPolicy _pathPolicy;
    private readonly JsonSerializerOptions _jsonOptions;
    private readonly Lock _lock = new();
    private readonly ConcurrentDictionary<string, object?> _cache = new();
    private bool _isDirty;
    private bool _recoveredFromBackup;
    private readonly ILogger _logger;

    private readonly IAtomicFileWriter _writer;
    public StorageService(IInstallationPaths paths, IInstallationPathPolicy pathPolicy, ILogger<StorageService> logger,
        IAtomicFileWriter writer)
    {
        _writer = writer;
        _paths = paths;
        _pathPolicy = pathPolicy;
        _filePath = paths.StorageFile;
        _jsonOptions = new JsonSerializerOptions {
            WriteIndented = true,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            Converters = { new JsonStringEnumConverter() }
        };
        _logger = logger;
        
        _pathPolicy.EnsureContained(paths.Root, paths.Storage);
        Directory.CreateDirectory(paths.Storage);
        Load();
    }
    
    public void Dispose()
    {
        SaveIfDirty();
        GC.SuppressFinalize(this);
    }
}

// ────────────────────────────────────────────────
// IStorageService
// ────────────────────────────────────────────────

public partial class StorageService: IStorageService
{
    public void ApplyAndSave(IReadOnlyDictionary<StorageServiceKey, object?> changes)
    {
        lock (_lock)
        {
            var snapshot = _cache.ToDictionary(pair => pair.Key, pair => pair.Value);
            foreach (var pair in changes)
            {
                if (pair.Value is null) snapshot.Remove(pair.Key.Name);
                else snapshot[pair.Key.Name] = pair.Value;
            }
            Persist(snapshot);
            _cache.Clear();
            foreach (var pair in snapshot) _cache[pair.Key] = pair.Value;
            _isDirty = false;
        }
    }
    public void Set<T>(StorageServiceKey key, T? value)
    {
        lock (_lock)
        {
            if (value == null)
                _cache.TryRemove(key.Name, out _);
            else
                _cache[key.Name] = value;
            _isDirty = true;
        }
    }

    public T? Get<T>(StorageServiceKey key, T? defaultValue = default)
    {
        lock (_lock)
        {
            if (!_cache.TryGetValue(key.Name, out var rawValue))
                return defaultValue;
            try
            {
                return rawValue switch {
                    JsonElement je => je.Deserialize<T>(_jsonOptions),
                    T val => val,
                    _ => JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(rawValue, _jsonOptions), _jsonOptions)
                };
            }
            catch
            {
                return defaultValue;
            }
        }
    }
    
    public string? GetString(StorageServiceKey key, string? defaultValue = null)
        => Get(key, defaultValue);
    public int GetInt(StorageServiceKey key, int defaultValue = 0)
        => Get(key, defaultValue);
    public long GetLong(StorageServiceKey key, long defaultValue = 0)
        => Get(key, defaultValue);
    public double GetDouble(StorageServiceKey key, double defaultValue = 0)
        => Get(key, defaultValue);
    public bool GetBool(StorageServiceKey key, bool defaultValue = false)
        => Get(key, defaultValue);
    public DateTime GetDateTime(StorageServiceKey key, DateTime defaultValue = default)
        => Get(key, defaultValue);

    public bool Contains(StorageServiceKey key)
    {
        lock (_lock) return _cache.ContainsKey(key.Name);
    }

    public void Remove(StorageServiceKey key)
    {
        lock (_lock)
        {
            if (_cache.TryRemove(key.Name, out _))
                _isDirty = true;
        }
    }

    public void Clear()
    {
        lock (_lock)
        {
            _cache.Clear();
            _isDirty = true;
        }
    }
    
    public void Reload() => Load();
    public void Save() => SaveIfDirty();
}

// ────────────────────────────────────────────────
// Private Methods
// ────────────────────────────────────────────────

public partial class StorageService
{
    private void Load()
    {
        lock (_lock)
        {
            Dictionary<string, JsonElement>? loaded = null;
            Exception? failure = null;
            foreach (var candidate in new[] { _filePath, _filePath + ".bak" })
            {
                _pathPolicy.EnsureContained(_paths.Storage, candidate);
                if (!File.Exists(candidate)) continue;
                try
                {
                    loaded = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(File.ReadAllText(candidate), _jsonOptions)
                        ?? throw new InvalidDataException("Storage must be a JSON object.");
                    _recoveredFromBackup = candidate != _filePath;
                    break;
                }
                catch (Exception ex) when (ex is IOException or JsonException or InvalidDataException)
                {
                    failure = ex;
                    _logger.LogWarning(ex, "Could not read storage {File}", candidate);
                }
            }
            if (loaded is null && failure is not null)
                throw new InvalidDataException("Neither storage nor its backup could be loaded.", failure);
            _cache.Clear();
            if (loaded is not null)
                foreach (var pair in loaded) _cache[pair.Key] = pair.Value;
            // A backup may predate the dirty marker committed before a partial merge or delete.
            if (_recoveredFromBackup)
                _cache[StorageServiceKey.InstallationIncomplete.Name] = true;
            _isDirty = false;
        }
    }

    private void SaveIfDirty()
    {
        lock (_lock)
        {
            if (!_isDirty) return;
            Persist(_cache.ToDictionary(pair => pair.Key, pair => pair.Value));
            _isDirty = false;
        }
    }

    private void Persist(Dictionary<string, object?> snapshot)
    {
        _pathPolicy.EnsureContained(_paths.Storage, _filePath);
        if (_recoveredFromBackup && File.Exists(_filePath))
        {
            var corrupt = _filePath + ".corrupt-" + Guid.NewGuid().ToString("N");
            _pathPolicy.EnsureContained(_paths.Storage, corrupt);
            File.Move(_filePath, corrupt);
        }
        _writer.Write(_filePath, JsonSerializer.Serialize(snapshot, _jsonOptions));
        _recoveredFromBackup = false;
    }
}
