using AtelierDofus.Core.Imaging;

namespace AtelierDofus.Core.Inventories;

public sealed class CharacterItemsRecorder(ItemListWatcher watcher, CharacterItemsArchive archive, TimeSpan saveInterval)
{
    private CharacterItems? current;
    private bool hasChanges;
    private DateTimeOffset savedAt;

    public bool SeesList => watcher.SeesList;

    public async Task ObserveAsync(string character, PixelImage frame, DateTimeOffset now, CancellationToken cancellation = default)
    {
        if (current is not null && current.Character != character) Leave();
        var sights = await watcher.ObserveAsync(frame, now, cancellation).ConfigureAwait(false);
        foreach (var sight in sights)
        {
            current ??= archive.Load(character);
            current.Note(sight, now);
            hasChanges = true;
        }
        if (!watcher.SeesList) Leave();
        else if (hasChanges && now - savedAt >= saveInterval) Save(now);
    }

    public void Leave()
    {
        if (hasChanges) Save(savedAt);
        current = null;
        watcher.Forget();
    }

    private void Save(DateTimeOffset now)
    {
        archive.Save(current!);
        hasChanges = false;
        savedAt = now;
    }
}
