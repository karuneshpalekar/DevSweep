using DevSweep.App.ViewModels;
using DevSweep.App.ViewModels.Settings;
using DevSweep.Core.Agents;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace DevSweep.App.Shots;

internal sealed partial class ScreenshotTour
{
    /// <summary>
    /// Settings: every section is on the page, every control is reachable by its automation name, search filters the sections,
    /// the identity editor refuses a bad email, and one shot per group (the page scrolled to it, as the chip does).
    /// </summary>
    private async Task SettingsWalkAsync(string suffix)
    {
        await GoAsync("settings");
        SettingsViewModel vm = model.SettingsPage;
        vm.Search = string.Empty;
        await window.WaitForRenderAsync();

        foreach (SettingsSection section in SettingsSections.All)
        {
            if (section.Id is "downloads" or "editor" && model.Projects.Source is null)
            {
                continue;
            }

            Require(window.Find<StackPanel>("Settings section: " + section.Title) is not null, $"settings: the section '{section.Title}' is not on the page");
        }

        string[] buttons =
        [
            "Check now", "Send a test notification", "Add a GitHub account", "Refresh the accounts", "Add a project folder",
            "Copy scan report", "Add a folder DevSweep never scans", "Copy diagnostics (version, flags, modules)", "Open log folder",
            "Open Windows Settings, Privacy and security", "Open Windows Security, Ransomware protection (Controlled folder access)",
        ];
        foreach (string name in buttons)
        {
            Require(window.Find<Button>(name) is not null, $"settings: the button '{name}' is not reachable");
        }

        foreach (string name in (string[])["Check for updates automatically", "Open DevSweep at login and keep it in the tray", "Scan on a schedule", "Alert when the disk is nearly full", "Measure exact sizes during the scan"])
        {
            Require(window.Find<ToggleSwitch>(name) is not null, $"settings: the switch '{name}' is not reachable");
        }

        Require(window.Find<TextBox>("Search settings") is not null, "settings: no search box");

        // Search shows only the matching sections.
        TextBox box = window.Find<TextBox>("Search settings")!;
        box.Text = "schedule";
        await window.WaitForRenderAsync();
        Require(vm.Shows("schedule") && !vm.Shows("alerts"), "settings: searching 'schedule' did not narrow the sections");
        Require(window.Find<StackPanel>("Settings section: Alert me when")!.Visibility == Visibility.Collapsed, "settings: the Alerts section stayed visible while searching");
        await ShotAsync("settings-search", suffix);
        box.Text = string.Empty;
        await window.WaitForRenderAsync();
        Require(vm.VisibleSections.Count == SettingsSections.All.Count, "settings: clearing the search did not bring every section back");

        // The identity editor refuses an email that is not one.
        if (window.Find<TextBox>("Email for commits as alex-acme") is { } email && window.Find<Button>("Save the commit identity for alex-acme") is { } save)
        {
            window.Find<TextBox>("Name for commits as alex-acme")!.Text = "Alex Doe";
            email.Text = "not-an-email";
            await window.WaitForRenderAsync();
            Require(!save.IsEnabled, "settings: Save was enabled for an invalid email");
            email.Text = "alex@acme.example";
            await window.WaitForRenderAsync();
            Require(save.IsEnabled, "settings: Save stayed disabled for a valid identity");
            email.Text = string.Empty;
            window.Find<TextBox>("Name for commits as alex-acme")!.Text = string.Empty;
            await window.WaitForRenderAsync();
        }

        Log.Write("settings: every section and control is reachable, search narrows the sections, the identity editor validates the email");

        foreach ((string group, _) in SettingsSections.Groups)
        {
            model.OpenSettings(SettingsSections.All.First(s => s.Group == group).Id);
            await window.WaitForRenderAsync();
            await ShotAsync("settings-" + group, suffix);
        }

        // Folders DevSweep never scans (P14): the sample list has one folder with its remove button.
        model.OpenSettings("excluded");
        await window.WaitForRenderAsync();
        Require(vm.ExcludedFolders.Count > 0, "settings: the sample has no excluded folder");
        Require(window.Find<Button>("Stop excluding " + vm.ExcludedFolders[0]) is not null, "settings: no remove button for an excluded folder");
        await ShotAsync("settings-excluded", suffix);

        await AgentsAsync(suffix);

        model.OpenSettings("appearance");
        await window.WaitForRenderAsync();
    }

    /// <summary>
    /// AI coding agents (P24) on the sample profile, which only exists in memory: Claude Code is on the PC with the skill added (Remove),
    /// Codex wasn't found (Add), devsweep is on PATH. Add then Remove for Codex changes the row and leaves it as it was.
    /// </summary>
    private async Task AgentsAsync(string suffix)
    {
        SettingsViewModel vm = model.SettingsPage;
        model.OpenSettings("agents");
        await window.WaitForRenderAsync();
        Require(window.Find<StackPanel>("Settings section: AI coding agents") is not null, "settings: no AI coding agents section");
        Require(window.Find<Button>("Remove the DevSweep skill from Claude Code") is not null, "settings: Claude Code's skill has no Remove button");
        Require(window.Find<Button>("Add the DevSweep skill to Codex") is not null, "settings: Codex has no Add button");
        Require(vm.Agents.OnPath, "settings: the sample profile should have devsweep on PATH");
        vm.Agents.Add(CodingAgent.Codex);
        await window.WaitForRenderAsync();
        Require(vm.Agents.Rows.Single(r => r.Agent == CodingAgent.Codex).State == SkillState.Installed, "settings: Add didn't add Codex's skill");
        Require(window.Find<Button>("Remove the DevSweep skill from Codex") is not null, "settings: Codex has no Remove button after Add");
        vm.Agents.Remove(CodingAgent.Codex);
        await window.WaitForRenderAsync();
        Require(vm.Agents.Rows.Single(r => r.Agent == CodingAgent.Codex).State == SkillState.NotInstalled, "settings: Remove didn't remove Codex's skill");
        Require(vm.Agents.Problem is null, "settings: Add or Remove reported a problem: " + vm.Agents.Problem);
        await ShotAsync("settings-agents", suffix);
        Log.Write("settings: agents ok (Claude Code added, Codex add and remove, devsweep on PATH)");
    }
}
