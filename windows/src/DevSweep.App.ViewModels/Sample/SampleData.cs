using DevSweep.App.ViewModels.Places;
using DevSweep.Core.Agents;
using DevSweep.Core.Cleaning;
using DevSweep.Core.Health.Packages;
using DevSweep.Core.Health.Ports;
using DevSweep.Core.Health.Runtimes;
using DevSweep.Core.Health.Security;
using DevSweep.Core.Projects;
using DevSweep.Core.Projects.Git;
using DevSweep.Core.Projects.GitHub;
using DevSweep.Core.Projects.Storage;
using DevSweep.Core.Platform;
using DevSweep.Core.Platform.Quarantine;
using DevSweep.Core.Health.Alerts;
using DevSweep.Core.Review;
using DevSweep.Core.Rules;
using DevSweep.Core.Scanning;

namespace DevSweep.App.ViewModels.Sample;

/// <summary>
/// Made-up, deterministic data for screenshots and tests (the Mac app's screenshot
/// sample data, on Windows paths). Never used outside screenshot mode.
/// </summary>
public static class SampleData
{
    public const string Profile = @"C:\Users\alex";

    public const long GB = 1L << 30;

    public const long MB = 1L << 20;

    public static DateTimeOffset Now { get; } = new(2026, 11, 2, 10, 30, 0, TimeSpan.Zero);

    /// <summary>
    /// Settings, AI coding agents (P24) on a profile that only exists in memory: DevSweep installed per user with devsweep on PATH,
    /// Claude Code on this PC with the skill added, Codex not found. Nothing on disk is read or written.
    /// </summary>
    public static AgentSkills AgentSkillsOnSampleProfile()
    {
        string scripts = Profile + @"\AppData\Local\Programs\DevSweep\scripts";
        var files = new MemorySkillFiles();
        files.AddFile(scripts + @"\devsweep.exe");
        files.AddFolder(Profile + @"\.claude");
        var skills = new AgentSkills(new AgentSkillEnvironment(Profile, null, scripts + @";C:\Windows\system32", scripts + @"\devsweep.exe"), files);
        skills.Install(CodingAgent.ClaudeCode);
        return skills;
    }

