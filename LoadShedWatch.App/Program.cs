namespace LoadShedWatch.App;

static class Program
{
    [STAThread]
    static void Main()
    {
        // One tray app only — setup + double-clicks used to stack duplicates in Task Manager.
        using var mutex = new Mutex(true, @"Local\LoadShedWatch.App", out var owned);
        if (!owned) return;
        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm());
    }
}
