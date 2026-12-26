using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace AtelierDofus.Core.Inventories;

public sealed class CharacterItemsArchive(string folder)
{
    private const int CurrentFormat = 1;
    private const int MostItems = 20_000;
    private const int BufferSize = 1 << 16;
    private const int NotRead = -1;
    private const string Extension = ".objets";

    private readonly Lock access = new();

    public event Action<CharacterItems>? Changed;

    public CharacterItems Load(string character) => Read(FileOf(character)) is { } saved && saved.Character == character ? saved : new(character, []);

    public IReadOnlyList<CharacterItems> LoadAll() => ReadEach(items => items);

    public IReadOnlyList<CharacterReadings> LoadReadings() => ReadEach(CharacterReadings.Of);

    private List<T> ReadEach<T>(Func<CharacterItems, T> keep)
    {
        try
        {
            return [.. Directory.EnumerateFiles(folder, "*" + Extension).Select(Read).OfType<CharacterItems>().Select(keep)];
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    public void Save(CharacterItems items)
    {
        try
        {
            lock (access)
            {
                Directory.CreateDirectory(folder);
                var file = FileOf(items.Character);
                var partial = file + ".partiel";
                using (var writer = new BinaryWriter(new BufferedStream(new BrotliStream(File.Create(partial), CompressionLevel.Fastest), BufferSize))) Write(writer, items);
                File.Move(partial, file, overwrite: true);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Trace.TraceWarning($"Objets des personnages : {error.Message}");
            return;
        }
        Changed?.Invoke(items);
    }

    private CharacterItems? Read(string file)
    {
        try
        {
            lock (access)
            {
                using var reader = new BinaryReader(new BufferedStream(new BrotliStream(File.OpenRead(file), CompressionMode.Decompress), BufferSize));
                return Read(reader);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or InvalidOperationException or ArgumentException or FormatException)
        {
            return null;
        }
    }

    private string FileOf(string character) => Path.Combine(folder, Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(character)))[..16] + Extension);

    private static void Write(BinaryWriter writer, CharacterItems items)
    {
        writer.Write(CurrentFormat);
        writer.Write(items.Character);
        writer.Write(items.Lists.Count);
        foreach (var list in items.Lists)
        {
            writer.Write((int)list.Place);
            writer.Write(list.Tab);
            writer.Write(list.Items.Count);
            foreach (var item in list.Items)
            {
                writer.Write(item.Quantity ?? NotRead);
                writer.Write(item.SeenAt.ToUnixTimeMilliseconds());
                writer.Write(Differences(item.Picture.Pixels));
            }
        }
    }

    private static CharacterItems? Read(BinaryReader reader)
    {
        if (reader.ReadInt32() != CurrentFormat) return null;
        var character = reader.ReadString();
        var lists = new List<ItemList>();
        for (var left = CountFrom(reader); left > 0; left--)
        {
            var (place, tab) = ((ItemPlace)reader.ReadInt32(), reader.ReadInt32());
            var items = new List<SeenItem>();
            for (var itemsLeft = CountFrom(reader); itemsLeft > 0; itemsLeft--)
            {
                var (quantity, seenAt) = (reader.ReadInt32(), reader.ReadInt64());
                var pixels = new byte[CellPicture.ByteCount];
                reader.BaseStream.ReadExactly(pixels);
                Restore(pixels);
                items.Add(new(new(pixels), quantity < 0 ? null : quantity, DateTimeOffset.FromUnixTimeMilliseconds(seenAt).ToLocalTime()));
            }
            if (!Enum.IsDefined(place)) return null;
            lists.Add(new(place, tab, items));
        }
        return new(character, lists);
    }

    private static int CountFrom(BinaryReader reader) => reader.ReadInt32() is >= 0 and <= MostItems and var count ? count : throw new InvalidDataException();

    private static byte[] Differences(byte[] pixels)
    {
        var differences = new byte[pixels.Length];
        for (var index = 0; index < pixels.Length; index++) differences[index] = (byte)(pixels[index] - (index < CellPicture.Channels ? 0 : pixels[index - CellPicture.Channels]));
        return differences;
    }

    private static void Restore(byte[] differences)
    {
        for (var index = CellPicture.Channels; index < differences.Length; index++) differences[index] += differences[index - CellPicture.Channels];
    }
}