    public static IReadOnlyList<Finding> Findings { get; } =
    [
        Make("npm-cache", "npm cache", Category.PackageCaches, Risk.Rebuilds, @"C:\Users\alex\AppData\Local\npm-cache", 3_412 * MB,
            "Every package npm has downloaded, kept so the next install can skip the download.",
            "3.3 GB of downloaded packages in C:\\Users\\alex\\AppData\\Local\\npm-cache.",
            "npm downloads packages again the next time a project installs them.",
            [Core.Cleaning.Check.Passed("npm cache: C:\\Users\\alex\\AppData\\Local\\npm-cache (the default; no npm_config_cache, no cache= in .npmrc)"), Core.Cleaning.Check.Passed("No npm or node process is running.")],
            [new CleanAction(CleanActionKind.Delete), new CleanAction(CleanActionKind.Manual, "Show npm's command", ["npm", "cache", "clean", "--force"], "Run npm cache clean --force in a terminal.")],
            wontLose: "Your projects, their node_modules and package-lock.json.", better: "Nothing to do regularly: npm trims nothing on its own, so clearing it twice a year is plenty."),
        Make("gradle-caches", "Gradle caches", Category.PackageCaches, Risk.Rebuilds, @"C:\Users\alex\.gradle\caches", 5_870 * MB,
            "Downloaded dependencies and build outputs Gradle keeps for every project.", "5.7 GB in C:\\Users\\alex\\.gradle\\caches.",
            "The next build downloads what it needs again; the first build is slower.",
            [Core.Cleaning.Check.Passed("Gradle home: C:\\Users\\alex\\.gradle (no GRADLE_USER_HOME)"), Core.Cleaning.Check.Warning("A Gradle daemon (java.exe) may be running; Review checks which files are in use.")],
            [new CleanAction(CleanActionKind.Delete)], measurement: SizeMeasurement.Overview),
        Make("pnpm-store", "pnpm store", Category.PackageCaches, Risk.Rebuilds, @"C:\Users\alex\AppData\Local\pnpm\store", 2_204 * MB,
            "Packages pnpm links into every project's node_modules.", "2.2 GB in the pnpm store; most of it is hard-linked into your projects.",
            "Projects keep working (their hard links keep the files); pnpm downloads again for new installs.",
            [Core.Cleaning.Check.Passed("Hard links counted once."), Core.Cleaning.Check.Warning("1.9 GB is shared with node_modules folders, so removing the store frees only 310 MB.")],
            [new CleanAction(CleanActionKind.Trash)], confidence: SizeConfidence.SharedLinks, freeable: 310 * MB),
        BrowserProfiles("chrome-cache", "Chrome", @"C:\Users\alex\AppData\Local\Google\Chrome\User Data",
            [
                ("Default", "Alex", "the profile Chrome opens with", 412 * MB, 100 * MB),
                ("Profile 1", "Work", "alex@contoso.example · used 2 days ago", 236 * MB, 50 * MB),
                ("Profile 4", "Old test", "used 7 months ago", 72 * MB, 0),
            ],
            "Quit Chrome.", ["chrome"]),
        BrowserProfiles("edge-cache", "Microsoft Edge", @"C:\Users\alex\AppData\Local\Microsoft\Edge\User Data",
            [
                ("Default", "Personal", "the profile Microsoft Edge opens with", 284 * MB, 56 * MB),
                ("Profile 1", "Contoso", "alex@contoso.example · used yesterday", 190 * MB, 0),
            ],
            "Quit Microsoft Edge (and turn off Startup boost if Edge keeps running in the background).", []),
        Make("jetbrains-old:IntelliJIdea2024.1", "IntelliJ IDEA 2024.1 settings and caches", Category.IdeVersions, Risk.OldVersion, @"C:\Users\alex\AppData\Local\JetBrains\IntelliJIdea2024.1", 1_310 * MB,
            "Settings, caches and logs of IntelliJ IDEA 2024.1.", "IntelliJ IDEA 2025.2 is installed and has its own folders.",
            "Nothing you use: 2025.2 imported these settings when it first started.",
            [Core.Cleaning.Check.Passed("Newer version found: IntelliJIdea2025.2"), Core.Cleaning.Check.Passed("Not in use by any running program.")],
            [new CleanAction(CleanActionKind.Trash)], undo: "Restore it from History while it's in the Recycle Bin."),
        Make("android-images:android-30", "Android 11 system image (x86_64)", Category.Android, Risk.OldVersion, @"C:\Users\alex\AppData\Local\Android\Sdk\system-images\android-30", 6_120 * MB,
            "An emulator image for Android 11.", "No emulator (AVD) uses it.", "Android Studio can download it again from the SDK Manager.",
            [Core.Cleaning.Check.Passed("Checked 2 AVDs in C:\\Users\\alex\\.android\\avd: none uses android-30.")],
            [new CleanAction(CleanActionKind.Trash)]),
        Make("claude-code-old-versions:claude", "Old Claude Code versions", Category.Toolchains, Risk.OldVersion, @"C:\Users\alex\.local\share\claude\versions\2.0.14", 1_062 * MB,
            "Earlier builds of Claude Code. It downloads each update next to the old ones and switches to it.",
            "1 GB for versions 2.0.14, 2.0.19 and 2.0.22. 2.0.31 and 2.0.28 stay.",
            "Nothing changes. The claude command keeps using 2.0.31.",
            [Core.Cleaning.Check.Passed("claude uses 2.0.31 (the command is the same file), which stays"), Core.Cleaning.Check.Passed("2.0.28 also stays as a spare")],
            [new CleanAction(CleanActionKind.Trash)], wontLose: "Your settings, sessions, memory or logins in your .claude folder.", undo: "Restore them from the Recycle Bin (History).") with
        {
            Subtitle = "Versions 2.0.14, 2.0.19 and 2.0.22",

            // One folder per old version, as the versionedSiblings rule finds them (P16: the inspector said "1 location").
            Paths = [@"C:\Users\alex\.local\share\claude\versions\2.0.14", @"C:\Users\alex\.local\share\claude\versions\2.0.19", @"C:\Users\alex\.local\share\claude\versions\2.0.22"],
            PathSizes = [352 * MB, 354 * MB, 356 * MB],
        },
        Make("android-emulators:Pixel_6_API_31", "Android emulator Pixel 6 API 31", Category.Android, Risk.HoldsData, @"C:\Users\alex\.android\avd\Pixel_6_API_31.avd", 7_340 * MB,
            "The Android emulator Pixel 6 API 31: its disk, installed apps, settings and saved snapshots.",
            "7.2 GB, last used 5 months ago.",
            "It disappears from Android Studio's Device Manager, with the apps and data inside it. You can create a new one in a minute.",
            [Core.Cleaning.Check.Passed("Not started for 158 days (the newest file in it is from 2026-05-28)"), Core.Cleaning.Check.Passed("It isn't running (no lock files in its folder)"), Core.Cleaning.Check.Passed("Its system image (API 31) stays installed")],
            [new CleanAction(CleanActionKind.Trash)], wontLose: "Your projects or the Android system image. Other emulators keep working.", undo: "Restore it from the Recycle Bin (History). It shows up again in Device Manager.",
            blockers: []) with
        {
            Subtitle = "Last used 5 months ago",
        },
        Make("leftover:postman", "Postman", Category.Leftovers, Risk.Leftover, @"C:\Users\alex\AppData\Roaming\Postman", 412 * MB,
            "Data Postman kept in AppData.", "Postman isn't installed any more.", "Its local collections and settings are gone (synced ones stay in your account).",
            [Core.Cleaning.Check.Passed("Not in the Uninstall registry keys (4 views, 428 apps listed)"), Core.Cleaning.Check.Passed("Not a Store package (48 listed)"), Core.Cleaning.Check.Passed("No Start menu shortcut, App Paths entry or running process")],
            [new CleanAction(CleanActionKind.Trash)], confidence: SizeConfidence.AccessDenied),
        Make("stale:old-web", "node_modules in old-web", Category.Projects, Risk.Rebuilds, @"D:\src\old-web\node_modules", 1_034 * MB,
            "Packages installed for old-web.", "Nobody has committed to or changed old-web for 4 months.", "npm install brings them back when you work on it again.",
            [Core.Cleaning.Check.Passed("Last commit 3 July 2026; newest file 3 July 2026."), Core.Cleaning.Check.Passed("package.json next to it.")],
            [new CleanAction(CleanActionKind.Delete)]),
        Make("wsl-vhdx:Ubuntu", "WSL disk for Ubuntu", Category.Wsl, Risk.HoldsData, @"C:\Users\alex\AppData\Local\Packages\CanonicalGroupLimited.Ubuntu\LocalState\ext4.vhdx", 38 * GB,
            "The virtual disk holding your Ubuntu files.", "It's 38 GB on disk but Linux uses about 21 GB: the disk grows and never shrinks.",
            "Compacting keeps every file and returns the unused space.",
            [Core.Cleaning.Check.Passed("wsl --shutdown is needed first; nothing runs until you do it.")],
            [new CleanAction(CleanActionKind.Manual, "Show the compact commands", ["powershell", "-NoProfile", "-Command", "wsl --shutdown; Optimize-VHD -Path \"$env:LOCALAPPDATA\\Packages\\CanonicalGroupLimited.Ubuntu\\LocalState\\ext4.vhdx\" -Mode Full"], "Run in an administrator PowerShell; Windows asks first (UAC).")],
            measurement: SizeMeasurement.Reported),
        Make("windows-update-cleanup", "Windows Update cleanup", Category.Windows, Risk.NeedsAdmin, @"C:\Windows\WinSxS", 0,
            "Old component versions Windows keeps after updates.", "Windows can remove superseded components itself.", "You can't uninstall the updates that are already installed.",
            [Core.Cleaning.Check.Passed("Outside your user folder: DevSweep never changes it.")],
            [new CleanAction(CleanActionKind.Manual, "Show the command", ["dism", "/Online", "/Cleanup-Image", "/StartComponentCleanup"], "Run in an administrator terminal; Windows asks first (UAC).")],
            measurement: SizeMeasurement.Reported),
        WithParts("vscode-workspaces-missing:missing", "VS Code data for deleted projects", Risk.Leftover, @"C:\Users\alex\AppData\Roaming\Code\User\workspaceStorage",
            [
                ("8f2c41d07a", "payments-api", @"D:\src\payments-api · no longer on this PC · last opened 3 months ago", 412 * MB),
                ("b71e09c3d2", "old-web-prototype", @"D:\src\old-web-prototype · no longer on this PC · last opened 7 months ago", 186 * MB),
                ("e04a6f19bb", "Untitled workspace", @"C:\Users\alex\AppData\Roaming\Code\Workspaces\1729501234\workspace.json · no longer on this PC · last opened 5 months ago", 38 * MB),
            ],
            selected: true,
            "What VS Code kept for projects whose folder is no longer on this PC: each one's search index, extension data and AI chat history.",
            "636 MB kept for projects that were deleted or moved.",
            "Nothing changes for projects you still have. If you open one of these projects again from a new location, VS Code starts it fresh.",
            [Core.Cleaning.Check.Passed("Each project's folder is gone from this PC"), Core.Cleaning.Check.Passed("Only VS Code's data about these projects is removed"), Core.Cleaning.Check.Passed("Each project can be left out in Review"), Core.Cleaning.Check.Passed("1 workspace that isn't a folder on this PC (SSH, containers, WSL) left alone")]),
        WithParts("cursor-workspaces-idle:idle", "Cursor data for projects not opened lately", Risk.HoldsData, @"C:\Users\alex\AppData\Roaming\Cursor\User\workspaceStorage",
            [
                ("3d9e2b7f10", "mobile-app", @"D:\src\mobile-app · last opened 4 months ago", 1_240 * MB),
                ("c58a1e44f6", "team", @"D:\src\team.code-workspace · last opened 6 months ago", 310 * MB),
            ],
            selected: false,
            "What Cursor keeps for projects you haven't opened in 90 days: each one's search index, extension data and AI chat history.",
            "1.5 GB kept for projects you still have. None is selected until you tick it in Review.",
            "The project itself isn't touched. Next time you open it, Cursor indexes it again, and its earlier AI chats are gone.",
            [Core.Cleaning.Check.Passed("Each project still exists; only Cursor's data about it is removed"), Core.Cleaning.Check.Warning("This includes Cursor's AI chat history for these projects"), Core.Cleaning.Check.Passed("Nothing is selected until you tick it in Review"), Core.Cleaning.Check.Passed("Each project can be left out in Review")]),
        AgentParts("claude-code-history-missing:missing", "Claude Code chat history for deleted projects", Risk.Leftover,
            [
                ("payments-api", @"D:\src\payments-api · no longer on this PC · 14 sessions · last used 2 months ago", 486 * MB,
                    Sessions(@"C:\Users\alex\.claude\projects\D--src-payments-api", "1f0c", 14).ToList()),
                ("old-web-prototype", @"D:\src\old-web-prototype · no longer on this PC · 3 sessions · last used 5 months ago", 92 * MB,
                    Sessions(@"C:\Users\alex\.claude\projects\D--src-old-web-prototype", "7b2e", 3).ToList()),
            ],
            selected: true,
            "Claude Code's saved sessions for projects whose folder is no longer on this PC: the messages, tool output and files it read.",
            "578 MB kept for projects that were deleted or moved.",
            "You can't resume these sessions any more. If you only moved a project, leave it unticked in Review.",
            "Claude Code's memory for these projects, your settings, or sessions for projects that still exist.",
            [Core.Cleaning.Check.Passed("Each project's folder is gone from this PC"), Core.Cleaning.Check.Passed("Only saved sessions are removed; Claude Code's memory and settings are never touched"), Core.Cleaning.Check.Passed("Each project can be left out in Review"), Core.Cleaning.Check.Passed("1 project used in the last day left alone")]),
        AgentParts("antigravity-conversations-idle:idle", "Antigravity conversations for projects not used lately", Risk.HoldsData,
            [
                ("mobile-app", @"D:\src\mobile-app · 9 conversations · last used 4 months ago", 734 * MB,
                    Conversations("2c41", 9).ToList()),
                ("design-system", @"D:\src\design-system · 2 conversations · last used 7 months ago", 118 * MB,
                    Conversations("9e07", 2).ToList()),
            ],
            selected: false,
            "Antigravity's agent conversations for projects you haven't worked on in 90 days: each conversation's transcript, plans and notes.",
            "852 MB kept for projects you still have. None is selected until you tick it in Review.",
            "The project itself isn't touched, and it stays in Antigravity. Its earlier conversations are gone.",
            "The project's files, your settings or extensions.",
            [Core.Cleaning.Check.Passed("Each project still exists and stays in Antigravity; only its earlier conversations are removed"), Core.Cleaning.Check.Warning("Removed conversations can't be opened again"), Core.Cleaning.Check.Passed("Nothing is selected until you tick it in Review"), Core.Cleaning.Check.Passed("Each project can be left out in Review"), Core.Cleaning.Check.Passed("2 conversations on remote machines or with no folder were left alone")]),
        Make(@"agent-worktrees:D:\src\web-shop\.claude\worktrees\brave-curie", "Agent worktree brave-curie", Category.Projects, Risk.Leftover, @"D:\src\web-shop\.claude\worktrees\brave-curie", 1_460 * MB,
            "A second copy of web-shop that Claude Code made to work in, called brave-curie.",
            "1.4 GB, last changed 3 weeks ago. Agents don't always remove these when they finish.",
            "web-shop itself and its branches aren't touched. Run git worktree prune in it if git still lists this copy.",
            [Core.Cleaning.Check.Passed("No uncommitted or untracked files in it"), Core.Cleaning.Check.Passed("Its latest commit is on a remote"), Core.Cleaning.Check.Passed("Git hasn't locked it"), Core.Cleaning.Check.Passed("Last changed 3 weeks ago"), Core.Cleaning.Check.Passed("Checked with git again right before it's removed"), Core.Cleaning.Check.Warning("It has files git ignores, such as installed packages or a .env. They go to the Recycle Bin with it")],
            [new CleanAction(CleanActionKind.Trash)],
            wontLose: "Uncommitted work or unpushed commits: a worktree with either is never listed, and DevSweep checks again right before removing it.",
            undo: "Restore it from History while it's still in the Recycle Bin.") with { Subtitle = "web-shop · last changed 3 weeks ago" },
        Make("claude-desktop-vm", "Claude app's virtual machine", Category.IdeVersions, Risk.HoldsData, @"C:\Users\alex\AppData\Roaming\Claude\vm_bundles", 9_830 * MB,
            "The virtual machine the Claude app runs some of its work in.",
            "9.6 GB. It's often one of the largest folders an app keeps.",
            "DevSweep doesn't delete it: the Claude app manages it and may keep work inside it.",
            [Core.Cleaning.Check.Passed("Claude is installed"), Core.Cleaning.Check.Warning("DevSweep will not remove this itself: it is part of the virtual machine the Claude app runs code in, so DevSweep never removes it.")],
            [new CleanAction(CleanActionKind.Manual, "Show in File Explorer", ["explorer.exe", @"C:\Users\alex\AppData\Roaming\Claude\vm_bundles"], "DevSweep doesn't remove this. It's shown so you know where the space went.")],
            better: "If you no longer use the Claude app, uninstall it and this folder can go with it."),
    ];

