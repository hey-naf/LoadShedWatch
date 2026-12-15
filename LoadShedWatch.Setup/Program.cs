using System.Diagnostics;
using Microsoft.Win32;

// Double-click installer for LoadShedWatch. Runs elevated via app.manifest (UAC prompt).
// Layout next to this exe (built by build-setup.ps1): Service\ , App\
// Installs to %ProgramFiles%\LoadShedWatch. Run with /uninstall to remove (data is kept).

const string SvcName = "LoadShedWatch";

var uninstall = args.Any(a => a.Equals("/uninstall", StringComparison.OrdinalIgnoreCase)
    || a.Equals("-u", StringComparison.OrdinalIgnoreCase));

string payload = AppContext.BaseDirectory;
string target = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "LoadShedWatch");
string dataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "LoadShedWatch");
string startupLnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup),
    "LoadShedWatch.lnk");
// Pre-multi-user era put it in one profile only; cleaned up on install/uninstall.
string legacyStartupLnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
    @"Microsoft\Windows\Start Menu\Programs\Startup\LoadShedWatch.lnk");
string startMenuDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
    @"Microsoft\Windows\Start Menu\Programs\LoadShedWatch");
string startMenuLnk = Path.Combine(startMenuDir, "LoadShedWatch.lnk");
string uninstallLnk = Path.Combine(startMenuDir, "Uninstall.lnk");
// Pre-folder era left a lone shortcut here; cleaned up on install/uninstall.
string legacyStartMenuLnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
    @"Microsoft\Windows\Start Menu\Programs\LoadShedWatch.lnk");
string desktopLnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
    "LoadShedWatch.lnk");
string appExe = Path.Combine(target, "App", "LoadShedWatch.App.exe");
// Same file name as the dist copy: .NET pairs exe/dll/runtimeconfig by name, renaming breaks startup.
string uninstallExe = Path.Combine(target, "LoadShedWatch-Setup.exe");

if (uninstall) return Uninstall();
return Install();

