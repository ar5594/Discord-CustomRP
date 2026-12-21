using DiscordRPC;

namespace MultiCustomRP.Core.Discord;

/// <summary>
/// Allocates a stable fake process ID per activity slot and applies it to
/// <see cref="DiscordRpcClient"/> before the client connects. Discord keys activities
/// by process ID, so unique fake PIDs let one process show several activities.
/// </summary>
public static class DiscordProcessId
{
    public const int FakePidBase = 48000;

    public static int AllocateFakeProcessId(string slotId, int fallbackIndex)
    {
        unchecked
        {
            int hash = 17;
            foreach (char c in slotId ?? "")
                hash = hash * 31 + c;

            int offset = Math.Abs(hash % 40000);
            return FakePidBase + offset + ((fallbackIndex + 1) * 37);
        }
    }

    /// <summary>
    /// Applies the PID through the local DiscordRPC patch so the handshake, SET_ACTIVITY
    /// and the clear-on-shutdown command all use the same fake process ID.
    /// Returns true only when the value stuck.
    /// </summary>
    public static bool TrySetProcessId(DiscordRpcClient client, int processId)
    {
        if (client is null || processId <= 0)
            return false;

        try
        {
            return client.OverrideProcessID(processId);
        }
        catch
        {
            return false;
        }
    }
}
