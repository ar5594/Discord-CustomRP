using System.Diagnostics;
using DiscordRPC;
using DiscordRPC.Logging;
using MultiCustomRP.Core.Discord;
using MultiCustomRP.Core.Models;

namespace MultiCustomRP.App.Services;

public sealed record ConnectResult(bool Success, string Error = "");

/// <summary>
/// Real Discord Rich Presence connections. Each activity gets its own
/// <see cref="DiscordRpcClient"/> with a fake process ID so several activities can be
/// shown at the same time from one process (same approach verified by DiscordProbe).
/// </summary>
public sealed class DiscordConnectionService : IDisposable
{
    private sealed class ActiveConnection
    {
        public string SlotId = "";
        public int Index;
        public string LargeImageKey = "";
        public DiscordRpcClient Client = null!;
        public int ProcessId;
        public Process? Helper;
        public DateTime ConnectedAtUtc;
        public RichPresence? PendingPresence;
        public volatile bool Ready;
        public volatile bool Closing;
        public readonly TaskCompletionSource<bool> ReadySignal = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    private readonly Dictionary<string, ActiveConnection> _connections = new(StringComparer.Ordinal);
    private readonly object _gate = new();
    private readonly DateTime _startedUtc;

    public DiscordConnectionService(DateTime startedUtc) => _startedUtc = startedUtc;

    /// <summary>Raised when an active connection closes unexpectedly. (slotId, message)</summary>
    public event Action<string, string>? ConnectionLost;

    /// <summary>Raised when Discord reports an error for an active connection. (slotId, message)</summary>
    public event Action<string, string>? PresenceRejected;

    public bool IsConnected(string slotId)
    {
        lock (_gate)
            return _connections.TryGetValue(slotId, out ActiveConnection? connection) && connection.Ready;
    }

    public async Task<ConnectResult> ConnectAsync(ActivitySlot slot, int index, DateTime connectedAtUtc)
    {
        string appId = (slot.ApplicationId ?? "").Trim();
        if (appId.Length == 0)
            return new ConnectResult(false, Loc.Get("Validation.required"));

        PresenceBuildContext context = CreateContext(connectedAtUtc);
        PresenceBuilder.BuildResult build = PresenceBuilder.Build(slot, context);
        if (!build.Success || build.Presence is null)
            return new ConnectResult(false, DescribeBuildError(build));

        // If a previous connection for this slot is still tracked (e.g. orphaned after
        // an unexpected Discord close), clean it up before starting a new one.
        ActiveConnection? existing;
        lock (_gate)
            _connections.TryGetValue(slot.SlotId, out existing);
        if (existing is not null)
            await DisconnectAsync(slot.SlotId);

        ActiveConnection? connection;
        try
        {
            connection = await Task.Run(() =>
            {
                var active = new ActiveConnection
                {
                    SlotId = slot.SlotId,
                    Index = index,
                    LargeImageKey = build.Presence.Assets?.LargeImageKey ?? "",
                    ConnectedAtUtc = connectedAtUtc,
                    PendingPresence = build.Presence,
                };

                var client = new DiscordRpcClient(appId, pipe: slot.Pipe, logger: new NullLogger());

                // Discord shows an activity only while its PID is a running process, so
                // each activity owns a hidden helper process and uses its real PID.
                Process? helper = PresenceHelper.Start();
                int fakePid = helper is not null
                    ? helper.Id
                    : DiscordProcessId.AllocateFakeProcessId(slot.SlotId, index);
                if (!DiscordProcessId.TrySetProcessId(client, fakePid))
                    fakePid = client.ProcessID;

                active.ProcessId = fakePid;
                active.Helper = helper;
                active.Client = client;

                client.OnReady += (_, _) =>
                {
                    active.Ready = true;
                    try
                    {
                        client.SetPresence(active.PendingPresence);
                    }
                    catch (Exception ex)
                    {
                        active.ReadySignal.TrySetException(ex);
                        return;
                    }

                    active.ReadySignal.TrySetResult(true);
                };

                client.OnError += (_, e) =>
                {
                    string message = $"{e.Code}: {e.Message}";
                    if (!active.ReadySignal.Task.IsCompleted)
                        active.ReadySignal.TrySetResult(false);
                    else if (!active.Closing)
                        PresenceRejected?.Invoke(active.SlotId, message);
                };

                client.OnConnectionFailed += (_, _) => active.ReadySignal.TrySetResult(false);

                client.OnClose += (_, _) =>
                {
                    active.Ready = false;
                    if (!active.ReadySignal.Task.IsCompleted)
                        active.ReadySignal.TrySetResult(false);
                    else if (!active.Closing)
                    {
                        // Unexpected close: free the client and its helper process so they
                        // do not stay alive after the activity is disconnected.
                        active.Closing = true;
                        lock (_gate)
                            _connections.Remove(active.SlotId);
                        // Dispose off the callback thread to avoid re-entering DiscordRPC.
                        _ = Task.Run(() => { try { client.Dispose(); } catch { } });
                        PresenceHelper.Stop(active.Helper);
                        ConnectionLost?.Invoke(active.SlotId, Loc.Get("Error.ConnectionLost"));
                    }
                };

                try
                {
                    if (!client.Initialize())
                    {
                        active.Closing = true;
                        try { client.Dispose(); } catch { }
                        PresenceHelper.Stop(active.Helper);
                        active.ReadySignal.TrySetResult(false);
                    }
                }
                catch (Exception ex)
                {
                    active.Closing = true;
                    try { client.Dispose(); } catch { }
                    PresenceHelper.Stop(active.Helper);
                    active.ReadySignal.TrySetException(ex);
                }

                return active;
            });
        }
        catch (Exception ex)
        {
            return new ConnectResult(false, ex.Message);
        }

        Task<bool> readyTask = connection.ReadySignal.Task;
        Task finished = await Task.WhenAny(readyTask, Task.Delay(10000));
        bool ready = finished == readyTask && readyTask.Status == TaskStatus.RanToCompletion && readyTask.Result;

        if (!ready)
        {
            connection.Closing = true;
            try
            {
                ActiveConnection failed = connection;
                await Task.Run(() => failed.Client.Dispose());
            }
            catch
            {
                // Ignore cleanup errors on a failed connection.
            }

            PresenceHelper.Stop(connection.Helper);

            string error = readyTask.Status == TaskStatus.Faulted && readyTask.Exception?.InnerException is { } ex
                ? ex.Message
                : Loc.Get("Error.ConnectFailed");
            return new ConnectResult(false, error);
        }

        lock (_gate)
            _connections[slot.SlotId] = connection;

        return new ConnectResult(true);
    }

