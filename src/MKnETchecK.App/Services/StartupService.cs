using Microsoft.Win32;

namespace MKnETchecK.App.Services;

/// <summary>Inicio automático con Windows mediante HKCU\...\Run (no requiere administrador).</summary>
public static class StartupService
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "MKnETchecK";

    public static string Command => $"\"{Environment.ProcessPath}\" --minimized";

    public static bool IsEnabled()
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(RunKey, false);
            return k?.GetValue(ValueName) is string s && s.Length > 0;
        }
        catch { return false; }
    }

    public static bool SetEnabled(bool enabled)
    {
        try
        {
            using var k = Registry.CurrentUser.CreateSubKey(RunKey, true);
            if (enabled) k.SetValue(ValueName, Command, RegistryValueKind.String);
            else k.DeleteValue(ValueName, false);
            return true;
        }
        catch (Exception ex) { Log.Write("StartupService: " + ex.Message); return false; }
    }

    /// <summary>Si la ruta del ejecutable cambió (actualización/reinstalación en otra carpeta), repara la entrada.</summary>
    public static void RepairIfNeeded()
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(RunKey, true);
            if (k?.GetValue(ValueName) is string s && !string.Equals(s, Command, StringComparison.OrdinalIgnoreCase)) k.SetValue(ValueName, Command, RegistryValueKind.String);
        }
        catch { }
    }
}
