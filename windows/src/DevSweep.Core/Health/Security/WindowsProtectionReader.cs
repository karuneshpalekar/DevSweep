using System.Globalization;
using DevSweep.Core.Cleaning;
using DevSweep.Core.Health.Ports;
using Microsoft.Win32;

namespace DevSweep.Core.Health.Security;

/// <summary>
/// Reads the protections' settings on this PC, read-only and without administrator rights. Registry values are read
/// directly (firewall profiles, Secure Boot, User Account Control, SmartScreen). What only COM or CIM answers (the drive's
/// BitLocker state as Explorer shows it, the connected networks, Security Center's antivirus list, Windows Update's last
/// install) comes from one Windows PowerShell call with a time limit: <c>System.Management</c> is reflection-based and
/// not usable from Native AOT. Anything that isn't answered stays null, which is "Couldn't tell".
/// </summary>
public sealed class WindowsProtectionReader : IProtectionReader
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(15);

    /// <summary>
    /// The PowerShell script: <c>key=value</c> lines, numbers and ISO dates only (no localised text), each part in its
    /// own <c>try</c> so one failure leaves the others.
    /// </summary>
    public const string Script = """
        [Console]::OutputEncoding = [Text.Encoding]::UTF8
        $ErrorActionPreference = 'Stop'
        try { $v = (New-Object -ComObject Shell.Application).NameSpace($env:SystemDrive + '\').Self.ExtendedProperty('System.Volume.BitLockerProtection'); if ($null -ne $v) { 'bitlocker=' + [int]$v } } catch { }
        try { $n = @(Get-NetConnectionProfile); 'networks=' + $n.Count; foreach ($p in $n) { 'network=' + [int]$p.NetworkCategory } } catch { }
        try { $a = @(Get-CimInstance -Namespace root/SecurityCenter2 -ClassName AntiVirusProduct -OperationTimeoutSec 5); 'antivirus-count=' + $a.Count; foreach ($p in $a) { 'antivirus=' + [int64]$p.productState + '|' + $p.displayName } } catch { }
        try { if (-not $a) { $m = Get-MpComputerStatus; 'defender=' + [int][bool]$m.RealTimeProtectionEnabled } } catch { }
        try { $d = (New-Object -ComObject Microsoft.Update.AutoUpdate).Results.LastInstallationSuccessDate; if ($d -and ([DateTime]$d).Year -ge 2000) { 'update=' + ([DateTime]$d).ToString('yyyy-MM-ddTHH:mm:ss', [Globalization.CultureInfo]::InvariantCulture) } } catch { }
        try { $h = Get-HotFix | Where-Object { $_.InstalledOn } | Sort-Object InstalledOn -Descending | Select-Object -First 1; if ($h) { 'hotfix=' + $h.InstalledOn.ToString('yyyy-MM-dd', [Globalization.CultureInfo]::InvariantCulture) } } catch { }
        'done=1'
        """;

    private const string UacKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System";
    private const string SmartScreenKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer";
    private const string SmartScreenPolicyKey = @"SOFTWARE\Policies\Microsoft\Windows\System";
    private const string SecureBootKey = @"SYSTEM\CurrentControlSet\Control\SecureBoot\State";

    public static WindowsProtectionReader Instance { get; } = new();

    public ProtectionReadings Read()
    {
        Task<string?> powershell = RunPowerShellAsync();
        ProtectionReadings registry = ReadRegistry();
        string? output;
        try
        {
            output = powershell.GetAwaiter().GetResult();
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            // No answer from PowerShell: what it would have told is "Couldn't tell".
            output = null;
        }

        return output is null ? registry : Parse(output, registry);
    }

    /// <summary>Fills in what the PowerShell call answered; lines it doesn't recognise are ignored.</summary>
    public static ProtectionReadings Parse(string output, ProtectionReadings? into = null)
    {
        ArgumentNullException.ThrowIfNull(output);
        ProtectionReadings r = into ?? new ProtectionReadings();
        var networks = new List<FirewallProfile>();
        var antivirus = new List<AntivirusProduct>();
        bool networksKnown = false, antivirusKnown = false;
        DateTimeOffset? update = null, hotfix = null;
        foreach (string raw in output.Split('\n'))
        {
            string line = raw.Trim();
            int eq = line.IndexOf('=', StringComparison.Ordinal);
            if (eq <= 0)
            {
                continue;
            }

            string key = line[..eq];
            string value = line[(eq + 1)..];
            switch (key)
            {
                case "bitlocker" when Number(value) is { } b:
                    r = r with { BitLocker = (int)b };
                    break;
                case "networks":
                    networksKnown = true;
                    break;
                case "network" when Number(value) is { } category:
                    networks.Add(category switch { 2 => FirewallProfile.Domain, 1 => FirewallProfile.Private, _ => FirewallProfile.Public });
                    break;
                case "antivirus-count":
                    antivirusKnown = true;
                    break;
                case "antivirus":
                    int bar = value.IndexOf('|', StringComparison.Ordinal);
                    if (bar > 0 && Number(value[..bar]) is { } state)
                    {
                        string name = value[(bar + 1)..].Trim();
                        antivirus.Add(new AntivirusProduct(name.Length > 0 ? name : "An antivirus", state));
                    }

                    break;
                case "defender" when Number(value) is { } defender:
                    r = r with { DefenderRealTime = defender != 0 };
                    break;
                case "update" when DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out DateTime u):
                    update = new DateTimeOffset(u, TimeSpan.Zero);
                    break;
                case "hotfix" when DateTime.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out DateTime h):
                    hotfix = new DateTimeOffset(h, TimeSpan.Zero);
                    break;
                default:
                    break;
            }
        }

        if (networksKnown)
        {
            r = r with { Connected = networks };
        }

        if (antivirusKnown)
        {
            r = r with { Antivirus = antivirus };
        }

        return r with { LastUpdate = update ?? hotfix ?? r.LastUpdate };
    }

    private static long? Number(string text)
        => long.TryParse(text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out long n) ? n : null;

    private static async Task<string?> RunPowerShellAsync()
    {
        string powershell = Path.Join(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");
        if (!File.Exists(powershell))
        {
            return null;
        }

        CommandResult result = await CommandRunner.RunAsync([powershell, "-NoProfile", "-NonInteractive", "-NoLogo", "-Command", Script], Limit).ConfigureAwait(false);
        return result.StartError is null && !result.TimedOut ? result.StandardOutput : null;
    }

    private static ProtectionReadings ReadRegistry()
    {
        var r = new ProtectionReadings
        {
            SystemDrive = Environment.GetEnvironmentVariable("SystemDrive") is { Length: > 0 } drive ? drive : "C:",
            Firewall = FirewallProfiles(),
        };
        try
        {
            using RegistryKey machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            using (RegistryKey? secureBoot = machine.OpenSubKey(SecureBootKey))
            {
                r = r with { SecureBoot = secureBoot?.GetValue("UEFISecureBootEnabled") as int? };
            }

            using (RegistryKey? uac = machine.OpenSubKey(UacKey))
            {
                r = r with { UacKeyFound = uac is not null, EnableLua = uac?.GetValue("EnableLUA") as int?, ConsentPromptBehaviorAdmin = uac?.GetValue("ConsentPromptBehaviorAdmin") as int? };
            }

            using (RegistryKey? policy = machine.OpenSubKey(SmartScreenPolicyKey))
            {
                r = r with { SmartScreenPolicy = policy?.GetValue("EnableSmartScreen") as int? };
            }

            using RegistryKey? explorer = machine.OpenSubKey(SmartScreenKey);
            r = r with { SmartScreenKeyFound = explorer is not null, SmartScreenSetting = explorer?.GetValue("SmartScreenEnabled") as string };
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            // What was read so far stands; the rest is "Couldn't tell".
        }

        return r;
    }

    private static Dictionary<FirewallProfile, bool>? FirewallProfiles()
    {
        try
        {
            using RegistryKey machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            using RegistryKey? policy = machine.OpenSubKey(DevSweep.Core.Health.Ports.Firewall.PolicyKey);
            if (policy is null)
            {
                return null;
            }

            var profiles = new Dictionary<FirewallProfile, bool>();
            foreach ((FirewallProfile profile, string local, string group) in (ReadOnlySpan<(FirewallProfile, string, string)>)[
                         (FirewallProfile.Domain, "DomainProfile", "DomainProfile"), (FirewallProfile.Private, "StandardProfile", "PrivateProfile"), (FirewallProfile.Public, "PublicProfile", "PublicProfile")])
            {
                // Group Policy first, then the local setting; a profile with neither is on (Windows' default).
                profiles[profile] = (WindowsFirewallConfig.Instance.ProfileValue(group, local, "EnableFirewall") ?? 1) != 0;
            }

            return profiles;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            return null;
        }
    }
}
