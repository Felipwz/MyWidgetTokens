using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Pill.Core;

namespace Pill.App;

/// <summary>OS side of the self-install: runs once per new .exe, then the pill lives in <see cref="AppPaths.AppDir"/>.</summary>
static class Installer
{
    const string ExeName = "MyWidgetTokens.exe";

    // Paths travel in environment variables, never spliced into the script: a user name with a quote stays harmless.
    const string ShortcutScript = """
        $exe = $env:MWT_EXE
        foreach ($dir in ($env:MWT_LNK_DIRS -split '\|')) {
          $s = (New-Object -ComObject WScript.Shell).CreateShortcut((Join-Path $dir 'MyWidgetTokens.lnk'))
          $s.TargetPath = $exe
          $s.WorkingDirectory = Split-Path $exe
          $s.Save()
        }
        """;

    /// <summary>Returns true when this process must exit because the installed copy was launched instead.</summary>
    public static bool Run(AppPaths paths)
    {
        var self = Environment.ProcessPath;
        if (self is null || !SelfInstall.NeedsInstall(self, paths.AppDir)) return false;

        try
        {
            KillInstalledInstances(paths.AppDir);

            Directory.CreateDirectory(paths.AppDir);
            var installed = Path.Combine(paths.AppDir, ExeName);
            File.Copy(self, installed, overwrite: true);

            CreateShortcuts(installed);

            Process.Start(new ProcessStartInfo(installed) { UseShellExecute = false });
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or Win32Exception)
        {
            // A failed install must never leave the user without a pill: keep running from here.
            return false;
        }
    }

    static void KillInstalledInstances(string appDir)
    {
        var dir = Path.TrimEndingDirectorySeparator(Path.GetFullPath(appDir));
        foreach (var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(ExeName)))
        {
            using (p)
            {
                try
                {
                    var file = p.MainModule?.FileName;
                    if (file is null || !string.Equals(Path.GetDirectoryName(file), dir, StringComparison.OrdinalIgnoreCase))
                        continue;
                    p.Kill(); // the old collector exits by itself when its stdin closes
                    p.WaitForExit(5000);
                }
                catch (Exception e) when (e is Win32Exception or InvalidOperationException or NotSupportedException)
                {
                    // gone already, or not ours to inspect
                }
            }
        }
    }

    /// <summary>Best effort: a missing shortcut is not worth failing the install.</summary>
    static void CreateShortcuts(string exe)
    {
        try
        {
            var psi = new ProcessStartInfo("powershell.exe")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            psi.ArgumentList.Add("-NoProfile");
            psi.ArgumentList.Add("-Command");
            psi.ArgumentList.Add(ShortcutScript);
            psi.Environment["MWT_EXE"] = exe;
            psi.Environment["MWT_LNK_DIRS"] = string.Join('|',
                Environment.GetFolderPath(Environment.SpecialFolder.Programs),
                Environment.GetFolderPath(Environment.SpecialFolder.Startup));
            using var ps = Process.Start(psi);
            if (ps is not null && !ps.WaitForExit(15000)) ps.Kill();
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException or IOException)
        {
        }
    }
}
