using System.Diagnostics;
using System.IO;

namespace MultiCustomRP.App.Services;

/// <summary>
/// Discord only shows an activity while its process ID belongs to a running process.
/// Each activity connection starts a hidden helper process of this app and uses the
/// helper's real PID for SET_ACTIVITY. The helper waits for the main app to exit and
/// is killed when its activity disconnects.
/// </summary>
public static class PresenceHelper
{
    public const string Argument = "--presence-helper";

    public static Process? Start()
    {
        try
        {
            string exe = Environment.ProcessPath ?? "";
            if (exe.Length == 0)
                return null;

            var info = new ProcessStartInfo
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden,
            };

            string parent = Environment.ProcessId.ToString();
            if (Path.GetFileNameWithoutExtension(exe).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
            {
                string entry = Environment.GetCommandLineArgs()[0];
                info.FileName = exe;
                info.Arguments = $"\"{entry}\" {Argument} {parent}";
            }
            else
            {
                info.FileName = exe;
                info.Arguments = $"{Argument} {parent}";
            }

            return Process.Start(info);
        }
        catch
        {
            return null;
        }
    }

    public static void Stop(Process? process)
    {
        if (process is null)
            return;

        try
        {
            if (!process.HasExited)
                process.Kill();
        }
        catch
        {
            // Helper already exited.
        }

        try
        {
            process.Dispose();
        }
        catch
        {
            // Ignore dispose errors.
        }
    }

    /// <summary>Entry point for a helper process: stays alive until the main app exits.</summary>
    public static void Run(int parentProcessId)
    {
        try
        {
            Process parent = Process.GetProcessById(parentProcessId);
            parent.WaitForExit();
        }
        catch
        {
            // Parent is gone or invalid.
        }

        Environment.Exit(0);
    }
}
