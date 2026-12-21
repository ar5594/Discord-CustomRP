namespace MultiCustomRP.Core.Models;

/// <summary>RP mode, legacy values kept for compatibility with the old app.</summary>
public enum RpcMode
{
    /// <summary>Legacy: one activity, shared real process ID.</summary>
    Legacy = 0,

    /// <summary>Multi-RP: unique fake process ID per activity.</summary>
    Multi = 2,
}

/// <summary>CustomRP timestamp choices. Values match the old preset format.</summary>
public enum ActivityTimestampType
{
    SinceLastConnection = 0,
    SinceStartup = 1,
    LocalTime = 2,
    Custom = 3,
    SincePresenceUpdate = 4,
}

public static class RpcModeExtensions
{
    /// <summary>Old app treated raw value 1 (removed helper process) as Multi-RP.</summary>
    public static RpcMode FromLegacyValue(int raw) =>
        raw == (int)RpcMode.Legacy ? RpcMode.Legacy : RpcMode.Multi;
}