    public static ScanReport Report { get; } = new()
    {
        Date = Now,
        TotalSeconds = 14.2,
        MeasuringSeconds = 6.1,
        CheckTimeoutSeconds = 90,
        MeasureTimeoutSeconds = 60,
        Mode = SizeMode.Overview,
        TotalBytes = Findings.Sum(f => f.Size) - (1_900 * MB),
        SharedBetweenFindingsBytes = 1_900 * MB,
        Unmeasured = 1,
        AccessDenied = [@"C:\Users\alex\AppData\Roaming\Postman\Partitions\locked"],
        Checks =
        [
            CheckRow("npm-cache", "npm cache", "packageCaches", "paths", 0.02, 1.4, 1),
            CheckRow("gradle-caches", "Gradle caches", "packageCaches", "paths", 0.01, 3.2, 1),
            CheckRow("pnpm-store", "pnpm store", "packageCaches", "paths", 0.01, 0.9, 1),
            CheckRow("pip-cache", "pip cache", "packageCaches", "paths", 0.01, 0, 0),
            CheckRow("chrome-cache", "Browser caches", "browsers", "browserCaches", 0.30, 0.4, 1),
            CheckRow("jetbrains-old", "Old JetBrains versions", "ideVersions", "versionedSiblings", 0.05, 0.6, 1),
            CheckRow("android-images", "Unused Android system images", "android", "androidSystemImages", 0.12, 0.5, 1),
            CheckRow("leftover", "Leftovers of removed apps", "leftovers", "orphanedAppData", 1.80, 0.3, 1) with { PartialSizes = 1, AccessDenied = [@"C:\Users\alex\AppData\Roaming\Postman\Partitions\locked"] },
            CheckRow("stale", "Idle project dependencies", "projects", "staleProjectArtifacts", 2.40, 0.8, 1),
            CheckRow("wsl-vhdx", "WSL and Docker disks", "wsl", "vhdxDisks", 0.20, 0, 1),
            CheckRow("docker", "Docker build cache", "docker", "docker", 90, 0, 0) with { Outcome = CheckOutcome.TimedOut },
            CheckRow("windows-update-cleanup", "Windows Update cleanup", "windows", "paths", 0.01, 0, 1),
        ],
    };

    public static ScanChanges Changes { get; } = new(Now.AddDays(-7),
        [new ScanChange("gradle-caches", "Gradle caches", 1_240 * MB), new ScanChange("npm-cache", "npm cache", 610 * MB)],
        [new ScanChange("android-images:android-30", "Android 11 system image (x86_64)", 6_120 * MB)]);

