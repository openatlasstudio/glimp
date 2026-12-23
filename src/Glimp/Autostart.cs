using System;
using System.Diagnostics;
using Microsoft.Win32;

namespace Glimp;

/// <summary>
/// Starten met Windows.
/// - Store/MSIX: via de StartupTask uit het pakketmanifest.
/// - MSI (RDS): de installer zet een HKLM Run-regel met --autostart; de app stopt meteen als de gebruiker het heeft uitgezet.
/// - Losse exe: HKCU Run-regel.
/// </summary>
public static class Autostart
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    /// <summary>Draait Glimp als Store-app (MSIX)? Eén keer bepaald: buiten een pakket gooit Package.Current een fout.</summary>
    public static bool IsPackaged { get; } = DetectPackaged();

    // Apart gehouden zodat de WinRT-typen pas hier geladen worden.
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static bool DetectPackaged()
    {
        try { return Windows.ApplicationModel.Package.Current != null; }
        catch { return false; }
    }

    /// <summary>Store-app door Windows gestart bij aanmelden? Een StartupTask kan geen --autostart meegeven.</summary>
    public static bool StartedByStartupTask()
    {
        if (!IsPackaged) return false;
        try { return Windows.ApplicationModel.AppInstance.GetActivatedEventArgs()?.Kind == Windows.ApplicationModel.Activation.ActivationKind.StartupTask; }
        catch { return false; }
    }

    /// <summary>Gegevensmap van de Store-app. In %APPDATA% zou Windows de bestanden omleiden en ziet Verkenner ze niet.</summary>
    public static string PackagedDataDir => Windows.Storage.ApplicationData.Current.LocalFolder.Path;

    private static bool MachineWide()
    {
        try
        {
            using var k = Registry.LocalMachine.OpenSubKey(RunKey);
            return k?.GetValue(AppInfo.Name) != null;
        }
        catch { return false; }
    }

    /// <param name="byUser">De gebruiker zet de schakelaar nu zelf om (niet: controle bij het opstarten).</param>
    public static async void Sync(bool enabled, bool byUser = false)
    {
        try
        {
            if (IsPackaged)
            {
                var task = await Windows.ApplicationModel.StartupTask.GetAsync(AppInfo.StartupTaskId);
                if (enabled && task.State == Windows.ApplicationModel.StartupTaskState.Disabled) await task.RequestEnableAsync();
                // In Taakbeheer/Instellingen uitgezet: dat mag een app niet terugdraaien, dus de juiste pagina openen.
                else if (enabled && byUser && task.State == Windows.ApplicationModel.StartupTaskState.DisabledByUser)
                    Process.Start(new ProcessStartInfo("ms-settings:startupapps") { UseShellExecute = true });
                else if (!enabled && task.State == Windows.ApplicationModel.StartupTaskState.Enabled) task.Disable();
                return;
            }
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (enabled && !MachineWide())
            {
                var exe = Compat.ProcessPath ?? Process.GetCurrentProcess().MainModule!.FileName;
                key.SetValue(AppInfo.Name, $"\"{exe}\" --autostart");
            }
            else key.DeleteValue(AppInfo.Name, false);
        }
        catch (Exception ex) { App.Log(ex); }
    }
}
