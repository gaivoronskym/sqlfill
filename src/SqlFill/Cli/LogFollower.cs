using System.Text;
using SqlFill.Parsing;

namespace SqlFill.Cli;

/// <summary>
/// Reads new text as it is appended to a file and hands over complete log records. Copes with the file being
/// truncated or replaced (log rotation) by starting again from its beginning.
/// </summary>
public sealed class LogFollower(ILogRecordSplitter splitter) : ILogFollower
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(250);

    /// <summary>A record is complete when the next one starts, or when nothing new has arrived for this long.</summary>
    private static readonly TimeSpan QuietPeriod = TimeSpan.FromMilliseconds(600);

    public async Task FollowAsync(string path, bool fromStart, Action<string> onRecord, CancellationToken cancellation)
    {
        var pending = new StringBuilder();
        string partialLine = "";
        DateTime lastData = DateTime.UtcNow;
        bool first = true;

        void Flush()
        {
            if (pending.ToString().Trim().Length > 0) onRecord(pending.ToString());
            pending.Clear();
        }

        while (!cancellation.IsCancellationRequested)
        {
            FileStream stream;
            try
            {
                stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            }
            catch (FileNotFoundException)
            {
                // Rotated away and not created again yet.
                if (!await Delay(cancellation)) break;
                continue;
            }

            using (stream)
            using (var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true))
            {
                if (first && !fromStart) stream.Seek(0, SeekOrigin.End);
                first = false;

                while (!cancellation.IsCancellationRequested)
                {
                    string text = await reader.ReadToEndAsync(cancellation).ConfigureAwait(false);
                    if (text.Length > 0)
                    {
                        lastData = DateTime.UtcNow;
                        var lines = (partialLine + text).Replace("\r\n", "\n").Split('\n');
                        partialLine = lines[^1];
                        foreach (var line in lines[..^1])
                        {
                            if (splitter.IsRecordStart(line)) Flush();
                            pending.Append(line).Append('\n');
                        }
                    }
                    else if (DateTime.UtcNow - lastData > QuietPeriod)
                    {
                        if (partialLine.Length > 0)
                        {
                            if (splitter.IsRecordStart(partialLine)) Flush();
                            pending.Append(partialLine).Append('\n');
                            partialLine = "";
                        }

                        Flush();
                    }

                    // Truncated, or a new file was put in its place.
                    var info = new FileInfo(path);
                    if (!info.Exists || info.Length < stream.Position) break;

                    if (!await Delay(cancellation)) break;
                }
            }

            Flush();
            partialLine = "";
        }

        Flush();
    }

    private static async Task<bool> Delay(CancellationToken cancellation)
    {
        try
        {
            await Task.Delay(PollInterval, cancellation).ConfigureAwait(false);
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }
}