    public static IReadOnlyList<HistoryEntry> History { get; } =
    [
        new HistoryEntry
        {
            Id = new Guid("8f2e0c1a-0000-4000-8000-000000000001"),
            Date = Now.AddHours(-2),
            Title = "Yarn cache",
            ActionKind = CleanActionKind.Delete,
            ActionLabel = "Delete",
            Size = 1_820 * MB,
            Items = [new MovedItem { Original = @"C:\Users\alex\AppData\Local\Yarn\Cache", Destination = ItemDestination.Deleted, Bytes = 1_820 * MB }],
            Reconciliation = new FreedSpace { Volume = @"C:\", ShownBytes = 1_820 * MB, ExpectedFreedBytes = 1_820 * MB, FreeBefore = 80 * GB, FreeAfter = (80 * GB) + (1_819 * MB) },
        },
        new HistoryEntry
        {
            Id = new Guid("8f2e0c1a-0000-4000-8000-000000000002"),
            Date = Now.AddHours(-2).AddMinutes(1),
            Title = "PyCharm 2023.3 settings and caches",
            ActionKind = CleanActionKind.Trash,
            ActionLabel = "Move to Recycle Bin",
            Size = 940 * MB,
            Items = [new MovedItem { Original = @"C:\Users\alex\AppData\Local\JetBrains\PyCharm2023.3", Destination = ItemDestination.RecycleBin, Location = @"C:\$Recycle.Bin\S-1-5-21\$RX29OH", Bytes = 940 * MB }],
        },
        new HistoryEntry
        {
            Id = new Guid("8f2e0c1a-0000-4000-8000-000000000003"),
            Date = Now.AddDays(-1),
            Title = "Old installers in Downloads",
            ActionKind = CleanActionKind.Trash,
            ActionLabel = "Move to Recycle Bin",
            Size = 14 * GB,
            Items = [new MovedItem { Original = @"C:\Users\alex\Downloads\Win11_25H2.iso", Destination = ItemDestination.Quarantine, Location = @"C:\Users\alex\AppData\Local\DevSweep\Quarantine\q1\Win11_25H2.iso", QuarantineId = "q1", Bytes = 14 * GB, Note = "Bigger than the Recycle Bin's limit (9.5 GB), so Windows would delete it for good." }],
        },
        new HistoryEntry
        {
            Id = new Guid("8f2e0c1a-0000-4000-8000-000000000004"),
            Date = Now.AddDays(-3),
            Title = "Docker build cache",
            ActionKind = CleanActionKind.Command,
            ActionLabel = "Run docker",
            Size = 3_100 * MB,
            Command = ["docker", "builder", "prune", "--force"],
        },
        new HistoryEntry
        {
            Id = new Guid("8f2e0c1a-0000-4000-8000-000000000005"),
            Date = Now.AddDays(-3).AddMinutes(4),
            Title = "Slack",
            ActionKind = CleanActionKind.Trash,
            ActionLabel = "Move to Recycle Bin",
            Size = 260 * MB,
            Items = [new MovedItem { Original = @"C:\Users\alex\AppData\Roaming\Slack", Destination = ItemDestination.RecycleBin, Bytes = 260 * MB }],
            RestoredAt = Now.AddDays(-2),
        },
    ];

    /// <summary>History ids whose items are still restorable in the sample.</summary>
    public static IReadOnlySet<Guid> Restorable { get; } = new HashSet<Guid> { History[1].Id, History[2].Id };

    public static IReadOnlyList<QuarantineEntry> Quarantine { get; } =
    [
        new QuarantineEntry
        {
            Id = "q1",
            OriginalPath = @"C:\Users\alex\Downloads\Win11_25H2.iso",
            StoredPath = @"C:\Users\alex\AppData\Local\DevSweep\Quarantine\q1\Win11_25H2.iso",
            Bytes = 14 * GB,
            LogicalBytes = 14 * GB,
            QuarantinedAt = Now.AddDays(-1),
            Reason = "Bigger than the Recycle Bin's limit.",
        },
    ];

    public static IReadOnlyList<Services.VolumeSpace> Volumes { get; } =
    [
        new(@"C:\", "Windows", 81 * GB, 476 * GB, true),
        new(@"D:\", "Dev Drive", 212 * GB, 500 * GB, false),
    ];

    public static HealthReport Health { get; } = new(
        new VersionsResult
        {
            Date = Now,
            Runtimes =
            [
                new RuntimeReport
                {
                    Id = "node",
                    Name = "Node.js",
                    Recommended = "22.21.1",
                    Installs =
                    [
                        Install("22.21.0", "22", @"C:\Users\alex\AppData\Local\nvm\v22.21.0", InstallSource.Nvm, true, SupportStatus.Supported, "22.21.1", lts: true),
                        Install("18.20.4", "18", @"C:\Users\alex\AppData\Local\nvm\v18.20.4", InstallSource.Nvm, false, SupportStatus.EndOfLife, "18.20.8"),
                    ],
                    Issues = [new RuntimeIssue(IssueLevel.Warning, "18.20.4 reached end of life on 30 April 2025; old-web still asks for 18.")],
                    Steps =
                    [
                        new RuntimeStep { Id = "node:remove:1", Kind = StepKind.Remove, Title = "Remove Node.js 18.20.4", Detail = "nvm-windows installed it; nvm removes it.", Commands = ["nvm uninstall 18.20.4"] },
                        new RuntimeStep { Id = "node:upgrade:1", Kind = StepKind.Upgrade, Title = "Update 22.21.0 to 22.21.1", Detail = "A newer patch of the same line.", Commands = ["nvm install 22.21.1", "nvm use 22.21.1"] },
                    ],
                    Resolution = new CommandResolution { Command = "node", Runs = @"C:\nvm4w\nodejs\node.exe", Via = "nvm-windows link" },
                },
                new RuntimeReport
                {
                    Id = "python",
                    Name = "Python",
                    Installs =
                    [
                        Install("3.12.7", "3.12", @"C:\Users\alex\AppData\Local\Programs\Python\Python312", InstallSource.PythonOrg, true, SupportStatus.Supported, "3.12.7"),
                        Install("3.13.1", "3.13", @"C:\Users\alex\scoop\apps\python\3.13.1", InstallSource.Scoop, false, SupportStatus.Supported, "3.13.1"),
                        Install("3.8.10", "3.8", @"C:\Users\alex\AppData\Local\Programs\Python\Python38", InstallSource.PythonOrg, false, SupportStatus.EndOfLife, "3.8.20"),
                    ],
                    Issues =
                    [
                        new RuntimeIssue(IssueLevel.Warning, "Python 3.8.10 reached end of life on 7 October 2024; ml-notebooks asks for 3.13."),
                        new RuntimeIssue(IssueLevel.Warning, "Python 3.13.1 (Scoop) is installed but a new terminal runs 3.12.7 (python.org) first: the Scoop shim comes later on your PATH."),
                        new RuntimeIssue(IssueLevel.Info, "The Store's python.exe alias is not an install; a new terminal runs Python 3.12.7."),
                    ],
                    Resolution = new CommandResolution { Command = "python", Runs = @"C:\Users\alex\AppData\Local\Programs\Python\Python312\python.exe", Via = "PATH" },
                    NotInstalls = [@"C:\Users\alex\AppData\Local\Microsoft\WindowsApps\python.exe (opens the Microsoft Store)"],
                    Steps = [new RuntimeStep { Id = "python:remove:1", Kind = StepKind.Remove, Title = "Remove Python 3.8.10", Detail = "Installed from python.org for this user; removed with its own uninstaller.", Commands = ["winget uninstall --id Python.Python.3.8"] },
                        new RuntimeStep { Id = "python:default:1", Kind = StepKind.SwitchDefault, Title = "Make Python 3.13.1 the one a new terminal runs", Detail = "Puts the Scoop shims folder before python.org's in your user PATH. Open a new terminal afterwards.", Commands = ["scoop reset python", "[Environment]::SetEnvironmentVariable('Path', 'C:\\Users\\alex\\scoop\\shims;' + [Environment]::GetEnvironmentVariable('Path', 'User'), 'User')"] }],
                },
                new RuntimeReport
                {
                    Id = "dotnet",
                    Name = ".NET SDK",
                    Installs =
                    [
                        Install("10.0.100", "10.0", @"C:\Program Files\dotnet\sdk\10.0.100", InstallSource.DotnetInstaller, true, SupportStatus.Supported, "10.0.100", lts: true),
                        Install("9.0.306", "9.0", @"C:\Program Files\dotnet\sdk\9.0.306", InstallSource.DotnetInstaller, false, SupportStatus.EndingSoon, "9.0.306"),
                    ],
                    Issues = [new RuntimeIssue(IssueLevel.Info, ".NET 9 support ends on 10 November 2026.")],
                },
                new RuntimeReport
                {
                    Id = "postgresql",
                    Name = "PostgreSQL",
                    Installs = [PostgresSample()],
                    Recommended = "PostgreSQL 18, supported until 14 November 2030",
                    Issues =
                    [
                        new RuntimeIssue(IssueLevel.Warning, "PostgreSQL 14.13 (PostgreSQL installer): support ends 12 November 2026 (in 10 days). It's the one a new terminal runs."),
                        new RuntimeIssue(IssueLevel.Info, "Newer patch releases (security and bug fixes, same release line): 14.13 to 14.19 (PostgreSQL installer)."),
                    ],
                    Steps =
                    [
                        PostgresUpgrade.Plan("postgresql:guided:1", PostgresSample(), "18", null, [PostgresSample()]),
                        new RuntimeStep { Id = "postgresql:upgrade:2", Kind = StepKind.Upgrade, Title = "Update 14.13 to 14.19", Detail = "A newer patch of the same line. Stop the server first; your data stays where it is.", Commands = ["winget upgrade --id PostgreSQL.PostgreSQL.14 --exact"], NeedsAdmin = true },
                    ],
                },
                new RuntimeReport
                {
                    Id = "java",
                    Name = "Java",
                    Installs =
                    [
                        Install("21.0.5", "21", @"C:\Program Files\Eclipse Adoptium\jdk-21.0.5.11-hotspot", InstallSource.JdkInstaller, true, SupportStatus.Supported, "21.0.9", lts: true),
                        Install("17.0.13", "17", @"C:\Users\alex\.jdks\corretto-17.0.13", InstallSource.IdeDownloaded, false, SupportStatus.Supported, "17.0.17", lts: true),
                        Install("17.0.12", "17", @"C:\Program Files\Android\Android Studio\jbr", InstallSource.IdeBundled, false, SupportStatus.Supported, "17.0.17"),
                    ],
                    Issues = [new RuntimeIssue(IssueLevel.Info, "Newer patch releases: 21.0.5 to 21.0.9, 17.0.13 to 17.0.17.")],
                },
                new RuntimeReport
                {
                    Id = "go",
                    Name = "Go",
                    Installs = [Install("1.23.3", "1.23", @"C:\Program Files\Go", InstallSource.GoOrg, true, SupportStatus.Supported, "1.23.12")],
                },
            ],
            Windows = new RuntimeReport
            {
                Id = "windows",
                Name = "Windows 11",
                Installs = [Install("24H2 (26100.2605)", "24H2", @"C:\Windows", InstallSource.Unknown, true, SupportStatus.Supported, "24H2")],
            },
            Projects =
            [
                new ProjectRequirement { Project = "web-shop", Path = @"D:\src\web-shop", Tool = "node", ToolName = "Node.js", Spec = "22", File = ".nvmrc", Message = "22.21.0 is installed." },
                new ProjectRequirement { Project = "old-web", Path = @"D:\src\old-web", Tool = "node", ToolName = "Node.js", Spec = ">=18 <19", File = "package.json", Status = RequirementStatus.EndOfLife, Message = "Asks for Node.js 18, which is past end of life." },
                new ProjectRequirement { Project = "ml-notebooks", Path = @"D:\src\ml-notebooks", Tool = "python", ToolName = "Python", Spec = "3.13", File = ".python-version", Status = RequirementStatus.NotInstalled, Message = "Python 3.13 isn't installed.", Fix = ["winget install --id Python.Python.3.13"] },
            ],
        },
        new SecurityResult
        {
            Date = Now,
            Looked = [@"C:\Users\alex\Downloads", @"C:\Users\alex\Desktop", @"C:\Users\alex\Documents", @"D:\src"],
            Protections = PcProtections.Evaluate(Readings(), Now),
            Findings =
            [
                Secret(SecurityKind.CloudAccessKeys, SecurityLevel.Critical, "AWS access keys", @"C:\Users\alex\Downloads\credentials (1).csv", "Plain text", "Anyone with this file can use your AWS account.", "Store the key in a password manager or the AWS CLI's credentials file, then delete this file.")
                    with { Checks = [Check.Warning("The file holds an access key id and a secret key in plain text"), Check.Passed("Not in a git repository")] },
                Secret(SecurityKind.EnvFile, SecurityLevel.Warning, ".env file", @"D:\src\web-shop\.env", "Not ignored", "It isn't in .gitignore, so one git add . away from being committed.", "Add .env to .gitignore.")
                    with
                {
                    Checks = [Check.Warning("Not in .gitignore"), Check.Passed("Not tracked by git yet")],
                    Fix = [@"cd 'D:\src\web-shop'", "Add-Content -LiteralPath .gitignore -Value '.env'", "git check-ignore -v -- '.env'"],
                },
                Secret(SecurityKind.RecoveryCodes, SecurityLevel.Warning, "GitHub recovery codes", @"C:\Users\alex\Documents\github-recovery-codes.txt", "Plain text", "Recovery codes let anyone past your two-factor sign-in.", "Keep them in a password manager, then delete this file."),
                Secret(SecurityKind.PrivateKey, SecurityLevel.Ok, "SSH private key", @"C:\Users\alex\Documents\keys\deploy_ed25519", "Passphrase protected", "Protected by a passphrase.", "Nothing to do; consider moving it to .ssh.")
                    with { Checks = [Check.Passed("Protected by a passphrase"), Check.Passed("Not in a project folder")] },
                Secret(SecurityKind.EnvFile, SecurityLevel.Critical, ".env.production with 4 keys is committed in old-web", @"D:\src\old-web\.env.production", "Committed to git", "git tracks this file, so every clone of the repository has your secrets, and so does its history.", "Stop tracking it and add it to .gitignore. If it was ever pushed, change the keys it holds.")
                    with
                {
                    Checks = [Check.Warning("Tracked by git (committed)"), Check.Passed("Values are never read into DevSweep's memory beyond the key names")],
                    Fix = [@"cd 'D:\src\old-web'", "git rm --cached -- '.env.production'", "Add-Content -LiteralPath .gitignore -Value '.env.production'", "git commit -m 'Stop tracking .env.production'"],
                },
                Secret(SecurityKind.PasswordExport, SecurityLevel.Warning, "Password manager export", @"C:\Users\alex\OneDrive\Documents\passwords-export.csv", "Plain text", "A password export lists every login in readable text, and OneDrive keeps a copy online.", "Import it where you need it, then delete it from OneDrive too."),
                Secret(SecurityKind.EnvFile, SecurityLevel.Ok, ".env with 2 keys in inventory-api", @"D:\src\inventory-api\.env", "Kept out of git", "git ignores it, so it stays on this PC.", "Nothing to do.")
                    with { Checks = [Check.Passed("Listed in .gitignore"), Check.Passed("Not tracked by git")] },
            ],
        },
        new PortsResult
        {
            Date = Now,
            OthersHidden = 31,
            Ports =
            [
                Port(5173, 4120, "node", "Vite dev server in web-shop", @"D:\src\web-shop", Exposure.AllInterfaces, true, "Allowed through Windows Firewall on Private networks")
                    with { CommandLine = @"node D:\src\web-shop\node_modules\vite\bin\vite.js --host", Started = Now.AddMinutes(-47), ProgramPath = @"C:\Users\alex\AppData\Local\nvm\v22.21.0\node.exe" },
                Port(3000, 5532, "node", "Next.js dev server in storefront", @"D:\src\storefront", Exposure.Loopback, true, "Only this PC")
                    with { CommandLine = @"node D:\src\storefront\node_modules\next\dist\bin\next dev", Started = Now.AddHours(-3) },
                Port(5432, 3184, "postgres", "PostgreSQL", null, Exposure.Loopback, true, "Only this PC")
                    with { CommandLine = @"""C:\Program Files\PostgreSQL\14\bin\postgres.exe"" -D ""C:\Program Files\PostgreSQL\14\data""", Started = Now.AddDays(-2), FolderSource = FolderSource.Unknown },
                Port(8080, 9932, "java", "Spring Boot in inventory-api", @"D:\src\inventory-api", Exposure.Loopback, true, "Only this PC")
                    with { CommandLine = "java -jar build\\libs\\inventory-api.jar", Started = Now.AddMinutes(-12) },
                Port(6379, 6120, "redis-server", "Redis", null, Exposure.Loopback, true, "Only this PC"),
                Port(5040, 7012, "svchost", "Windows service host", null, Exposure.AllInterfaces, false, "Blocked by Windows Firewall") with { OwnedByYou = false },
                Port(49664, 880, "lsass", "Windows security (LSASS)", null, Exposure.AllInterfaces, false, "Blocked by Windows Firewall") with { OwnedByYou = false },
                Port(5357, 4, "System", "Windows (System)", null, Exposure.AllInterfaces, false, "Blocked by Windows Firewall") with { OwnedByYou = false },
            ],
        });

    public static PackagesResult Packages { get; } = new()
    {
        Date = Now,
        Managers =
        [
            new PackageManagerReport
            {
                Manager = PackageManager.Winget,
                Location = @"C:\Users\alex\AppData\Local\Microsoft\WindowsApps\winget.exe",
                Outdated =
                [
                    new OutdatedPackage("Git", "Git.Git", "2.46.0", "2.47.1"),
                    new OutdatedPackage("Visual Studio Code", "Microsoft.VisualStudioCode", "1.94.2", "1.95.3"),
                    new OutdatedPackage("PowerToys", "Microsoft.PowerToys", "0.85.1", "0.86.0"),
                    new OutdatedPackage("7-Zip", "7zip.7zip", "23.01", "24.08"),
                ],
                Steps = [new RuntimeStep { Id = "winget:upgrade-all", Kind = StepKind.Upgrade, Title = "Upgrade 4 packages with winget", Detail = "winget upgrades each one with its own installer; some may ask Windows for permission.", Commands = ["winget upgrade --all --disable-interactivity"] }],
                Caches = [new PackageCache(@"C:\Users\alex\AppData\Local\Temp\WinGet", "winget downloads", 612 * MB, true)],
                Note = "winget checks its sources online each time.",
            },
            new PackageManagerReport
            {
                Manager = PackageManager.Scoop,
                Location = @"C:\Users\alex\scoop",
                InstalledCount = 23,
                Outdated = [new OutdatedPackage("ripgrep", "ripgrep", "14.0.3", "14.1.1"), new OutdatedPackage("pinned-tool", "pinned-tool", "1.0.0", "2.0.0", Pinned: true)],
                Deprecated = [new DeprecatedPackage("oldtool", "0.9.0", "It is no longer in the extras bucket, so it won't get updates.")],
                Orphans = [new OrphanFolder(@"C:\Users\alex\scoop\apps\ghost", "An empty app folder: no version is installed in it.")],
                Caches = [new PackageCache(@"C:\Users\alex\scoop\cache", "Scoop downloads", 1_480 * MB, true)],
                Steps =
                [
                    new RuntimeStep { Id = "scoop:upgrade-all", Kind = StepKind.Upgrade, Title = "Update 1 package with Scoop", Detail = "Refreshes the buckets, then updates every app that isn't held back.", Commands = ["scoop update", "scoop update *"] },
                    new RuntimeStep { Id = "scoop:removed", Kind = StepKind.Remove, Title = "Remove 1 package Scoop no longer offers", Detail = "Only if you don't use them any more. Their data stays where the app keeps it.", Commands = ["scoop uninstall 'oldtool'"] },
                    new RuntimeStep { Id = "scoop:cache", Kind = StepKind.Remove, Title = "Clear Scoop's download cache", Detail = "Scoop downloads the installers again if it needs them.", Commands = ["scoop cache rm *"] },
                ],
                Note = "Read from Scoop's own files (no program was run). Versions are as fresh as your last scoop update.",
            },
            new PackageManagerReport
            {
                Manager = PackageManager.Chocolatey,
                Location = @"C:\ProgramData\chocolatey",
                InstalledCount = 6,
                Outdated = [new OutdatedPackage("nodejs-lts", "nodejs-lts", "20.11.0", "22.11.0")],
                Steps = [new RuntimeStep { Id = "choco:upgrade-all", Kind = StepKind.Upgrade, Title = "Upgrade 1 package with Chocolatey", Detail = "Chocolatey changes programs for every user, so this needs an administrator window.", Commands = ["choco upgrade all -y"], NeedsAdmin = true }],
            },
        ],
        Duplicates = [new DuplicateInstall("node", "Node.js", "22", ["nvm-windows", "Chocolatey"])],
    };

    /// <summary>The Projects sample: every state the page shows (a safe repo, unpushed commits, no remote, GitHub only, OneDrive, LFS, WSL, another host).</summary>
    public static ProjectsSnapshot Projects { get; } = ProjectsWith(GitHubStatus.SignedIn);

    /// <summary>
    /// A refresh half way (P10): the clones are found, the first three are checked, the others still show a small ring, and two sizes are
    /// still being measured.
    /// </summary>
    public static ProjectsSnapshot ProjectsPending { get; } = Projects with
    {
        Projects = [.. Projects.Projects.Select((p, i) => p.OnDisk && !p.IsWsl && i >= 3
            ? p with { Safety = null, SafetyPending = true, SizePending = i % 3 == 0, LocalSize = i % 3 == 0 ? 0 : p.LocalSize }
            : p)],
        Timings = new ProjectsScanTimings { FirstRows = TimeSpan.FromMilliseconds(180), Repos = Projects.Projects.Count(p => p.OnDisk) },
    };

    /// <summary>The same machine with GitHub not set up (the GitHub CLI missing, or no account signed in): every local clone is still listed.</summary>
    public static ProjectsSnapshot ProjectsWith(GitHubStatus status)
    {
        bool signedIn = status == GitHubStatus.SignedIn;
        List<Project> projects =
        [
            Repo("alex/web-shop", "alex", @"D:\src\web-shop", 1_420 * MB, Now.AddHours(-3), Safe(Now.AddHours(-5)) with { State = SafetyState.NotSafe, UnpushedCommits = 3, ChangedFiles = 2, ChangedSample = ["src/cart.ts", "package.json"], UnpushedByRef = [new RefUnpushed("main", 3, "origin/main")], OtherWorktrees = [@"D:\src\web-shop\.claude\worktrees\brave-curie", @"D:\src\web-shop-checkout"] }, "Storefront for the shop: cart, checkout, orders.", true, CloneStrategy.Blobless),
            Repo("alex/inventory-api", "alex", @"D:\src\inventory-api", 380 * MB, Now.AddDays(-2), Safe(Now.AddDays(-2)), "REST API for stock levels.", true, CloneStrategy.Blobless),
            Repo("acme/payments", "alex-acme", @"D:\work\payments", 2_210 * MB, Now.AddDays(-41), Safe(Now.AddDays(-40)), "Payment service.", true, CloneStrategy.Full),
            Repo("acme/design-system", "alex-acme", @"D:\work\design-system", 940 * MB, Now.AddDays(-95), Safe(Now.AddDays(-96)) with { State = SafetyState.NotSafe, ChangedFiles = 3, ChangedSample = ["src/Button.tsx", "src/Card.tsx", "tokens.json"], Stashes = 1, UntrackedFiles = 2, UntrackedSample = ["notes.md", "scratch.fig"] }, "Components and tokens.", true, CloneStrategy.Blobless),
            Repo("alex/old-web", "alex", @"D:\src\old-web", 1_160 * MB, Now.AddDays(-122), Safe(Now.AddDays(-122)), "Old marketing site.", false, CloneStrategy.Shallow),
            Repo("alex/ml-notebooks", "alex", @"C:\Users\alex\OneDrive\Code\ml-notebooks", 610 * MB, Now.AddDays(-60),
                new RemovalSafety { State = SafetyState.NotChecked, Path = @"C:\Users\alex\OneDrive\Code\ml-notebooks", NotCheckedReason = "In OneDrive, not checked: 14 files are only in the cloud, and checking would download them. Make the folder \"Always keep on this device\" to check it." }, "Notebooks and experiments.", true, null) with { InCloudFolder = true },
            Repo("alex/lfs-assets", "alex", @"D:\src\lfs-assets", 3_400 * MB, Now.AddDays(-70), Safe(Now.AddDays(-70)) with { State = SafetyState.Unknown, UsesLfs = true, Problems = ["Uses Git LFS: whether every LFS file is on the server can only be answered by the server."] }, "Textures and models.", true, CloneStrategy.Blobless),
            Repo("oss/some-lib", null, @"C:\Users\alex\Downloads\some-lib-main", 45 * MB, Now.AddDays(-9), Safe(Now.AddDays(-9)), "A library cloned into Downloads.", false, null),
            new Project
            {
                Id = @"local:C:\Users\alex\Documents\scratch-notes", Name = "scratch-notes", NameWithOwner = "scratch-notes", LocalPath = @"C:\Users\alex\Documents\scratch-notes", LocalSize = 2 * MB,
                LastActivity = Now.AddDays(-3), Safety = new RemovalSafety { State = SafetyState.NotSafe, Inspected = true, HasRemote = false, UntrackedFiles = 4, UntrackedSample = ["ideas.md", "todo.txt"], CheckedAt = Now, Path = @"C:\Users\alex\Documents\scratch-notes" },
            },
            new Project
            {
                Id = @"local:D:\clients\landing-page", Name = "landing-page", NameWithOwner = "landing-page", LocalPath = @"D:\clients\landing-page", LocalSize = 150 * MB, OriginUrl = "https://gitlab.com/client-org/landing-page.git",
                LastActivity = Now.AddDays(-30), Safety = Safe(Now.AddDays(-30)) with { Path = @"D:\clients\landing-page", Remotes = ["origin"] },
            },
            new Project
            {
                Id = "alex/api-experiments", Name = "api-experiments", NameWithOwner = "alex/api-experiments", Owner = "alex", Account = "alex", OnGitHub = true, IsPrivate = true, Description = "Rust and Go experiments, kept in Ubuntu.",
                LocalPath = @"\\wsl.localhost\Ubuntu\home\alex\code\api-experiments", LastActivity = Now.AddDays(-5),
                Safety = new RemovalSafety { State = SafetyState.NotChecked, Path = @"\\wsl.localhost\Ubuntu\home\alex\code\api-experiments", NotCheckedReason = "In WSL (Ubuntu), read-only: DevSweep lists it but doesn't measure, check or remove it from Windows." },
            },
            new Project { Id = "alex/dotfiles", Name = "dotfiles", NameWithOwner = "alex/dotfiles", Owner = "alex", Account = "alex", OnGitHub = true, IsPrivate = false, Description = "Shell, editor and Windows Terminal settings.", RemoteKB = 2_048, LastActivity = Now.AddDays(-12) },
            new Project { Id = "acme/docs", Name = "docs", NameWithOwner = "acme/docs", Owner = "acme", Account = "alex-acme", OnGitHub = true, IsPrivate = true, Description = "Handbook and runbooks.", RemoteKB = 18_432, LastActivity = Now.AddDays(-20) },
            new Project { Id = "alex/game-jam", Name = "game-jam", NameWithOwner = "alex/game-jam", Owner = "alex", Account = "alex", OnGitHub = true, IsPrivate = false, Description = "48-hour game jam entry.", RemoteKB = 96_000, LastActivity = Now.AddDays(-200) },
        ];
        if (!signedIn)
        {
            projects = [.. projects.Where(p => p.OnDisk).Select(p => p with { Account = null })];
        }

        return new ProjectsSnapshot
        {
            Date = Now,
            Accounts = signedIn
                ? new GitHubAccounts(GitHubStatus.SignedIn, [new GitHubAccount("alex", true), new GitHubAccount("alex-acme", false)])
                : new GitHubAccounts(status, [], status == GitHubStatus.NotInstalled ? "The GitHub CLI isn't installed." : "No GitHub account is signed in."),
            Identities = signedIn
                ? new Dictionary<string, GitIdentity> { ["alex"] = new("Alex Doe", "alex@example.com") }
                : new Dictionary<string, GitIdentity>(),
            Projects = projects,
            Search = new DevSweep.Core.Projects.Discovery.FinderResult
            {
                Searched = [@"C:\Users\alex\Code", @"C:\Users\alex\Documents\GitHub", @"D:\src", @"D:\work", @"D:\clients", @"C:\Users\alex\Downloads"],
                CloudOnlyFolders = [@"C:\Users\alex\OneDrive\Archive\old-code"],
                LinksNotFollowed = 2,
            },
            DeepSearch = new DevSweep.Core.Projects.Storage.DeepSearchSummary
            {
                Date = Now.AddDays(-1),
                Roots = [@"C:\", @"D:\", @"\\wsl.localhost\Ubuntu"],
                Folders = 482_113,
                Repos = projects.Count(p => p.OnDisk),
                Seconds = 134,
                Complete = true,
                Unreadable = 12,
                CloudOnly = 1,
                CloudOnlySample = [@"C:\Users\alex\OneDrive\Archive\old-code"],
                LinksNotFollowed = 31,
                BareRepos = 1,
            },
            Wsl = [new DevSweep.Core.Projects.Discovery.WslDistro("Ubuntu", true), new DevSweep.Core.Projects.Discovery.WslDistro("Debian", false)],
        };
    }

    public static IReadOnlyList<ActivityEntry> Activity { get; } =
    [
        new ActivityEntry { Date = Now.AddMinutes(-20), Kind = ActivityKind.Search, Subject = "This PC", Detail = "Looked through 482,113 folders on 2 drives and found 11 repositories" },
        new ActivityEntry { Date = Now.AddHours(-3), Kind = ActivityKind.Push, Subject = "alex/web-shop", Detail = "Started pushing 3 commits as alex" },
        new ActivityEntry { Date = Now.AddHours(-4), Kind = ActivityKind.Fetch, Subject = @"D:\src\web-shop", Detail = "Fetched to compare with the remote as alex" },
        new ActivityEntry { Date = Now.AddDays(-1), Kind = ActivityKind.Download, Subject = "acme/payments", Detail = "Downloaded (blobless) as alex-acme into D:\\work\\payments" },
        new ActivityEntry { Date = Now.AddDays(-1).AddHours(-2), Kind = ActivityKind.Publish, Subject = "alex/scratch-site", Detail = "Published as alex (private)" },
        new ActivityEntry { Date = Now.AddDays(-4), Kind = ActivityKind.Remove, Subject = "alex/tutorial-app", Detail = "Freed 410 MB from D:\\src\\tutorial-app. In the Recycle Bin; restore from History or download it again." },
        new ActivityEntry { Date = Now.AddDays(-4).AddHours(-1), Kind = ActivityKind.AddRepo, Subject = "oss/some-lib", Detail = "Added by URL (readable by alex)" },
        new ActivityEntry { Date = Now.AddDays(-9), Kind = ActivityKind.SignIn, Subject = "alex-acme", Detail = "Started signing in" },
        new ActivityEntry { Date = Now.AddDays(-9).AddMinutes(-3), Kind = ActivityKind.Identity, Subject = "alex", Detail = "Commits are now made as Alex Doe <alex@example.com>" },
    ];

    private static Project Repo(string slug, string? account, string path, long bytes, DateTimeOffset lastUsed, RemovalSafety safety, string description = "", bool isPrivate = true, CloneStrategy? strategy = null) => new()
    {
        Id = slug,
        Name = slug.Split('/')[1],
        NameWithOwner = slug,
        Owner = slug.Split('/')[0],
        Account = account,
        OnGitHub = true,
        Description = description,
        IsPrivate = isPrivate,
        Strategy = strategy,
        LocalPath = path,
        LocalSize = bytes,
        LastActivity = lastUsed,
        Safety = safety with { Path = path },
    };

    private static RemovalSafety Safe(DateTimeOffset lastFetch) => new()
    {
        State = SafetyState.Safe,
        Inspected = true,
        HasRemote = true,
        Remotes = ["origin"],
        LastFetchUtc = lastFetch,
        CheckedAt = Now,
    };

    private static Finding Make(
        string id, string title, Category category, Risk risk, string path, long size,
        string what, string why, string ifDeleted, IReadOnlyList<Check> checks, IReadOnlyList<CleanAction> actions,
        string? wontLose = null, string? better = null, string? undo = null,
        SizeConfidence confidence = SizeConfidence.Exact, SizeMeasurement measurement = SizeMeasurement.Exact,
        long? freeable = null, IReadOnlyList<string>? blockers = null)
        => new()
        {
            Id = id,
            RuleId = id.Split(':')[0],
            Title = title,
            Subtitle = path.StartsWith(Profile, StringComparison.OrdinalIgnoreCase) ? "~" + path[Profile.Length..] : path,
            Category = category,
            Risk = risk,
            Paths = [path],
            PathSizes = [size],
            Size = size,
            FreeableBytes = freeable ?? size,
            Files = size / (64 * 1024),
            Confidence = confidence,
            Measurement = measurement,
            Explanation = new Explanation(what, why, ifDeleted) { WontLose = wontLose, Better = better, Undo = undo },
            Checks = checks,
            Actions = actions,
            Blockers = blockers ?? [],
            BlockingApps = blockers ?? [],
        };

    /// <summary>
    /// A Chromium browser's caches (P16): one item, one part per profile named as the browser names it; each part is the
    /// profile's Cache folder plus its Code Cache when it has one. Every profile is ticked, as on the Mac.
    /// </summary>
    private static Finding BrowserProfiles(
        string id, string browser, string userData, IReadOnlyList<(string Folder, string Name, string Subtitle, long Cache, long CodeCache)> profiles,
        string before, IReadOnlyList<string> blockers)
    {
        List<FindingPart> parts = [.. profiles.Select(p => new FindingPart(
            Path.Join(userData, p.Folder, "Cache"), p.Name, p.Subtitle, p.Cache + p.CodeCache, "profiles", true,
            p.CodeCache > 0 ? [Path.Join(userData, p.Folder, "Code Cache")] : null))];
        List<(string Path, long Size)> paths = [.. profiles.SelectMany(p => p.CodeCache > 0
            ? new[] { (Path.Join(userData, p.Folder, "Cache"), p.Cache), (Path.Join(userData, p.Folder, "Code Cache"), p.CodeCache) }
            : new[] { (Path.Join(userData, p.Folder, "Cache"), p.Cache) })];
        long size = parts.Sum(p => p.Size);
        string names = string.Join(", ", parts.Select(p => p.Title).SkipLast(1)) + " and " + parts[^1].Title;
        string count = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{parts.Count} profiles");
        Finding finding = Make(id, $"{browser} cache", Category.Browsers, Risk.Rebuilds, paths[0].Path, size,
            $"Saved copies of images, scripts and fonts from sites you've visited, so pages open faster. Each {browser} profile has its own.",
            $"{SizeText.Format(size)} across {count} ({names}). In Review you can untick any profile to keep its cache.",
            "Sites load a little slower the first time you revisit them in the profiles you clean.",
            [Core.Cleaning.Check.Passed("Only cache folders (Cache and Code Cache). Every profile's logins, bookmarks and history stay."), Core.Cleaning.Check.Passed("Each profile can be left out in Review")],
            [new CleanAction(CleanActionKind.Delete), new CleanAction(CleanActionKind.Trash)],
            wontLose: "Logins, passwords, bookmarks, history or extensions. Those live elsewhere in the profile, not in its cache.", blockers: blockers);
        return finding with
        {
            Paths = [.. paths.Select(p => p.Path)],
            PathSizes = [.. paths.Select(p => p.Size)],
            Subtitle = $"{count} · choose which in Review",
            Explanation = finding.Explanation! with { Before = before },
            Parts = parts,
        };
    }

    /// <summary>An editor's per-project data (the workspaceStorage rules): one part per project folder.</summary>
    private static Finding WithParts(
        string id, string title, Risk risk, string storage, IReadOnlyList<(string Hash, string Name, string Subtitle, long Size)> parts, bool selected,
        string what, string why, string ifDeleted, IReadOnlyList<Check> checks)
    {
        List<FindingPart> list = [.. parts.Select(p => new FindingPart(Path.Join(storage, p.Hash), p.Name, p.Subtitle, p.Size, "projects", selected))];
        long size = list.Sum(p => p.Size);
        return Make(id, title, Category.IdeVersions, risk, storage, size, what, why, ifDeleted, checks, [new CleanAction(CleanActionKind.Trash)],
            wontLose: "Settings, extensions, or anything about projects that still exist. The projects' own files are never touched.",
            undo: "Restore it from History while it's still in the Recycle Bin.") with
        {
            Paths = [.. list.Select(p => p.Path)],
            PathSizes = [.. list.Select(p => p.Size)],
            Subtitle = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{list.Count} projects · choose which in Review"),
            Parts = list,
        };
    }

    /// <summary>PostgreSQL 14 from the EDB installer, running as its service on 5432, support ending soon: the guided upgrade's sample.</summary>
    private static Installation PostgresSample() => Install("14.13", "14", @"C:\Program Files\PostgreSQL\14", InstallSource.PostgresInstaller, true, SupportStatus.EndingSoon, "14.19") with
    {
        IsRunning = true,
        DataPath = @"C:\Program Files\PostgreSQL\14\data",
        ServiceName = "postgresql-x64-14",
        Port = 5432,
        SuperUser = "postgres",
        ReleaseDate = new DateOnly(2021, 9, 30),
        SupportEnds = new DateOnly(2026, 11, 12),
    };

    /// <summary>An agent's per-project data (Claude Code sessions, Antigravity conversations): one part per project covering several files.</summary>
    private static Finding AgentParts(
        string id, string title, Risk risk, IReadOnlyList<(string Name, string Subtitle, long Size, IReadOnlyList<string> Files)> parts, bool selected,
        string what, string why, string ifDeleted, string wontLose, IReadOnlyList<Check> checks)
    {
        List<FindingPart> list = [.. parts.Select(p => new FindingPart(p.Files[0], p.Name, p.Subtitle, p.Size, "projects", selected, p.Files.Count > 1 ? p.Files.Skip(1).ToList() : null))];
        long size = list.Sum(p => p.Size);
        List<string> paths = [.. list.SelectMany(p => p.AllPaths)];
        return Make(id, title, Category.IdeVersions, risk, paths[0], size, what, why, ifDeleted, checks, [new CleanAction(CleanActionKind.Trash)],
            wontLose: wontLose, undo: "Restore it from History while it's still in the Recycle Bin.") with
        {
            Paths = paths,
            PathSizes = [],
            Subtitle = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{list.Count} projects · choose which in Review"),
            Parts = list,
        };
    }

    /// <summary>Claude Code session files (<c>&lt;uuid&gt;.jsonl</c>) in one project's folder.</summary>
    private static IEnumerable<string> Sessions(string folder, string seed, int count)
        => Enumerable.Range(1, count).Select(i => Path.Join(folder, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{seed}{i:0000}-0e98-421f-86ea-59099d3a8cc1.jsonl")));

    /// <summary>Antigravity 2 conversation files: a transcript database, a brain folder and notes per conversation.</summary>
    private static IEnumerable<string> Conversations(string seed, int count)
    {
        const string root = @"C:\Users\alex\.gemini\antigravity";
        foreach (int i in Enumerable.Range(1, count))
        {
            string id = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{seed}{i:0000}-5d3a-4c1e-9b7f-0a1b2c3d4e5f");
            yield return Path.Join(root, "conversations", id + ".db");
            yield return Path.Join(root, "brain", id);
            yield return Path.Join(root, "annotations", id + ".pbtxt");
        }
    }

    private static Installation Install(string version, string cycle, string path, InstallSource source, bool isDefault, SupportStatus support, string latest, bool lts = false) => new()
    {
        Version = version,
        Cycle = cycle,
        Path = path,
        Source = source,
        IsDefault = isDefault,
        Support = support,
        LatestInCycle = latest,
        IsLts = lts,
    };

    /// <summary>
    /// A typical developer PC: protected, with Secure Boot off (optional, for a Linux dual boot) and device encryption that Windows
    /// answers only to an administrator ("Couldn't tell"). Nothing needs attention, so the counts elsewhere stay as they are.
    /// </summary>
    public static ProtectionReadings Readings() => new()
    {
        SystemDrive = "C:",
        BitLocker = null,
        Firewall = new Dictionary<FirewallProfile, bool> { [FirewallProfile.Domain] = true, [FirewallProfile.Private] = true, [FirewallProfile.Public] = true },
        Connected = [FirewallProfile.Private],
        Antivirus = [new AntivirusProduct("Microsoft Defender Antivirus", 397568)],
        SecureBoot = 0,
        UacKeyFound = true,
        EnableLua = 1,
        ConsentPromptBehaviorAdmin = 5,
        SmartScreenKeyFound = true,
        SmartScreenSetting = "Warn",
        LastUpdate = Now.AddDays(-9),
    };

    /// <summary>The same PC when some protections need attention (the tour): not encrypted, the firewall off on the public network it's on, updates 94 days old.</summary>
    public static IReadOnlyList<PcProtection> ProtectionsNeedingAttention { get; } = PcProtections.Evaluate(
        Readings() with
        {
            BitLocker = 2,
            Firewall = new Dictionary<FirewallProfile, bool> { [FirewallProfile.Domain] = true, [FirewallProfile.Private] = true, [FirewallProfile.Public] = false },
            Connected = [FirewallProfile.Public],
            LastUpdate = Now.AddDays(-94),
        },
        Now);

    private static SecurityFinding Secret(SecurityKind kind, SecurityLevel level, string title, string path, string status, string why, string whatToDo) => new()
    {
        Kind = kind,
        Level = level,
        Title = title,
        Path = path,
        Status = status,
        Why = why,
        WhatToDo = whatToDo,
    };

    private static ListeningPort Port(int port, int pid, string process, string label, string? folder, Exposure exposure, bool development, string firewall) => new()
    {
        Port = port,
        Protocol = PortProtocol.Tcp,
        Pid = pid,
        ProcessName = process,
        Label = label,
        Folder = folder,
        FolderSource = folder is null ? FolderSource.Unknown : FolderSource.WorkingDirectory,
        Addresses = [exposure == Exposure.Loopback ? "127.0.0.1" : "0.0.0.0"],
        Exposure = exposure,
        IsDevelopment = development,
        OwnedByYou = development,
        Firewall = new FirewallVerdict(true, [], firewall),
    };

    private static CheckReport CheckRow(string id, string title, string category, string kind, double seconds, double measure, int found) => new()
    {
        Id = id,
        Title = title,
        Category = category,
        Kind = kind,
        Seconds = seconds,
        MeasureSeconds = measure,
        Found = found,
        Outcome = found > 0 ? CheckOutcome.Found : CheckOutcome.NothingFound,
    };
}
