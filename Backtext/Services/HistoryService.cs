using System.Collections.ObjectModel;
using Backtext.Models;

namespace Backtext.Services;

public sealed class HistoryService
{
    public ObservableCollection<TranscriptionResult> Entries { get; } = new();

    public void Add(TranscriptionResult result, int maxEntries)
    {
        App.Current.Dispatcher.Invoke(() =>
        {
            Entries.Insert(0, result);
            while (Entries.Count > maxEntries) Entries.RemoveAt(Entries.Count - 1);
        });
    }
}
