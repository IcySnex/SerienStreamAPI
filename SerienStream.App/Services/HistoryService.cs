using System.Collections.ObjectModel;
using System.Text.Json;
using System.Text.Json.Serialization;
using SerienStream.App.Models;

namespace SerienStream.App.Services;

public class HistoryService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() }
    };

    public ObservableCollection<HistoryEntry> Entries { get; } = [];

    public void Load()
    {
        AppPaths.EnsureRoot();
        Entries.Clear();

        if (!File.Exists(AppPaths.HistoryFile))
            return;

        try
        {
            var json = File.ReadAllText(AppPaths.HistoryFile);
            var list = JsonSerializer.Deserialize<List<HistoryEntry>>(json, JsonOptions) ?? [];
            foreach (var entry in list.OrderByDescending(e => e.CompletedAt))
                Entries.Add(entry);
        }
        catch
        {
            // ignore corrupt history
        }
    }

    public void Add(HistoryEntry entry)
    {
        Entries.Insert(0, entry);
        Save();
    }

    public void Clear()
    {
        Entries.Clear();
        Save();
    }

    public void Remove(HistoryEntry entry)
    {
        Entries.Remove(entry);
        Save();
    }

    private void Save()
    {
        AppPaths.EnsureRoot();
        var json = JsonSerializer.Serialize(Entries.ToList(), JsonOptions);
        File.WriteAllText(AppPaths.HistoryFile, json);
    }
}
