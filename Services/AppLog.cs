namespace MonitorTVSwitcher.Services;

internal static class AppLog
{
    private const long MaxBytes = 5 * 1024 * 1024;

    public static string FilePath { get; } = Path.Combine(AppInfo.AppDataDirectory, "switch.log");

    public static void Write(string message)
    {
        try
        {
            string? directory = Path.GetDirectoryName(FilePath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var info = new FileInfo(FilePath);
            if (info.Exists && info.Length >= MaxBytes)
            {
                File.Move(FilePath, FilePath + ".old", overwrite: true);
            }

            File.AppendAllText(FilePath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} {message}{Environment.NewLine}");
        }
        catch
        {
            // Logging must never break switching.
        }
    }
}
