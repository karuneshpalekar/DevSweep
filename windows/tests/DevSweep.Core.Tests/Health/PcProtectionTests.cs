using System.Text.Json;
using DevSweep.Core.Health;
using DevSweep.Core.Health.Ports;
using DevSweep.Core.Health.Security;
using Xunit;

namespace DevSweep.Core.Tests.Health;

/// <summary>"Is this PC protected?" on fake readings only: nothing here reads or changes the real machine's settings.</summary>
public sealed class PcProtectionTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 22, 12, 0, 0, TimeSpan.Zero);

    private static readonly Dictionary<FirewallProfile, bool> AllOn = new() { [FirewallProfile.Domain] = true, [FirewallProfile.Private] = true, [FirewallProfile.Public] = true };

    /// <summary>Everything on.</summary>
    private static ProtectionReadings Good => new()
    {
        BitLocker = 1,
        Firewall = AllOn,
        Connected = [FirewallProfile.Private],
        Antivirus = [new AntivirusProduct("Microsoft Defender Antivirus", 397568)],
        SecureBoot = 1,
        UacKeyFound = true,
        EnableLua = 1,
        ConsentPromptBehaviorAdmin = 5,
        SmartScreenKeyFound = true,
        SmartScreenSetting = "Warn",
        LastUpdate = Now.AddDays(-10),
    };

    private static PcProtection Get(ProtectionReadings readings, ProtectionKind kind)
        => PcProtections.Evaluate(readings, Now).Single(p => p.Kind == kind);

    [Fact]
    public void Every_protection_is_on_when_Windows_says_so_and_nothing_needs_attention()
    {
        IReadOnlyList<PcProtection> all = PcProtections.Evaluate(Good, Now);
        Assert.Equal(Enum.GetValues<ProtectionKind>(), all.Select(p => p.Kind));
        Assert.All(all, p => Assert.Equal(ProtectionState.On, p.State));
        Assert.All(all, p => Assert.Equal("Nothing to do.", p.WhatToDo));
        Assert.DoesNotContain(all, p => p.NeedsAttention);
        Assert.All(all, p => Assert.True(PcProtections.IsSettingsLink(p.SettingsLink), p.Kind + " has no settings link DevSweep may open"));
        Assert.Equal("Recent", Get(Good, ProtectionKind.WindowsUpdate).Status);
        Assert.Equal("On", Get(Good, ProtectionKind.Firewall).Status);
    }

    [Fact]
    public void Nothing_answered_is_couldnt_tell_for_every_protection_never_a_guess()
    {
        IReadOnlyList<PcProtection> all = PcProtections.Evaluate(new ProtectionReadings(), Now);
        Assert.All(all, p => Assert.Equal(ProtectionState.Unknown, p.State));
        Assert.All(all, p => Assert.Equal("Couldn't tell", p.Status));
        Assert.All(all, p => Assert.False(p.NeedsAttention));
        Assert.All(all, p => Assert.StartsWith("Windows didn't give a clear answer", p.WhatToDo, StringComparison.Ordinal));
        PcProtection encryption = all.Single(p => p.Kind == ProtectionKind.DeviceEncryption);
        Assert.StartsWith("Couldn't tell without administrator rights", encryption.Detail, StringComparison.Ordinal);
        Assert.True(encryption.CommandNeedsAdmin);
        Assert.Contains("administrator terminal", encryption.WhatToDo, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(1, ProtectionState.On)]
    [InlineData(6, ProtectionState.On)]
    [InlineData(3, ProtectionState.On)]
    [InlineData(2, ProtectionState.Off)]
    [InlineData(4, ProtectionState.Off)]
    [InlineData(5, ProtectionState.Off)]
    [InlineData(8, ProtectionState.Off)]
    [InlineData(0, ProtectionState.Unknown)] // what a standard user is told when only an administrator may read it
    [InlineData(99, ProtectionState.Unknown)]
    public void Device_encryption_follows_the_drives_BitLocker_state(int value, ProtectionState expected)
    {
        PcProtection p = Get(Good with { BitLocker = value, SystemDrive = "D:" }, ProtectionKind.DeviceEncryption);
        Assert.Equal(expected, p.State);
        Assert.Contains("D:", p.Detail + p.Command, StringComparison.Ordinal);
        Assert.Equal(expected == ProtectionState.Off, p.NeedsAttention);
        if (expected == ProtectionState.Off)
        {
            Assert.Contains("Device encryption", p.WhatToDo, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Suspended_and_waiting_for_activation_say_why_they_count_as_off()
    {
        Assert.Contains("suspended", Get(Good with { BitLocker = 5 }, ProtectionKind.DeviceEncryption).Detail, StringComparison.Ordinal);
        Assert.Contains("waiting for activation", Get(Good with { BitLocker = 8 }, ProtectionKind.DeviceEncryption).Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void The_firewall_matters_for_the_network_this_PC_is_on()
    {
        var publicOff = new Dictionary<FirewallProfile, bool>(AllOn) { [FirewallProfile.Public] = false };

        PcProtection onPublic = Get(Good with { Firewall = publicOff, Connected = [FirewallProfile.Public] }, ProtectionKind.Firewall);
        Assert.Equal(ProtectionState.Off, onPublic.State);
        Assert.True(onPublic.NeedsAttention);
        Assert.Contains("Off for public networks, the kind this PC is on now", onPublic.Detail, StringComparison.Ordinal);

        PcProtection onPrivate = Get(Good with { Firewall = publicOff, Connected = [FirewallProfile.Private] }, ProtectionKind.Firewall);
        Assert.Equal(ProtectionState.On, onPrivate.State);
        Assert.Contains("Off for public networks, which matters if you join one", onPrivate.Detail, StringComparison.Ordinal);

        PcProtection notConnected = Get(Good with { Firewall = publicOff, Connected = [] }, ProtectionKind.Firewall);
        Assert.Equal(ProtectionState.Off, notConnected.State);

        PcProtection networkUnknown = Get(Good with { Firewall = publicOff, Connected = null }, ProtectionKind.Firewall);
        Assert.Equal(ProtectionState.Unknown, networkUnknown.State);
        Assert.Contains("didn't say which kind of network", networkUnknown.Detail, StringComparison.Ordinal);

        Assert.Equal(ProtectionState.On, Get(Good with { Connected = null }, ProtectionKind.Firewall).State);
        Assert.Equal(ProtectionState.Unknown, Get(Good with { Firewall = null }, ProtectionKind.Firewall).State);
    }

    [Fact]
    public void Antivirus_is_on_when_any_registered_product_protects_in_real_time()
    {
        PcProtection thirdParty = Get(Good with { Antivirus = [new AntivirusProduct("Microsoft Defender Antivirus", 393472), new AntivirusProduct("Contoso Antivirus", 266240)] }, ProtectionKind.Antivirus);
        Assert.Equal(ProtectionState.On, thirdParty.State);
        Assert.StartsWith("Contoso Antivirus is protecting", thirdParty.Detail, StringComparison.Ordinal);

        PcProtection off = Get(Good with { Antivirus = [new AntivirusProduct("Microsoft Defender Antivirus", 393472)] }, ProtectionKind.Antivirus);
        Assert.Equal(ProtectionState.Off, off.State);
        Assert.Contains("real-time protection is off", off.Detail, StringComparison.Ordinal);
        Assert.True(off.NeedsAttention);

        // Windows Server lists no antivirus in Security Center: Defender's own answer decides, and without it DevSweep can't tell.
        Assert.Equal(ProtectionState.Unknown, Get(Good with { Antivirus = [] }, ProtectionKind.Antivirus).State);
        Assert.Equal(ProtectionState.Unknown, Get(Good with { Antivirus = null }, ProtectionKind.Antivirus).State);
        Assert.Equal(ProtectionState.On, Get(Good with { Antivirus = [], DefenderRealTime = true }, ProtectionKind.Antivirus).State);
        PcProtection defenderOff = Get(Good with { Antivirus = null, DefenderRealTime = false }, ProtectionKind.Antivirus);
        Assert.Equal(ProtectionState.Off, defenderOff.State);
        Assert.True(defenderOff.NeedsAttention);

        PcProtection outOfDate = Get(Good with { Antivirus = [new AntivirusProduct("Microsoft Defender Antivirus", 397584)] }, ProtectionKind.Antivirus);
        Assert.Equal(ProtectionState.On, outOfDate.State);
        Assert.Contains("out of date", outOfDate.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void Secure_Boot_is_optional_so_off_never_counts()
    {
        PcProtection off = Get(Good with { SecureBoot = 0 }, ProtectionKind.SecureBoot);
        Assert.Equal(ProtectionState.Off, off.State);
        Assert.True(off.Optional);
        Assert.False(off.NeedsAttention);
        Assert.Equal("Off, optional", off.Status);
        Assert.Equal(ProtectionState.Unknown, Get(Good with { SecureBoot = null }, ProtectionKind.SecureBoot).State);
        Assert.Single(PcProtections.Evaluate(Good, Now), p => p.Optional);
    }

    [Fact]
    public void User_Account_Control_is_off_when_disabled_or_set_to_never_notify()
    {
        Assert.Equal(ProtectionState.Off, Get(Good with { EnableLua = 0 }, ProtectionKind.UserAccountControl).State);
        PcProtection never = Get(Good with { ConsentPromptBehaviorAdmin = 0 }, ProtectionKind.UserAccountControl);
        Assert.Equal(ProtectionState.Off, never.State);
        Assert.Contains("never notify", never.Detail, StringComparison.Ordinal);
        Assert.Equal(ProtectionState.On, Get(Good with { EnableLua = null, ConsentPromptBehaviorAdmin = null }, ProtectionKind.UserAccountControl).State);
        Assert.Equal(ProtectionState.Unknown, Get(Good with { UacKeyFound = false }, ProtectionKind.UserAccountControl).State);
        Assert.Equal(PcProtections.UacSettings, never.SettingsLink);
    }

    [Fact]
    public void SmartScreen_policy_wins_over_the_local_setting_and_odd_values_are_not_guessed()
    {
        PcProtection policyOff = Get(Good with { SmartScreenPolicy = 0, SmartScreenSetting = "Warn" }, ProtectionKind.SmartScreen);
        Assert.Equal(ProtectionState.Off, policyOff.State);
        Assert.Contains("Group Policy", policyOff.WhatToDo, StringComparison.Ordinal);
        Assert.Equal(ProtectionState.On, Get(Good with { SmartScreenPolicy = 1, SmartScreenSetting = "Off" }, ProtectionKind.SmartScreen).State);
        Assert.Equal(ProtectionState.Off, Get(Good with { SmartScreenSetting = "Off" }, ProtectionKind.SmartScreen).State);
        Assert.Equal(ProtectionState.On, Get(Good with { SmartScreenSetting = "RequireAdmin" }, ProtectionKind.SmartScreen).State);
        Assert.Equal(ProtectionState.On, Get(Good with { SmartScreenSetting = null }, ProtectionKind.SmartScreen).State);
        Assert.Equal(ProtectionState.Unknown, Get(Good with { SmartScreenSetting = "Sometimes" }, ProtectionKind.SmartScreen).State);
        Assert.Equal(ProtectionState.Unknown, Get(Good with { SmartScreenKeyFound = false, SmartScreenSetting = null }, ProtectionKind.SmartScreen).State);
    }

    [Fact]
    public void Windows_Update_is_out_of_date_after_60_days()
    {
        PcProtection recent = Get(Good with { LastUpdate = Now.AddDays(-60) }, ProtectionKind.WindowsUpdate);
        Assert.Equal(ProtectionState.On, recent.State);
        PcProtection old = Get(Good with { LastUpdate = Now.AddDays(-90) }, ProtectionKind.WindowsUpdate);
        Assert.Equal(ProtectionState.Off, old.State);
        Assert.Equal("Out of date", old.Status);
        Assert.True(old.NeedsAttention);
        Assert.Contains("90 days ago, on 23 September 2026", old.Detail, StringComparison.Ordinal);
        Assert.Contains("today", Get(Good with { LastUpdate = Now }, ProtectionKind.WindowsUpdate).Detail, StringComparison.Ordinal);
        Assert.Equal(ProtectionState.Unknown, Get(Good with { LastUpdate = null }, ProtectionKind.WindowsUpdate).State);
    }

    [Fact]
    public void Only_Settings_and_Windows_Security_pages_are_opened()
    {
        Assert.True(PcProtections.IsSettingsLink("ms-settings:windowsupdate"));
        Assert.True(PcProtections.IsSettingsLink("windowsdefender://threat/"));
        Assert.True(PcProtections.IsSettingsLink("UserAccountControlSettings.exe"));
        Assert.False(PcProtections.IsSettingsLink("https://example.com"));
        Assert.False(PcProtections.IsSettingsLink(@"C:\Windows\System32\cmd.exe"));
        Assert.False(PcProtections.IsSettingsLink(null));
        Assert.Equal("Open Windows Security", PcProtections.ButtonText("windowsdefender://network/"));
        Assert.Equal("Open Settings", PcProtections.ButtonText("ms-settings:windowsupdate"));
    }

    [Fact]
    public void The_PowerShell_answer_is_read_line_by_line_and_missing_parts_stay_unanswered()
    {
        const string output = "bitlocker=1\r\nnetworks=2\r\nnetwork=1\r\nnetwork=0\r\nantivirus-count=2\r\nantivirus=397568|Microsoft Defender Antivirus\r\nantivirus=266240|Contoso | Antivirus\r\nupdate=2026-12-01T08:30:00\r\nhotfix=2026-11-12\r\ndone=1\r\n";
        ProtectionReadings r = WindowsProtectionReader.Parse(output, new ProtectionReadings { SecureBoot = 1 });
        Assert.Equal(1, r.BitLocker);
        FirewallProfile[] connected = [FirewallProfile.Private, FirewallProfile.Public];
        Assert.Equal(connected, r.Connected);
        Assert.Equal(2, r.Antivirus!.Count);
        Assert.Equal("Contoso | Antivirus", r.Antivirus[1].Name);
        Assert.True(r.Antivirus[0].RealTime);
        Assert.Equal(new DateTimeOffset(2026, 12, 1, 8, 30, 0, TimeSpan.Zero), r.LastUpdate);
        Assert.Equal(1, r.SecureBoot);

        ProtectionReadings fallback = WindowsProtectionReader.Parse("hotfix=2026-11-12\nnetworks=0\n");
        Assert.True(WindowsProtectionReader.Parse("antivirus-count=0\ndefender=1\n").DefenderRealTime);
        Assert.False(WindowsProtectionReader.Parse("defender=0\n").DefenderRealTime);
        Assert.Equal(new DateTimeOffset(2026, 11, 12, 0, 0, 0, TimeSpan.Zero), fallback.LastUpdate);
        Assert.Empty(fallback.Connected!);
        Assert.Null(fallback.Antivirus);
        Assert.Null(fallback.BitLocker);

        ProtectionReadings nothing = WindowsProtectionReader.Parse("done=1\n");
        Assert.Null(nothing.Connected);
        Assert.Null(nothing.LastUpdate);
    }

    [Fact]
    public void The_Health_service_reads_protections_from_its_reader()
    {
        var checks = new HealthChecks(new HealthFeatures(true, true, true)) { ProtectionReader = new FixedProtectionReader(Good with { SecureBoot = 0 }) };
        Assert.IsType<FixedProtectionReader>(checks.ProtectionReader);
        Assert.Equal(ProtectionState.On, PcProtections.Evaluate(checks.ProtectionReader.Read(), Now).Single(p => p.Kind == ProtectionKind.Antivirus).State);
    }

    [Fact]
    public void Security_json_has_the_secrets_and_the_protections()
    {
        var result = new SecurityResult
        {
            Date = Now,
            Looked = [@"C:\Users\alex\Downloads"],
            Protections = PcProtections.Evaluate(Good with { SecureBoot = 0, BitLocker = null }, Now),
        };
        using JsonDocument json = JsonDocument.Parse(HealthJson.Security(result));
        JsonElement root = json.RootElement;
        Assert.Equal(JsonValueKind.Array, root.GetProperty("findings").ValueKind);
        JsonElement protections = root.GetProperty("protections");
        Assert.Equal(7, protections.GetArrayLength());
        JsonElement secureBoot = protections.EnumerateArray().Single(p => p.GetProperty("kind").GetString() == "SecureBoot");
        Assert.Equal("Off", secureBoot.GetProperty("state").GetString());
        Assert.Equal("Off, optional", secureBoot.GetProperty("status").GetString());
        Assert.True(secureBoot.GetProperty("optional").GetBoolean());
        Assert.False(secureBoot.GetProperty("needsAttention").GetBoolean());
        Assert.Equal("protection:SecureBoot", secureBoot.GetProperty("id").GetString());
        foreach (string name in (string[])["title", "summary", "detail", "why", "whatToDo", "command", "settingsLink"])
        {
            Assert.True(secureBoot.TryGetProperty(name, out _), "no " + name);
        }

        JsonElement encryption = protections.EnumerateArray().Single(p => p.GetProperty("kind").GetString() == "DeviceEncryption");
        Assert.Equal("Unknown", encryption.GetProperty("state").GetString());
        Assert.Equal("Couldn't tell", encryption.GetProperty("status").GetString());
    }

    [Fact]
    public void Ports_json_leaves_out_command_lines()
    {
        var result = new PortsResult
        {
            Date = Now,
            Ports =
            [
                new ListeningPort { Port = 5432, Protocol = PortProtocol.Tcp, Pid = 42, ProcessName = "postgres", Label = "PostgreSQL", CommandLine = "postgres --password=fake-do-not-use" },
            ],
        };
        string text = HealthJson.Ports(result);
        Assert.DoesNotContain("fake-do-not-use", text, StringComparison.Ordinal);
        using JsonDocument json = JsonDocument.Parse(text);
        JsonElement port = json.RootElement.GetProperty("ports")[0];
        Assert.Equal(5432, port.GetProperty("port").GetInt32());
        Assert.False(port.TryGetProperty("commandLine", out _));
    }
}
