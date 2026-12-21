using DiscordRPC;
using DiscordRPC.Logging;
using DiscordRPC.Message;
using MultiCustomRP.Core.Discord;

namespace DiscordProbe;

/// <summary>
/// Experiment: connect several Discord RPC clients from one process with fake PIDs
/// and check that Discord accepts and confirms each activity independently.
/// Exit code 0 = every client reached Ready, got its presence confirmed, and had no error.
/// </summary>
internal static class Program
{
    sealed class ProbeClient
    {
        public int Index;
        public string AppId = "";
        public string Label = "";
        public DiscordRpcClient? Client;
        public int ProcessId;
        public volatile bool Ready;
        public volatile bool PresenceAcked;
        public volatile bool Failed;
        public string? Username;
        public readonly List<string> Events = [];
    }

    static async Task<int> Main(string[] args)
    {
        string appIdsArg = "";
        string mode = "fake";
        string name = "Probe";
        int duration = 20;
        int count = 0;
        string assetKey = "";

        foreach (string arg in args)
        {
            if (arg.StartsWith("--app-id=", StringComparison.Ordinal))
                appIdsArg = arg["--app-id=".Length..];
            else if (arg.StartsWith("--mode=", StringComparison.Ordinal))
                mode = arg["--mode=".Length..];
            else if (arg.StartsWith("--duration=", StringComparison.Ordinal))
                duration = int.Parse(arg["--duration=".Length..]);
            else if (arg.StartsWith("--name=", StringComparison.Ordinal))
                name = arg["--name=".Length..];
            else if (arg.StartsWith("--count=", StringComparison.Ordinal))
                count = int.Parse(arg["--count=".Length..]);
            else if (arg.StartsWith("--asset=", StringComparison.Ordinal))
                assetKey = arg["--asset=".Length..];
        }

        string[] appIds = appIdsArg.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (appIds.Length == 0)
        {
            Console.WriteLine("Usage: DiscordProbe --app-id=ID1[,ID2,...] [--mode=fake|real] [--count=N] [--duration=SEC] [--name=Text] [--asset=Key]");
            return 2;
        }

        if (count <= 0)
            count = Math.Max(appIds.Length, 2);

        bool fakePid = !string.Equals(mode, "real", StringComparison.OrdinalIgnoreCase);
        int realPid = Environment.ProcessId;

        Console.WriteLine($"Mode: {(fakePid ? "fake PID per client" : "real PID shared")} | real PID {realPid} | clients {count} | duration {duration}s");
        Console.WriteLine($"Apps: {string.Join(", ", appIds)}");
        Console.WriteLine();

        var probes = new List<ProbeClient>();

        for (int i = 0; i < count; i++)
        {
            var probe = new ProbeClient
            {
                Index = i,
                AppId = appIds[i % appIds.Length],
                Label = $"{name} {i + 1}",
            };

            var client = new DiscordRpcClient(probe.AppId, pipe: -1, logger: new ConsoleLogger { Level = LogLevel.Warning });
            probe.Client = client;

            if (fakePid)
            {
                int fake = DiscordProcessId.AllocateFakeProcessId($"probe-slot-{i}", i);
                if (!DiscordProcessId.TrySetProcessId(client, fake))
                {
                    Console.WriteLine($"[client {i}] FAILED to set fake process ID");
                    return 3;
                }

                probe.ProcessId = fake;
            }
            else
            {
                probe.ProcessId = realPid;
            }

            client.OnReady += (_, e) =>
            {
                probe.Ready = true;
                probe.Username = e.User?.Username;
                probe.Events.Add($"Ready user={e.User?.Username ?? "?"}");
                Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] client {probe.Index} ({probe.Label}, app {probe.AppId}, pid {probe.ProcessId}) READY user={e.User?.Username ?? "?"}");

                try
                {
                    var presence = new RichPresence
                    {
                        Type = ActivityType.Watching,
                        StatusDisplay = StatusDisplayType.Details,
                        Details = probe.Label,
                        State = $"pid {probe.ProcessId}",
                        Timestamps = Timestamps.Now,
                    };

                    if (!string.IsNullOrEmpty(assetKey))
                    {
                        presence.Assets = new Assets
                        {
                            LargeImageKey = assetKey,
                            LargeImageText = "Multi-CustomRP probe",
                        };
                    }

                    client.SetPresence(presence);
                    probe.Events.Add("SetPresence sent");
                }
                catch (Exception ex)
                {
                    probe.Failed = true;
                    probe.Events.Add($"SetPresence threw {ex.Message}");
                }
            };

            client.OnPresenceUpdate += (_, e) =>
            {
                probe.PresenceAcked = true;
                probe.Events.Add($"PresenceUpdate name={e.Name}");
                Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] client {probe.Index} ({probe.Label}) PRESENCE CONFIRMED by Discord");
            };

            client.OnError += (_, e) =>
            {
                probe.Failed = true;
                probe.Events.Add($"Error {e.Message} code={e.Code}");
                Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] client {probe.Index} ({probe.Label}) ERROR {e.Code}: {e.Message}");
            };

            client.OnConnectionFailed += (_, e) =>
            {
                probe.Failed = true;
                probe.Events.Add($"ConnectionFailed pipe={e.FailedPipe}");
                Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] client {probe.Index} ({probe.Label}) CONNECTION FAILED on pipe {e.FailedPipe}");
            };

            client.OnClose += (_, _) =>
            {
                probe.Events.Add("Close");
                Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] client {probe.Index} ({probe.Label}) CLOSED");
            };

            probes.Add(probe);
            Console.WriteLine($"client {probe.Index}: app {probe.AppId}, pid {probe.ProcessId}, label \"{probe.Label}\"");

            if (i > 0)
                await Task.Delay(750);

            bool initialized = client.Initialize();
            Console.WriteLine($"client {probe.Index}: Initialize() = {initialized}");
            if (!initialized)
                probe.Failed = true;
        }

        Console.WriteLine();
        Console.WriteLine($"Waiting up to {duration}s for handshakes and presence confirmations...");

        // Keep activities alive for the whole duration so they can be checked in Discord.
        // Stop early only when something failed.
        var deadline = DateTime.UtcNow.AddSeconds(duration);
        while (DateTime.UtcNow < deadline)
        {
            bool settled = probes.All(p => (p.Ready && p.PresenceAcked) || p.Failed);
            if (settled && probes.Any(p => p.Failed))
                break;

            await Task.Delay(200);
        }

        Console.WriteLine();
        Console.WriteLine("===== SUMMARY =====");
        foreach (var probe in probes)
        {
            Console.WriteLine($"client {probe.Index}: app={probe.AppId} pid={probe.ProcessId} ready={probe.Ready} presenceAcked={probe.PresenceAcked} failed={probe.Failed} user={probe.Username ?? "?"}");
            Console.WriteLine($"  events: {string.Join(" | ", probe.Events)}");
        }

        bool allOk = probes.All(p => p.Ready && p.PresenceAcked && !p.Failed);
        Console.WriteLine(allOk ? "RESULT: PASS" : "RESULT: FAIL");

        foreach (var probe in probes)
        {
            try { probe.Client?.Dispose(); } catch { }
        }

        await Task.Delay(500);
        return allOk ? 0 : 1;
    }
}
