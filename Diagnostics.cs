using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;

namespace Dayfold
{
    internal static class Diagnostics
    {
        static readonly object Sync = new object();
        internal static string LogPath { get; private set; }

        // Only the installed app owns the user's log. Isolated editor and storage
        // probes intentionally exercise failed writes without reporting app errors.
        internal static void UseApplicationLog()
        {
            LogPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "CKYTODO", "logs", "application.log");
        }

        internal static void Record(string context, Exception error)
        {
            if (error == null || LogPath == null) return;
            try
            {
                var detail = new StringBuilder().Append(DateTime.UtcNow.ToString("o")).Append("  ")
                    .Append(typeof(Diagnostics).Assembly.GetName().Version).Append("  ").Append(context);
                // Method names and error codes are enough to find a failing call. Exception
                // messages can contain user-entered text, filenames, or XML fragments.
                for (int level = 0; error != null && level < 3; level++, error = error.InnerException)
                {
                    detail.Append(" | ").Append(error.GetType().Name).Append(" 0x").Append(error.HResult.ToString("X8"));
                    var trace = new StackTrace(error, false);
                    for (int i = 0; i < Math.Min(8, trace.FrameCount); i++)
                    {
                        MethodBase method = trace.GetFrame(i).GetMethod();
                        if (method != null && method.DeclaringType != null) detail.Append(" > ").Append(method.DeclaringType.Name).Append('.').Append(method.Name);
                    }
                }
                lock (Sync)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(LogPath));
                    var log = new FileInfo(LogPath);
                    if (log.Exists && log.Length >= 128 * 1024)
                    {
                        File.Delete(LogPath + ".1");
                        File.Move(LogPath, LogPath + ".1");
                    }
                    File.AppendAllText(LogPath, detail.AppendLine().ToString(), new UTF8Encoding(false));
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (System.Security.SecurityException) { }
        }
    }
}
