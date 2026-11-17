using SqlFill.Cli;
using SqlFill.Parsing;

namespace SqlFill.Tests;

public class WatchTests
{
    [Fact]
    public async Task New_log_records_are_handed_over_as_they_are_written()
    {
        string path = Path.Combine(Path.GetTempPath(), $"sqlfill-watch-{Guid.NewGuid():N}.log");
        await File.WriteAllTextAsync(path, "2026-11-17 09:00:00 DEBUG old line\n");

        var records = new List<string>();
        var gotThree = new TaskCompletionSource();
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(20));

        var follow = new LogFollower(new LogRecordSplitter()).FollowAsync(path, fromStart: false, record =>
        {
            lock (records)
            {
                records.Add(record);
                if (records.Count == 3) gotThree.TrySetResult();
            }
        }, cancellation.Token);

        try
        {
            await Task.Delay(500);
            await File.AppendAllTextAsync(path, "2026-11-17 10:00:01 first\n");
            await File.AppendAllTextAsync(path, "info: second\n      continued line\n");
            await File.AppendAllTextAsync(path, "2026-11-17 10:00:03 third");

            await gotThree.Task.WaitAsync(TimeSpan.FromSeconds(10));
        }
        finally
        {
            await cancellation.CancelAsync();
            await follow;
            File.Delete(path);
        }

        Assert.Equal(
            ["2026-11-17 10:00:01 first\n", "info: second\n      continued line\n", "2026-11-17 10:00:03 third\n"],
            records);
    }
}
