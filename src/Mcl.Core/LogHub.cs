using System.Text;

namespace Mcl.Core;

public sealed class LogHub : IDisposable
{
    private readonly object _gate = new();
    private readonly StreamWriter? _writer;

    public string LogFile { get; }
    public event Action<string>? LineWritten;

    public LogHub()
    {
        string dir = AppPaths.LogsDirectory;
        LogFile = Path.Combine(dir, "launcher.log");
        try
        {
            Directory.CreateDirectory(dir);
            if (File.Exists(LogFile) && new FileInfo(LogFile).Length > 8 * 1024 * 1024)
            {
                string old = Path.Combine(dir, "launcher.old.log");
                File.Move(LogFile, old, true);
            }
            _writer = new StreamWriter(new FileStream(LogFile, FileMode.Append, FileAccess.Write, FileShare.ReadWrite),
                new UTF8Encoding(false)) { AutoFlush = true };
        }
        catch
        {
            _writer = null;
        }
    }

    public void Write(string message, string level = "INFO")
    {
        string line = $"[{DateTime.Now:HH:mm:ss}] [{level}] {message}";
        lock (_gate)
        {
            try { _writer?.WriteLine(line); } catch { }
        }
        try { LineWritten?.Invoke(line); } catch { }
    }

    /// <summary>Read the log tail for initial display in the UI.</summary>
    public string ReadTail(int maxBytes = 256 * 1024)
    {
        try
        {
            if (!File.Exists(LogFile)) return "";
            using var fs = new FileStream(LogFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            long start = Math.Max(0, fs.Length - maxBytes);
            fs.Seek(start, SeekOrigin.Begin);
            using var reader = new StreamReader(fs, Encoding.UTF8);
            string text = reader.ReadToEnd();
            if (start > 0)
            {
                int nl = text.IndexOf('\n');
                if (nl >= 0) text = text[(nl + 1)..];
            }
            return text;
        }
        catch
        {
            return "";
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            try { _writer?.Dispose(); } catch { }
        }
    }
}
