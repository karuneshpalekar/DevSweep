using System.Globalization;
using DevSweep.Core.Detectors;
using DevSweep.Core.Health.Ports;

namespace DevSweep.Core.Health.Security;

/// <summary>One of Windows' own protections (the Mac's "Is this Mac protected?").</summary>
public enum ProtectionKind
{
    DeviceEncryption,
    Firewall,
    Antivirus,
    SecureBoot,
    UserAccountControl,
    SmartScreen,
    WindowsUpdate,
}

/// <summary>Whether a protection is on. <see cref="Unknown"/> is "Couldn't tell": Windows didn't answer clearly, and DevSweep never guesses.</summary>
public enum ProtectionState
{
    On,
    Off,
    Unknown,
}

/// <summary>
/// One of Windows' own protections and whether it's on. DevSweep only reads the setting; turning one on is always done
/// by the person, in Settings or Windows Security.
/// </summary>
public sealed record PcProtection
{
    public const string IdPrefix = "protection:";

    public string Id => IdPrefix + Kind;

    public required ProtectionKind Kind { get; init; }

    public required ProtectionState State { get; init; }

    public required string Title { get; init; }

    /// <summary>What it does, in one line.</summary>
    public required string Summary { get; init; }

    /// <summary>What DevSweep read ("On for private networks, the kind this PC is on now").</summary>
    public required string Detail { get; init; }

    public required string Why { get; init; }

    public required string WhatToDo { get; init; }

    /// <summary>The PowerShell command whose answer this is, so anyone can check it themselves.</summary>
    public required string Command { get; init; }

    /// <summary>The command only answers in an administrator terminal (DevSweep itself never asks for administrator rights).</summary>
    public bool CommandNeedsAdmin { get; init; }

    /// <summary>The Settings or Windows Security page where the person turns it on (<c>ms-settings:</c>, <c>windowsdefender:</c>).</summary>
    public string? SettingsLink { get; init; }

    /// <summary>Off by default or on purpose on many PCs, so when off it's a suggestion, never counted as a problem.</summary>
    public bool Optional { get; init; }

    /// <summary>Off and worth acting on.</summary>
    public bool NeedsAttention => State == ProtectionState.Off && !Optional;

    /// <summary>The status tag: "On", "Off", "Off, optional", "Couldn't tell" (Windows Update: "Recent", "Out of date").</summary>
    public string Status => (State, Kind) switch
    {
        (ProtectionState.On, ProtectionKind.WindowsUpdate) => "Recent",
        (ProtectionState.Off, ProtectionKind.WindowsUpdate) => "Out of date",
        (ProtectionState.On, _) => "On",
        (ProtectionState.Off, _) => Optional ? "Off, optional" : "Off",
        _ => "Couldn't tell",
    };
}

/// <summary>A product registered with Windows Security Center (<c>root/SecurityCenter2</c> <c>AntiVirusProduct</c>).</summary>
public sealed record AntivirusProduct(string Name, long ProductState)
{
    /// <summary>Real-time protection is on (bit 12 of <c>productState</c>).</summary>
    public bool RealTime => ((ProductState >> 12) & 1) == 1;

    /// <summary>Its virus definitions are out of date (bit 4).</summary>
    public bool OutOfDate => (ProductState & 0x10) != 0;
}

/// <summary>What Windows answered, before it is judged. Null means no answer. Tests build these by hand.</summary>
public sealed record ProtectionReadings
{
    /// <summary>The system drive ("C:").</summary>
    public string SystemDrive { get; init; } = "C:";

    /// <summary>The shell property <c>System.Volume.BitLockerProtection</c> of the system drive.</summary>
    public int? BitLocker { get; init; }

    /// <summary>Whether Windows Firewall is on, per profile; null when its settings couldn't be read.</summary>
    public IReadOnlyDictionary<FirewallProfile, bool>? Firewall { get; init; }

    /// <summary>The kinds of network this PC is connected to now (empty: not connected); null when Windows didn't say.</summary>
    public IReadOnlyList<FirewallProfile>? Connected { get; init; }

    /// <summary>Antivirus products Security Center lists; null when it didn't answer (Windows Server has none).</summary>
    public IReadOnlyList<AntivirusProduct>? Antivirus { get; init; }