    public Task<ConnectResult> UpdateAsync(ActivitySlot slot)
    {
        ActiveConnection? connection;
        lock (_gate)
            _connections.TryGetValue(slot.SlotId, out connection);

        if (connection is null || !connection.Ready || connection.Closing)
            return Task.FromResult(new ConnectResult(false, Loc.Get("Error.NotConnected")));

        PresenceBuilder.BuildResult build = PresenceBuilder.Build(slot, CreateContext(connection.ConnectedAtUtc));
        if (!build.Success || build.Presence is null)
            return Task.FromResult(new ConnectResult(false, DescribeBuildError(build)));

        // Discord keeps the old large image (often a "?" tile) when an external image URL
        // changes on a live connection, so a new URL is sent on a fresh connection.
        string largeImageKey = build.Presence.Assets?.LargeImageKey ?? "";
        if (!string.Equals(largeImageKey, connection.LargeImageKey, StringComparison.Ordinal))
            return UpdateLargeImageAsync(slot, connection);

        try
        {
            connection.PendingPresence = build.Presence;
            connection.Client.SetPresence(build.Presence);
        }
        catch (Exception ex)
        {
            return Task.FromResult(new ConnectResult(false, ex.Message));
        }

        return Task.FromResult(new ConnectResult(true));
    }

    private async Task<ConnectResult> UpdateLargeImageAsync(ActivitySlot slot, ActiveConnection connection)
    {
        int index = connection.Index;
        DateTime connectedAtUtc = connection.ConnectedAtUtc;
        await DisconnectAsync(slot.SlotId);
        return await ConnectAsync(slot, index, connectedAtUtc);
    }

    public async Task DisconnectAsync(string slotId)
    {
        ActiveConnection? connection;
        lock (_gate)
        {
            if (!_connections.Remove(slotId, out connection))
                return;
        }

        connection.Closing = true;
        await Task.Run(() =>
        {
            try
            {
                if (connection.Ready)
                    connection.Client.ClearPresence();
            }
            catch
            {
                // Connection may already be gone.
            }
        });

        // Give the IPC thread time to write the clear frame before the pipe closes.
        await Task.Delay(350);

        await Task.Run(() =>
        {
            try { connection.Client.Dispose(); } catch { }
            PresenceHelper.Stop(connection.Helper);
        });
    }

    /// <summary>Disconnects every tracked connection, including any that are no longer
    /// reflected in the UI (e.g. orphaned after an unexpected Discord close).</summary>
    public async Task DisconnectAllTrackedAsync()
    {
        List<string> slotIds;
        lock (_gate)
            slotIds = _connections.Keys.ToList();

        await Task.WhenAll(slotIds.Select(DisconnectAsync));
    }

    /// <summary>Clears and closes every connection synchronously (used when the app exits).</summary>
    public void DisconnectAllSync()
    {
        List<ActiveConnection> list;
        lock (_gate)
        {
            list = _connections.Values.ToList();
            _connections.Clear();
        }

        foreach (ActiveConnection connection in list)
        {
            connection.Closing = true;
            try
            {
                if (connection.Ready)
                    connection.Client.ClearPresence();
            }
            catch
            {
                // Ignore cleanup errors during shutdown.
            }
        }

        // Give the IPC threads time to write the clear frames before the pipes close.
        if (list.Count > 0)
            Thread.Sleep(350);

        foreach (ActiveConnection connection in list)
        {
            try { connection.Client.Dispose(); } catch { }
            PresenceHelper.Stop(connection.Helper);
        }
    }

    public void Dispose() => DisconnectAllSync();

    private PresenceBuildContext CreateContext(DateTime connectedAtUtc) => new()
    {
        TimestampConnectedUtc = connectedAtUtc,
        TimestampStartedUtc = _startedUtc,
        UtcNow = DateTime.UtcNow,
        LocalNow = DateTime.Now,
    };

    private static string DescribeBuildError(PresenceBuilder.BuildResult build)
    {
        if (build.ImageErrorField == "Large")
            return Loc.Get("Error.InvalidImageLarge");
        if (build.ImageErrorField == "Small")
            return Loc.Get("Error.InvalidImageSmall");
        if (build.ErrorMessage == PresenceBuildErrors.InvalidUrl)
            return Loc.Get("Error.InvalidUrl");
        if (build.ErrorMessage == PresenceBuildErrors.InvalidTimestamp)
            return Loc.Get("Validation.invalid_timestamp");
        if (!string.IsNullOrWhiteSpace(build.ErrorMessage))
            return build.ErrorMessage;
        return Loc.Get("Error.InvalidPresence");
    }
}
