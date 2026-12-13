using System.Text.Json;

namespace NextPad.Core.Services;

public sealed class JsonStore<T> where T : class, new()
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };

    private readonly string _filePath;
    private readonly object _sync = new();

    public JsonStore(string filePath)
    {
        _filePath = filePath;
    }

    public T Load()
    {
        lock (_sync)
        {
            try
            {
                if (!File.Exists(_filePath))
                    return new T();

                var json = File.ReadAllText(_filePath);
                return JsonSerializer.Deserialize<T>(json, SerializerOptions) ?? new T();
            }
            catch
            {
                // Preserve corrupted file as backup instead of crashing
                TryBackupCorruptedFile();
                return new T();
            }
        }
    }

    public void Save(T value)
    {
        lock (_sync)
        {
            var dir = Path.GetDirectoryName(_filePath);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);

            var tempPath = $"{_filePath}.tmp.{Guid.NewGuid():N}";
            var json = JsonSerializer.Serialize(value, SerializerOptions);
            File.WriteAllText(tempPath, json);
            File.Move(tempPath, _filePath, overwrite: true);
        }
    }

    public string ExportJson(T value) => JsonSerializer.Serialize(value, SerializerOptions);

    public T? ImportJson(string json) => JsonSerializer.Deserialize<T>(json, SerializerOptions);

    private void TryBackupCorruptedFile()
    {
        try
        {
            if (File.Exists(_filePath))
            {
                var backup = $"{_filePath}.corrupt.{DateTime.UtcNow:yyyyMMddHHmmss}.bak";
                File.Copy(_filePath, backup, overwrite: true);
            }
        }
        catch
        {
            // Ignore backup failures
        }
    }
}