    /// <summary>Microsoft Defender's own answer (<c>Get-MpComputerStatus</c>), asked only when Security Center lists no antivirus (Windows Server).</summary>
    public bool? DefenderRealTime { get; init; }

    /// <summary><c>UEFISecureBootEnabled</c>; null when the value is missing.</summary>
    public int? SecureBoot { get; init; }

    /// <summary>The UAC policy key exists.</summary>
    public bool UacKeyFound { get; init; }

    public int? EnableLua { get; init; }

    public int? ConsentPromptBehaviorAdmin { get; init; }

    /// <summary>The Explorer key that holds <c>SmartScreenEnabled</c> exists.</summary>
    public bool SmartScreenKeyFound { get; init; }

    /// <summary>Group Policy <c>EnableSmartScreen</c>.</summary>
    public int? SmartScreenPolicy { get; init; }

    /// <summary><c>SmartScreenEnabled</c> ("Warn", "Off", ...).</summary>
    public string? SmartScreenSetting { get; init; }

    /// <summary>When Windows Update last installed updates.</summary>
    public DateTimeOffset? LastUpdate { get; init; }
}

/// <summary>Reads the protections' settings. Faked in tests: they never read the real machine.</summary>
public interface IProtectionReader
{
    ProtectionReadings Read();
}

/// <summary>Fixed readings (tests and sample data).</summary>
public sealed class FixedProtectionReader(ProtectionReadings readings) : IProtectionReader
{
    public ProtectionReadings Read() => readings;
}

/// <summary>Judges <see cref="ProtectionReadings"/>: each protection On, Off or "Couldn't tell", with why it matters and how to turn it on.</summary>
public static class PcProtections
{
    /// <summary>Windows Update older than this is out of date: Microsoft ships security fixes monthly, so two have been missed.</summary>
    public const int UpdateDays = 60;

    public const string UacSettings = "UserAccountControlSettings.exe";

    private const string Unclear = "Windows didn't give a clear answer, so DevSweep won't guess. Run the command below in PowerShell to see what it says.";

    /// <summary>Every protection, in the order shown.</summary>
    public static IReadOnlyList<PcProtection> Evaluate(ProtectionReadings readings, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(readings);
        return [Encryption(readings), Firewall(readings), Antivirus(readings), SecureBoot(readings), Uac(readings), SmartScreen(readings), Update(readings, now)];
    }

    /// <summary>Only links DevSweep itself sets are ever opened: a Settings or Windows Security page, or Windows' UAC settings.</summary>
    public static bool IsSettingsLink(string? link)
        => link is not null && (link.StartsWith("ms-settings:", StringComparison.OrdinalIgnoreCase)
            || link.StartsWith("windowsdefender://", StringComparison.OrdinalIgnoreCase)
            || string.Equals(link, UacSettings, StringComparison.OrdinalIgnoreCase));

    /// <summary>The button that opens the link.</summary>
    public static string ButtonText(string link)
    {
        ArgumentNullException.ThrowIfNull(link);
        return link.StartsWith("windowsdefender:", StringComparison.OrdinalIgnoreCase) ? "Open Windows Security"
            : string.Equals(link, UacSettings, StringComparison.OrdinalIgnoreCase) ? "Open User Account Control settings"
            : "Open Settings";
    }

    private static string ToDo(ProtectionState state, string whenOff, bool needsAdmin = false) => state switch
    {
        ProtectionState.On => "Nothing to do.",
        ProtectionState.Off => whenOff,
        _ => needsAdmin ? Unclear + " It answers only in an administrator terminal; DevSweep never asks for administrator rights." : Unclear,
    };

