using System.Diagnostics;
using System.Security;
using System.Text;

namespace ShowMyTemps;

/// Uygulama yönetici izniyle çalıştığı için Run kayıt anahtarı işe yaramaz (UAC atlanır).
/// Bunun yerine "en yüksek ayrıcalıkla" çalışan bir oturum açma görevi kaydedilir.
internal static class Autostart
{
    private const string TaskName = "ShowMyTemps";

    public static bool IsEnabled() => Schtasks($"/query /tn \"{TaskName}\"") == 0;

    public static bool Set(bool on)
    {
        if (!on) return Schtasks($"/delete /tn \"{TaskName}\" /f") == 0;

        string exe = Environment.ProcessPath ?? Application.ExecutablePath;
        string user = $"{Environment.UserDomainName}\\{Environment.UserName}";
        string xml = $"""
            <?xml version="1.0" encoding="UTF-16"?>
            <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
              <RegistrationInfo><Description>ShowMyTemps donanım overlay'i</Description></RegistrationInfo>
              <Triggers>
                <LogonTrigger>
                  <Enabled>true</Enabled>
                  <UserId>{SecurityElement.Escape(user)}</UserId>
                  <Delay>PT5S</Delay>
                </LogonTrigger>
              </Triggers>
              <Principals>
                <Principal id="Author">
                  <UserId>{SecurityElement.Escape(user)}</UserId>
                  <LogonType>InteractiveToken</LogonType>
                  <RunLevel>HighestAvailable</RunLevel>
                </Principal>
              </Principals>
              <Settings>
                <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
                <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
                <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
                <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>
                <AllowHardTerminate>true</AllowHardTerminate>
                <StartWhenAvailable>false</StartWhenAvailable>
                <Priority>7</Priority>
                <IdleSettings>
                  <StopOnIdleEnd>false</StopOnIdleEnd>
                  <RestartOnIdle>false</RestartOnIdle>
                </IdleSettings>
              </Settings>
              <Actions Context="Author">
                <Exec><Command>{SecurityElement.Escape(exe)}</Command></Exec>
              </Actions>
            </Task>
            """;

        string tmp = Path.Combine(Path.GetTempPath(), "showmytemps_task.xml");
        try
        {
            File.WriteAllText(tmp, xml, Encoding.Unicode);
            return Schtasks($"/create /tn \"{TaskName}\" /xml \"{tmp}\" /f") == 0;
        }
        catch { return false; }
        finally { try { File.Delete(tmp); } catch { } }
    }

    private static int Schtasks(string args)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo("schtasks.exe", args)
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            });
            if (p == null) return -1;
            p.StandardOutput.ReadToEnd();
            p.StandardError.ReadToEnd();
            p.WaitForExit(5000);
            return p.ExitCode;
        }
        catch { return -1; }
    }
}
