namespace MultiCustomRP.Core.Storage;

/// <summary>The preset file is missing, corrupt or not in a supported format.</summary>
public sealed class PresetFormatException : Exception
{
    public PresetFormatException(string message, Exception? inner = null) : base(message, inner)
    {
    }
}