    private static PcProtection Encryption(ProtectionReadings r)
    {
        string drive = r.SystemDrive;
        (ProtectionState state, string detail) = r.BitLocker switch
        {
            1 or 6 => (ProtectionState.On, $"{drive} is encrypted and protected."),
            3 => (ProtectionState.On, $"{drive} is being encrypted now; it's fully protected when that finishes."),
            2 => (ProtectionState.Off, $"{drive} isn't encrypted."),
            4 => (ProtectionState.Off, $"{drive} is being decrypted."),
            5 => (ProtectionState.Off, $"Protection on {drive} is suspended: the drive is encrypted, but its key is stored unprotected. Windows does this during some updates and resumes it after a restart."),
            8 => (ProtectionState.Off, $"{drive} is encrypted but waiting for activation: its key isn't protected yet."),
            // 0 is what a standard user is told on PCs where only an administrator may read the drive's state.
            null or 0 => (ProtectionState.Unknown, "Couldn't tell without administrator rights: Windows didn't say whether " + drive + " is encrypted."),
            { } other => (ProtectionState.Unknown, string.Create(CultureInfo.InvariantCulture, $"Windows gave an answer DevSweep doesn't recognise ({other}).")),
        };
        return new PcProtection
        {
            Kind = ProtectionKind.DeviceEncryption,
            State = state,
            Title = "Device encryption",
            Summary = "Encrypts everything on this PC's drive (BitLocker)",
            Detail = detail,
            Why = "Without it, someone who takes this PC, or just its drive, can read every file on it, including source code, keys and saved sign-ins, without your password.",
            WhatToDo = ToDo(state, "In Settings, open Privacy & security, then Device encryption, and turn it on. On Windows Pro, use BitLocker drive encryption there instead. Keep the recovery key somewhere other than this PC (your Microsoft account keeps a copy if you sign in with one): without it, the files can't be recovered if Windows asks for it. If neither is offered, this PC's edition or hardware doesn't support it.", needsAdmin: true),
            Command = $"manage-bde -status {drive}",
            CommandNeedsAdmin = true,
            SettingsLink = "ms-settings:deviceencryption",
        };
    }

    private static string Names(IEnumerable<FirewallProfile> profiles)
        => Words.Join([.. profiles.Select(p => p.ToString().ToLowerInvariant())]);

    private static PcProtection Firewall(ProtectionReadings r)
    {
        ProtectionState state;
        string detail;
        if (r.Firewall is not { } profiles)
        {
            (state, detail) = (ProtectionState.Unknown, "The firewall's settings couldn't be read.");
        }
        else
        {
            List<FirewallProfile> off = [.. Enum.GetValues<FirewallProfile>().Where(p => !profiles.GetValueOrDefault(p, true))];
            if (off.Count == 0)
            {
                (state, detail) = (ProtectionState.On, "On for domain, private and public networks.");
            }
            else if (r.Connected is not { } connected)
            {
                (state, detail) = (ProtectionState.Unknown, $"Off for {Names(off)} networks, and Windows didn't say which kind of network this PC is on.");
            }
            else if (connected.Count == 0)
            {
                // Not connected: a network joined next starts as public.
                (state, detail) = off.Contains(FirewallProfile.Public)
                    ? (ProtectionState.Off, $"Off for {Names(off)} networks. This PC isn't connected now; networks you join start as public.")
                    : (ProtectionState.On, $"On for public networks, where new networks start. Off for {Names(off)} networks.");
            }
            else if (off.Intersect(connected).ToList() is { Count: > 0 } offHere)
            {
                (state, detail) = (ProtectionState.Off, $"Off for {Names(offHere)} networks, the kind this PC is on now.");
            }
            else
            {
                (state, detail) = (ProtectionState.On, $"On for {Names(connected.Distinct())} networks, the kind this PC is on now. Off for {Names(off)} networks, which matters if you join one.");
            }
        }

        return new PcProtection
        {
            Kind = ProtectionKind.Firewall,
            State = state,
            Title = "Windows Firewall",
            Summary = "Blocks unexpected connections from other devices",
            Detail = detail,
            Why = "It matters most on public or shared Wi-Fi, where others could reach dev servers and databases listening on your network. Windows ships with it on for every kind of network.",
            WhatToDo = ToDo(state, "Open Windows Security, Firewall & network protection, choose the network marked (active), and turn Microsoft Defender Firewall on. If another security product manages the firewall, turn it on there. If a dev server must be reachable from your phone, allow that app when Windows asks instead of turning the firewall off."),
            Command = "Get-NetFirewallProfile | Select-Object Name, Enabled; Get-NetConnectionProfile",
            SettingsLink = "windowsdefender://network/",
        };
    }

