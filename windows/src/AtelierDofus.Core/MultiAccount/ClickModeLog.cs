using System.Globalization;
using System.Text;

namespace AtelierDofus.Core.MultiAccount;

public sealed class ClickModeLog(string path, TimeProvider clock)
{
    public const int LongestLength = 64 * 1024;

    private int length;

    public bool IsOn { get; private set; }

    public void Start(string note)
    {
        length = 0;
        IsOn = true;
        Write(note, File.WriteAllText);
    }

    public void Note(string note)
    {
        if (IsOn) Write(note, File.AppendAllText);
    }

    public void Stop() => IsOn = false;

    private void Write(string note, Action<string, string> save)
    {
        var line = string.Create(CultureInfo.InvariantCulture, $"{clock.GetLocalNow():HH:mm:ss.fff}  {note}{Environment.NewLine}");
        length += Encoding.UTF8.GetByteCount(line);
        if (length > LongestLength)
        {
            Stop();
            return;
        }
        try
        {
            save(path, line);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Stop();
        }
    }
}
