using System.IO;
using System.Text.Json;

namespace KeyBoxer.Services;

public sealed class PeakHistoryStore
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    public PeakHistoryStore(string? filePath = null)
    {
        FilePath = string.IsNullOrWhiteSpace(filePath)
            ? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "KeyBoxer",
                "peak-history.json")
            : filePath;
    }

    public string FilePath { get; }

    public HourlyPeakHistory Load(DateTimeOffset nowUtc)
    {
        var history = new HourlyPeakHistory();
        try
        {
            if (!File.Exists(FilePath))
            {
                return history;
            }

            var jsonText = File.ReadAllText(FilePath);
            var entries = JsonSerializer.Deserialize<List<HourlyPeakEntry>>(jsonText, SerializerOptions);
            if (entries is not null)
            {
                history.LoadEntries(entries, nowUtc);
            }
        }
        catch
        {
        }

        return history;
    }

    public void Save(HourlyPeakHistory history, DateTimeOffset nowUtc)
    {
        var entries = history.ExportEntries(nowUtc);
        var directoryPath = Path.GetDirectoryName(FilePath);
        if (!string.IsNullOrEmpty(directoryPath))
        {
            Directory.CreateDirectory(directoryPath);
        }

        var tempFilePath = $"{FilePath}.tmp.{Guid.NewGuid():N}";
        try
        {
            var jsonText = JsonSerializer.Serialize(entries, SerializerOptions);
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