    private static PcProtection Antivirus(ProtectionReadings r)
    {
        (ProtectionState state, string detail) = r.Antivirus switch
        {
            null or [] when r.DefenderRealTime == true => (ProtectionState.On, "Microsoft Defender Antivirus is protecting this PC in real time."),
            null or [] when r.DefenderRealTime == false => (ProtectionState.Off, "Microsoft Defender Antivirus's real-time protection is off, and Windows Security lists no other antivirus."),
            null => (ProtectionState.Unknown, "Neither Windows Security Center nor Microsoft Defender answered."),
            [] => (ProtectionState.Unknown, "Windows Security lists no antivirus, and Microsoft Defender didn't answer. (Windows Server doesn't list antivirus there.)"),
            var products when products.Where(p => p.RealTime).ToList() is { Count: > 0 } active
                => (ProtectionState.On, $"{Words.Join([.. active.Select(p => p.Name)])} {(active.Count == 1 ? "is" : "are")} protecting this PC in real time."
                    + (active.All(p => p.OutOfDate) ? " Its virus definitions are out of date; Windows Update or the product itself updates them." : string.Empty)),
            var products => (ProtectionState.Off, $"{Words.Join([.. products.Select(p => p.Name)])} {(products.Count == 1 ? "is" : "are")} installed, but real-time protection is off."),
        };
        return new PcProtection
        {
            Kind = ProtectionKind.Antivirus,
            State = state,
            Title = "Virus protection",
            Summary = "Checks files for malware as they're downloaded and opened",
            Detail = detail,
            Why = "Real-time protection stops known malware before it runs. Developers run a lot of downloaded code: packages, install scripts and tools.",
            WhatToDo = ToDo(state, "Open Windows Security, Virus & threat protection, Manage settings, and turn Real-time protection on. If you use another antivirus, turn its protection on there. If you turned it off to speed up builds, put your projects on a Dev Drive or add their folders as exclusions instead."),
            Command = "Get-CimInstance -Namespace root/SecurityCenter2 -ClassName AntiVirusProduct | Select-Object displayName, productState; Get-MpComputerStatus | Select-Object RealTimeProtectionEnabled",
            SettingsLink = "windowsdefender://threat/",
        };
    }

    private static PcProtection SecureBoot(ProtectionReadings r)
    {
        (ProtectionState state, string detail) = r.SecureBoot switch
        {
            1 => (ProtectionState.On, "The firmware starts only signed boot software."),
            0 => (ProtectionState.Off, "The firmware doesn't check what starts before Windows."),
            null => (ProtectionState.Unknown, "Windows doesn't report Secure Boot on this PC. It may start in legacy BIOS mode, which has no Secure Boot."),
            { } other => (ProtectionState.Unknown, string.Create(CultureInfo.InvariantCulture, $"Windows gave an answer DevSweep doesn't recognise ({other}).")),
        };
        return new PcProtection
        {
            Kind = ProtectionKind.SecureBoot,
            State = state,
            Title = "Secure Boot",
            Summary = "Lets only trusted software start the PC",
            Detail = detail,
            Why = "It stops malware from loading before Windows does, where antivirus can't see it. It's a firmware setting, and some PCs turn it off on purpose, to start Linux or drivers that aren't signed, so DevSweep shows it as optional.",
            WhatToDo = ToDo(state, "It's turned on in the PC's firmware. In Settings, System, Recovery, choose Restart now next to Advanced startup, then Troubleshoot, Advanced options, UEFI Firmware Settings, and turn Secure Boot on there. If you turned it off on purpose for Linux or a driver, check that it still starts afterwards.", needsAdmin: true),
            Command = "Confirm-SecureBootUEFI",
            CommandNeedsAdmin = true,
            SettingsLink = "ms-settings:recovery",
            Optional = true,
        };
    }

