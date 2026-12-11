using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using KeyBoxer.Models;

namespace KeyBoxer.Services;

public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public SettingsStore(string? filePath = null)
    {
        FilePath = string.IsNullOrWhiteSpace(filePath)
            ? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "KeyBoxer",
                "settings.json")
            : filePath;
    }

    public string FilePath { get; }

    public AppSettings Load()
    {
        try
        {
            if (!File.Exists(FilePath))
            {
                return AppSettings.CreateDefault();
            }

            var jsonText = File.ReadAllText(FilePath);
            var loaded = JsonSerializer.Deserialize<AppSettings>(jsonText, SerializerOptions);
            if (loaded is null)
            {
                return AppSettings.CreateDefault();
            }

            loaded.Normalize();
            return loaded;
        }
        catch
        {
            return AppSettings.CreateDefault();
        }
    }

    public void Save(AppSettings settings)
    {
        var snapshot = settings.Clone();
        snapshot.Normalize();

        var directoryPath = Path.GetDirectoryName(FilePath);
        if (!string.IsNullOrEmpty(directoryPath))
        {
            Directory.CreateDirectory(directoryPath);
        }

        var tempFilePath = $"{FilePath}.tmp.{Guid.NewGuid():N}";
        try
        {
            var jsonText = JsonSerializer.Serialize(snapshot, SerializerOptions);
            File.WriteAllText(tempFilePath, jsonText);
            File.Move(tempFilePath, FilePath, overwrite: true);
        }
        finally
        {
            if (File.Exists(tempFilePath))
            {
                try
                {
                    File.Delete(tempFilePath);
                }
                catch
                {
                }
            }
        }
    }
}