int Install()
{
    Console.WriteLine("LoadShedWatch setup — installing...");
    var svcDir = Path.Combine(payload, "Service");
    var appDir = Path.Combine(payload, "App");
    if (!File.Exists(Path.Combine(svcDir, "LoadShedWatch.Service.exe"))
        || !File.Exists(Path.Combine(appDir, "LoadShedWatch.App.exe")))
    {
        Console.Error.WriteLine("Payload missing next to setup exe (Service\\ / App\\). Re-run build-setup.ps1.");
        return Pause(1);
    }

    KillApp();
    Run("sc.exe", $"stop {SvcName}");
    Sleep(2);
    Run("sc.exe", $"delete {SvcName}");
    Sleep(2);

    // Pre-update snapshot: service is stopped so the trio copies cleanly. History is never deleted.
    try
    {
        var bk = Path.Combine(dataDir, "backups");
        Directory.CreateDirectory(bk);
        var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
        foreach (var name in new[] { "data.db", "data.db-wal", "data.db-shm" })
        {
            var src = Path.Combine(dataDir, name);
            if (File.Exists(src)) File.Copy(src, Path.Combine(bk, $"pre-update-{stamp}.{name}"), overwrite: true);
        }
        foreach (var old in Directory.GetFiles(bk, "pre-update-*.db").OrderDescending().Skip(5))
            try { File.Delete(old); } catch { }
    }
    catch (Exception ex) { Console.WriteLine($"Snapshot skipped: {ex.Message}"); }

    CopyDir(svcDir, Path.Combine(target, "Service"));
    CopyDir(appDir, Path.Combine(target, "App"));

    // Leave an uninstaller beside the install — works even if the dist folder is long gone.
    // Kept under its build name: the runtime locates dll/deps/runtimeconfig by exe file name.
    foreach (var ext in new[] { ".exe", ".dll", ".deps.json", ".runtimeconfig.json" })
    {
        var src = Path.Combine(payload, $"LoadShedWatch-Setup{ext}");
        if (File.Exists(src)) File.Copy(src, Path.Combine(target, $"LoadShedWatch-Setup{ext}"), overwrite: true);
    }
    // Broken era named it Uninstall.*; remove those orphans.
    foreach (var ext in new[] { ".exe", ".dll", ".deps.json", ".runtimeconfig.json", ".pdb" })
        try { File.Delete(Path.Combine(target, $"Uninstall{ext}")); } catch { }

    Directory.CreateDirectory(dataDir);
    // Users need write: SQLite WAL scribbles -shm/-wal on every read, even from the tray app.
    Run("icacls.exe", $"\"{dataDir}\" /grant \"BUILTIN\\Users:(OI)(CI)M\"");
    foreach (var f in Directory.GetFiles(dataDir))
        Run("icacls.exe", $"\"{f}\" /grant \"BUILTIN\\Users:M\"");

    var bin = Path.Combine(target, "Service", "LoadShedWatch.Service.exe");
    Run("sc.exe", $"create {SvcName} binPath= \"\\\"{bin}\\\"\" start= auto");
    Run("sc.exe", $"description {SvcName} \"Tracks unexpected power loss, 1-min heartbeat.\"");
    Run("sc.exe", $"failure {SvcName} reset= 86400 actions= restart/60000/restart/60000/restart/60000");
    Run("sc.exe", $"start {SvcName}");

    try
    {
        dynamic ws = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;
        // Startup = auto-start at login. Desktop = one click.
        // Common Startup (not one profile): every user gets it, Task Manager lists it.
        try { File.Delete(legacyStartupLnk); } catch { }
        foreach (var (path, exe, argv) in new[] { (startupLnk, appExe, ""), (desktopLnk, appExe, "") })
        {
            dynamic lnk = ws.CreateShortcut(path);
            lnk.TargetPath = exe;
            lnk.Arguments = argv;
            lnk.WorkingDirectory = Path.GetDirectoryName(exe);
            lnk.Description = "LoadShedWatch — power-cut forecast";
            lnk.Save();
        }
        // Start Menu folder = Windows Search finds it, plus a visible Uninstall.
        try { File.Delete(legacyStartMenuLnk); } catch { }
        Directory.CreateDirectory(startMenuDir);
        foreach (var (path, exe, argv, desc) in new[]
        {
            (startMenuLnk, appExe, "", "LoadShedWatch — power-cut forecast"),
            (uninstallLnk, uninstallExe, "/uninstall", "Uninstall LoadShedWatch (history is kept)"),
        })
        {
            dynamic lnk = ws.CreateShortcut(path);
            lnk.TargetPath = exe;
            lnk.Arguments = argv;
            lnk.WorkingDirectory = Path.GetDirectoryName(exe);
            lnk.Description = desc;
            lnk.Save();
        }
    }
    catch (Exception ex) { Console.WriteLine($"Shortcuts skipped: {ex.Message}"); }

    // Settings > Apps > Installed apps entry, with lightning icon.
    try
    {
        using var key = Registry.LocalMachine.CreateSubKey(
            @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\LoadShedWatch");
        key.SetValue("DisplayName", "LoadShedWatch");
        key.SetValue("DisplayVersion", "1.0");
        key.SetValue("Publisher", "LoadShedWatch");
        key.SetValue("InstallLocation", target);
        key.SetValue("DisplayIcon", appExe);
        key.SetValue("UninstallString", $"\"{uninstallExe}\" /uninstall");
        key.SetValue("NoModify", 1);
        key.SetValue("NoRepair", 1);
    }
    catch (Exception ex) { Console.WriteLine($"Apps-list entry skipped: {ex.Message}"); }

    // explorer.exe de-elevates: tray app must run as YOU, not as admin.
    try { Process.Start("explorer.exe", $"\"{appExe}\""); }
    catch { Console.WriteLine("Open LoadShedWatch from the Start menu to see the dashboard."); }

    Console.WriteLine("Done. Service running + tray app starts at login.");
    return Pause(0);
}

int Uninstall()
{
    // Every step logged: if this ever "does nothing" again, the log says where it stopped.
    Log("Uninstall started.");
    KillApp();
    Log("Tray app closed.");
    Log($"sc stop -> {Run("sc.exe", $"stop {SvcName}")}");
    Sleep(2);
    Log($"sc delete -> {Run("sc.exe", $"delete {SvcName}")}");
    foreach (var lnk in new[] { startupLnk, desktopLnk, legacyStartMenuLnk, legacyStartupLnk })
        try { File.Delete(lnk); } catch { }
    try { Directory.Delete(startMenuDir, recursive: true); } catch { }
    Log("Shortcuts removed.");
    try { Registry.LocalMachine.DeleteSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\LoadShedWatch"); }
    catch { }
    Log("Apps-list entry removed.");
    // Self-cleanup: our own exe is locked until we exit, so cmd removes the folder after us.
    try
    {
        Process.Start(new ProcessStartInfo("cmd.exe", $"/c timeout /t 3 /nobreak >nul & rmdir /s /q \"{target}\"")
        {
            UseShellExecute = false, CreateNoWindow = true,
        });
        Log("Self-cleanup scheduled.");
    }
    catch { try { Directory.Delete(target, recursive: true); } catch { } }
    Console.WriteLine($"Removed. Data kept at {dataDir}");
    Console.WriteLine($"Log: {UninstallLog()}");
    return Pause(0);
}

void KillApp()
{
    foreach (var p in Process.GetProcessesByName("LoadShedWatch.App"))
        try { p.Kill(); } catch { }
    Sleep(1);
}

void CopyDir(string src, string dst)
{
    Directory.CreateDirectory(dst);
    foreach (var f in Directory.GetFiles(src))
        File.Copy(f, Path.Combine(dst, Path.GetFileName(f)), overwrite: true);
    foreach (var d in Directory.GetDirectories(src))
        CopyDir(d, Path.Combine(dst, Path.GetFileName(d)));
}

int Run(string file, string argv)
{
    try
    {
        var p = Process.Start(new ProcessStartInfo(file, argv)
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true,
        })!;
        p.WaitForExit();
        return p.ExitCode;
    }
    catch (Exception ex) { Console.WriteLine($"{file} skipped: {ex.Message}"); return -1; }
}

void Sleep(int s) => Thread.Sleep(s * 1000);

string UninstallLog() => Path.Combine(Path.GetTempPath(), "LoadShedWatch-uninstall.log");

void Log(string m)
{
    var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {m}";
    Console.WriteLine(line);
    try { File.AppendAllText(UninstallLog(), line + Environment.NewLine); } catch { }
}

int Pause(int code)
{
    Console.WriteLine("Press any key to close...");
    try { Console.ReadKey(intercept: true); } catch { }
    return code;
}