    private static PcProtection Uac(ProtectionReadings r)
    {
        (ProtectionState state, string detail) = r switch
        {
            { UacKeyFound: false } => (ProtectionState.Unknown, "The User Account Control settings couldn't be read."),
            { EnableLua: 0 } => (ProtectionState.Off, "User Account Control is turned off: programs you run as an administrator get full rights without asking."),
            { ConsentPromptBehaviorAdmin: 0 } => (ProtectionState.Off, "Set to never notify: programs get administrator rights without asking."),
            _ => (ProtectionState.On, "Programs ask before they get administrator rights."),
        };
        return new PcProtection
        {
            Kind = ProtectionKind.UserAccountControl,
            State = state,
            Title = "User Account Control",
            Summary = "Asks before a program gets administrator rights",
            Detail = detail,
            Why = "Without it, any program you run, including an install script or a package's postinstall step, can change Windows and other people's files without you noticing.",
            WhatToDo = ToDo(state, "Open User Account Control settings and move the slider to one of the top two steps (the second is Windows' default). If it was turned off completely, Windows asks you to restart. If your organisation manages this PC, it may be set by Group Policy."),
            Command = @"Get-ItemProperty HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System | Select-Object EnableLUA, ConsentPromptBehaviorAdmin",
            SettingsLink = UacSettings,
        };
    }

    private static PcProtection SmartScreen(ProtectionReadings r)
    {
        (ProtectionState state, string detail) = r switch
        {
            { SmartScreenPolicy: 0 } => (ProtectionState.Off, "Turned off by Group Policy."),
            { SmartScreenPolicy: 1 } => (ProtectionState.On, "Turned on by Group Policy."),
            { SmartScreenKeyFound: false } => (ProtectionState.Unknown, "The SmartScreen setting couldn't be read."),
            { SmartScreenSetting: null } => (ProtectionState.On, "Not changed, so Windows' default applies: on."),
            { SmartScreenSetting: { } s } when s.Equals("Off", StringComparison.OrdinalIgnoreCase) => (ProtectionState.Off, "Check apps and files is turned off."),
            { SmartScreenSetting: { } s } when s is "Warn" or "Prompt" or "RequireAdmin" or "On" => (ProtectionState.On, "Check apps and files is on."),
            _ => (ProtectionState.Unknown, $"Windows gave an answer DevSweep doesn't recognise ({r.SmartScreenSetting})."),
        };
        return new PcProtection
        {
            Kind = ProtectionKind.SmartScreen,
            State = state,
            Title = "SmartScreen for apps and files",
            Summary = "Warns before an unknown downloaded app runs",
            Detail = detail,
            Why = "With it off, a downloaded app or file opens without Windows checking whether it's known malware or comes from an unknown publisher.",
            WhatToDo = ToDo(state, r.SmartScreenPolicy == 0
                ? "Your organisation turned it off with Group Policy, so it can only be turned on by them."
                : "Open Windows Security, App & browser control, Reputation-based protection settings, and turn on Check apps and files."),
            Command = @"Get-ItemProperty HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer -Name SmartScreenEnabled",
            SettingsLink = "windowsdefender://appbrowser/",
        };
    }

    private static PcProtection Update(ProtectionReadings r, DateTimeOffset now)
    {
        ProtectionState state;
        string detail;
        if (r.LastUpdate is not { } last)
        {
            (state, detail) = (ProtectionState.Unknown, "Windows didn't say when it last installed updates.");
        }
        else
        {
            int days = Math.Max(0, (int)(now - last).TotalDays);
            string ago = days switch { 0 => "today", 1 => "yesterday", _ => string.Create(CultureInfo.InvariantCulture, $"{days} days ago") };
            string date = last.ToString("d MMMM yyyy", CultureInfo.InvariantCulture);
            (state, detail) = days > UpdateDays
                ? (ProtectionState.Off, $"Updates were last installed {ago}, on {date}.")
                : (ProtectionState.On, $"Updates were last installed {ago}, on {date}.");
        }

        return new PcProtection
        {
            Kind = ProtectionKind.WindowsUpdate,
            State = state,
            Title = "Windows Update",
            Summary = "Installs Windows' security fixes",
            Detail = detail,
            Why = string.Create(CultureInfo.InvariantCulture, $"Microsoft fixes security holes every month. A PC that hasn't installed updates for over {UpdateDays} days is missing fixes for holes attackers already know about."),
            WhatToDo = ToDo(state, "Open Settings, Windows Update, and choose Check for updates. Install what it finds and restart when asked. If updates keep failing, try Settings, System, Troubleshoot, Other troubleshooters, Windows Update."),
            Command = "(New-Object -ComObject Microsoft.Update.AutoUpdate).Results.LastInstallationSuccessDate",
            SettingsLink = "ms-settings:windowsupdate",
        };
    }
}
