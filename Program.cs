namespace DnsSwitcher;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        using var mutex = new Mutex(true, @"Local\DnsSwitcher_SingleInstance_Mutex", out var isFirstInstance);
        if (!isFirstInstance)
        {
            MessageBox.Show(
                "DNS Switcher sudah berjalan (cek System Tray di pojok kanan bawah).",
                "DNS Switcher",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return;
        }

        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm());
    }
}
