namespace MultiCustomRP.Core.Storage;

/// <summary>Folders and files used by Multi-CustomRP on this PC.</summary>
public sealed class AppPaths
{
    public const string AppFolderName = "MultiCustomRP";

    public AppPaths(string rootDirectory)
    {
        if (string.IsNullOrWhiteSpace(rootDirectory))
            throw new ArgumentException("Root directory is required.", nameof(rootDirectory));

        RootDirectory = Path.GetFullPath(rootDirectory);
    }

    public string RootDirectory { get; }

    public string SettingsFile => Path.Combine(RootDirectory, "settings.json");
    public string SlotsFile => Path.Combine(RootDirectory, "slots.json");
    public string LogsDirectory => Path.Combine(RootDirectory, "logs");

    public static AppPaths Default => new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        AppFolderName));
}
