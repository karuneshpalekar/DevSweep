using System.Globalization;
using DevSweep.Core.Health.Common;

namespace DevSweep.Core.Health.Runtimes;

/// <summary>
/// The Mac's careful PostgreSQL major upgrade, for the EDB layout Windows installers share (the EDB installer, winget's
/// <c>PostgreSQL.PostgreSQL.NN</c> and Chocolatey's <c>postgresqlNN</c>: <c>C:\Program Files\PostgreSQL\NN</c>, service
/// <c>postgresql-x64-NN</c>). Back up everything with <c>pg_dumpall</c> and count the rows of every table, install the new
/// major next to the old one on another port, restore and compare the counts, switch the services and ports, and only
/// later remove the old version (its data folder and the backup are kept).
/// The stages are shown with Copy buttons for the person to run in their own PowerShell window opened as administrator;
/// DevSweep never runs them. Every value is a single-quoted literal; the password is typed into that window.
/// </summary>
public static class PostgresUpgrade
{
    /// <summary>The usual PostgreSQL port, assumed when the old server's port could not be read.</summary>
    public const int DefaultPort = 5432;

    /// <summary>
    /// A random password of ASCII letters and digits for Chocolatey's <c>--params</c>: Chocolatey's parameter parser and the
    /// command line both break on spaces, quotes and most punctuation, so the real password never goes there.
    /// </summary>
    public const string ChocolateyTemporaryPassword
        = "$TempPassword = -join ((48..57) + (65..90) + (97..122) | Get-Random -Count 24 | ForEach-Object { [char]$_ })";

    /// <summary>
    /// Sets the real password (typed into the window as <c>$env:PGPASSWORD</c>) on the new server, logged in with the temporary
    /// one. The statement reaches psql on standard input as UTF-8 (never on a command line), with every <c>'</c> doubled, so any
    /// password works: spaces, quotes, backslashes and non-ASCII letters included.
    /// </summary>
    public const string ChocolateySetPassword
        = "$Password = $env:PGPASSWORD; $env:PGPASSWORD = $TempPassword; $OutputEncoding = [System.Text.UTF8Encoding]::new($false); $env:PGCLIENTENCODING = 'UTF8'; "
        + "\"ALTER ROLE CURRENT_USER PASSWORD '$($Password.Replace(\"'\", \"''\"))';\" | & \"$New\\bin\\psql.exe\" -h localhost -p $NewPort -d postgres -q -f -; "
        + "$env:PGPASSWORD = $Password; Remove-Variable Password, TempPassword";

    /// <summary>The check after installing: the new service and whether it accepts connections.</summary>
    private const string Ready = "Get-Service $NewService; & \"$New\\bin\\pg_isready.exe\" -h localhost -p $NewPort";

    /// <summary>Installs in the EDB layout with a known service: the guided upgrade applies to them.</summary>
    public static bool Applies(Installation install)
    {
        ArgumentNullException.ThrowIfNull(install);
        return install.Source is InstallSource.PostgresInstaller or InstallSource.Winget or InstallSource.Chocolatey && install.ServiceName is not null;
    }

    /// <summary>The first free port above <paramref name="from"/> that no other install uses.</summary>
    public static int FreePort(int from, IEnumerable<int> used)
    {
        var taken = new HashSet<int>(used) { from };
        int port = from + 1;
        while (taken.Contains(port))
        {
            port++;
        }

        return port;
    }

    /// <summary>
    /// The guided step from <paramref name="old"/> to major <paramref name="targetCycle"/>. <paramref name="existing"/> is
    /// an install of the target major already on the PC (reused, no install stage). <paramref name="others"/> are every other
    /// install found, so the temporary port is one none of them uses.
    /// </summary>
    public static RuntimeStep Plan(string id, Installation old, string targetCycle, Installation? existing, IEnumerable<Installation> others)
    {
        ArgumentNullException.ThrowIfNull(id);
        ArgumentNullException.ThrowIfNull(old);
        ArgumentNullException.ThrowIfNull(targetCycle);
        ArgumentNullException.ThrowIfNull(others);
        string from = old.Cycle;
        string to = targetCycle;
        int oldPort = old.Port ?? DefaultPort;
        string? parent = System.IO.Path.GetDirectoryName(System.IO.Path.TrimEndingDirectorySeparator(old.Path));
        string newHome = existing?.Path ?? (parent is null ? old.Path + "-" + to : System.IO.Path.Join(parent, to));
        string newService = existing?.ServiceName ?? "postgresql-x64-" + to;
        int newPort = existing?.Port ?? FreePort(oldPort, others.Where(i => i != old).Select(i => i.Port).OfType<int>());
        string user = old.SuperUser ?? "postgres";
        string I(int n) => n.ToString(CultureInfo.InvariantCulture);
        string Q(string s) => PowerShellText.Quote(s);
        string oldName = "postgresql-" + from;
        string newName = "postgresql-" + to;
        string oldDump = $"\"$Backups\\{oldName}-$Stamp.sql\"";
        string oldCounts = $"\"$Backups\\{oldName}-$Stamp.counts\"";
        string newCounts = $"\"$Backups\\{newName}-$Stamp.counts\"";

        var stages = new List<GuidedStage>
        {
            new()
            {
                Title = "Prepare this window",
                Detail = $"Open PowerShell as administrator (right-click Start, Terminal (Admin)) and paste this first. It names the two servers, asks for the password of the {user} database user (typed here, never saved), and makes a backup folder in your user folder. Keep this window open for every stage.",
                Commands =
                [
                    $"$Old = {Q(old.Path)}; $OldService = {Q(old.ServiceName ?? "postgresql-x64-" + from)}; $OldPort = {I(oldPort)}",
                    $"$New = {Q(newHome)}; $NewService = {Q(newService)}; $NewPort = {I(newPort)}",
                    $"$env:PGUSER = {Q(user)}; $env:PGPASSWORD = [System.Net.NetworkCredential]::new('', (Read-Host -AsSecureString {Q("Password of the " + user + " database user")})).Password",
                    "$Backups = Join-Path $env:USERPROFILE 'DevSweep Backups'; $Stamp = Get-Date -Format 'yyyyMMdd-HHmmss'; New-Item -ItemType Directory -Force -Path $Backups | Out-Null",
                    "function Get-RowCounts([string]$Bin, [int]$Port) { & \"$Bin\\psql.exe\" -h localhost -p $Port -d postgres -At -c 'select datname from pg_database where not datistemplate and datallowconn' | ForEach-Object { $db = $_; & \"$Bin\\psql.exe\" -h localhost -p $Port -d $db -At -c \"select format('select %L, count(*) from %I.%I', '$db.' || schemaname || '.' || tablename, schemaname, tablename) from pg_tables where schemaname not in ('pg_catalog', 'information_schema')\" | ForEach-Object { & \"$Bin\\psql.exe\" -h localhost -p $Port -d $db -At -c $_ } } | Sort-Object }",
                    "if (-not ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) { Write-Host 'This window is not running as administrator. Close it, open PowerShell as administrator and start again.' -ForegroundColor Red } else { Write-Host 'Ready.' -ForegroundColor Green }",
                ],
                Warning = old.Port is null
                    ? $"DevSweep couldn't read PostgreSQL {from}'s port, so these steps assume {I(DefaultPort)}. Check the port line in its postgresql.conf and change $OldPort if it differs."
                    : "Close the apps that use the database first, so nothing changes while it is copied.",
            },
            new()
            {
                Title = $"Back up PostgreSQL {from}",
                Detail = $"Saves every database, role and setting of PostgreSQL {from} to one file in DevSweep Backups, then counts the rows of every table so the copy can be checked.",
                Commands =
                [
                    "if ((Get-Service $OldService).Status -ne 'Running') { Start-Service $OldService }",
                    $"& \"$Old\\bin\\pg_dumpall.exe\" -h localhost -p $OldPort -f {oldDump}; if ($LASTEXITCODE -eq 0) {{ Get-Item {oldDump} | Format-Table Name, Length }} else {{ Write-Host 'The backup failed. Stop here: nothing was changed.' -ForegroundColor Red }}",
                    $"Get-RowCounts \"$Old\\bin\" $OldPort | Set-Content {oldCounts}; Write-Host \"$(@(Get-Content {oldCounts}).Count) tables counted\"",
                ],
                Warning = "Go on only if the backup file is listed with a size and the tables were counted.",
            },
        };

        if (existing is null)
        {
            bool choco = old.Source == InstallSource.Chocolatey;
            stages.Add(new GuidedStage
            {
                Title = $"Install PostgreSQL {to} next to it",
                Detail = choco
                    ? $"Chocolatey installs PostgreSQL {to} as its own service on port {I(newPort)} with a temporary password of letters and digits; the next line sets the same password as now. Your password is never put on a command line. PostgreSQL {from} keeps running."
                    : $"winget opens the PostgreSQL {to} installer. Keep its folders, set the port to {I(newPort)} and use the same password as now. PostgreSQL {from} keeps running. (Without winget, download the installer from enterprisedb.com.)",
                Commands = choco
                    ? new[] { ChocolateyTemporaryPassword, $"choco install {Q("postgresql" + to)} -y --params \"/Port:$NewPort /Password:$TempPassword\"", ChocolateySetPassword, Ready }
                    : new[] { $"winget install --id {Q("PostgreSQL.PostgreSQL." + to)} --exact --interactive", Ready },
                Warning = $"The last line should show {newService} as Running and \"accepting connections\". If the installer used another folder or port, change $New or $NewPort before going on.",
            });
        }
        else
        {
            stages.Add(new GuidedStage
            {
                Title = $"Start PostgreSQL {to}",
                Detail = $"PostgreSQL {to} is already installed ({existing.Path}), so it is used as it is. Any databases already in it stay.",
                Commands = ["if ((Get-Service $NewService).Status -ne 'Running') { Start-Service $NewService }", "& \"$New\\bin\\pg_isready.exe\" -h localhost -p $NewPort"],
                Warning = existing.Port is null ? $"DevSweep couldn't read PostgreSQL {to}'s port and assumed {I(newPort)}. Change $NewPort if it differs." : null,
            });
        }

        stages.Add(new GuidedStage
        {
            Title = $"Restore into PostgreSQL {to} and compare",
            Detail = $"Loads the backup into PostgreSQL {to} (messages go to a log in DevSweep Backups; \"already exists\" for the {user} role is normal), counts the rows again and compares them with PostgreSQL {from}. pg_upgrade is faster for very large databases; see the PostgreSQL documentation if you'd rather use it.",
            Commands =
            [
                $"& \"$New\\bin\\psql.exe\" -h localhost -p $NewPort -d postgres -q -f {oldDump} *> \"$Backups\\restore-$Stamp.log\"",
                $"Get-RowCounts \"$New\\bin\" $NewPort | Set-Content {newCounts}",
                $"$A = @(Get-Content {oldCounts}); $B = @(Get-Content {newCounts}); if (($A -join \"`n\") -ceq ($B -join \"`n\")) {{ Write-Host \"All $($A.Count) tables match.\" -ForegroundColor Green }} else {{ Compare-Object @($A + '-') @($B + '-') | Format-Table; Write-Host 'Row counts differ (above). Stop here: PostgreSQL {from} is untouched and still running.' -ForegroundColor Red }}",
            ],
            Warning = "Go on only when it says all tables match.",
        });

        stages.Add(new GuidedStage
        {
            Title = $"Switch to PostgreSQL {to}",
            Detail = $"Stops PostgreSQL {from} (and stops it starting with Windows), moves PostgreSQL {to} to port {I(oldPort)} so your apps reach it without changes, restarts it and shows its version.",
            Commands =
            [
                "Stop-Service $OldService; Set-Service $OldService -StartupType Manual",
                "& \"$New\\bin\\psql.exe\" -h localhost -p $NewPort -d postgres -c \"ALTER SYSTEM SET port = $OldPort\"",
                "$Key = \"HKLM:\\SOFTWARE\\PostgreSQL\\Services\\$NewService\"; if (Test-Path $Key) { Set-ItemProperty -Path $Key -Name Port -Value $OldPort }",
                "Restart-Service $NewService; & \"$New\\bin\\pg_isready.exe\" -h localhost -p $OldPort; & \"$New\\bin\\psql.exe\" -h localhost -p $OldPort -d postgres -At -c 'show server_version'",
            ],
            Warning = $"To go back: Stop-Service $NewService; Set-Service $OldService -StartupType Automatic; Start-Service $OldService. If PATH has {old.Path}\\bin, change it to {newHome}\\bin so psql is the new one.",
        });

        string? removal = old.Source switch
        {
            InstallSource.Chocolatey when old.SourceDetail is { } package => $"choco uninstall {Q(package)} -y",
            InstallSource.Winget when (old.WingetId ?? old.SourceDetail) is { } wingetId => $"winget uninstall --id {Q(wingetId)} --exact",
            _ when old.WingetId is { } wingetId => $"winget uninstall --id {Q(wingetId)} --exact",
            _ => PowerShellText.Run(System.IO.Path.Join(old.Path, "uninstall-postgresql.exe")),
        };
        string dataNote = old.DataPath is null ? string.Empty : " (" + old.DataPath + ")";
        stages.Add(new GuidedStage
        {
            Title = $"Later, when you're sure: remove PostgreSQL {from}",
            Detail = $"Wait until your apps have worked with PostgreSQL {to} for a while. Removing {from} keeps its data folder{dataNote} and the backup in DevSweep Backups; delete them yourself when you no longer need them.",
            Commands = [removal],
            Warning = "After this, going back means installing PostgreSQL " + from + " again and restoring the backup.",
        });

        return new RuntimeStep
        {
            Id = id,
            Kind = StepKind.Guided,
            Title = $"Upgrade PostgreSQL {from} to {to}",
            Detail = $"Backs up every database first, counts rows before and after, and keeps PostgreSQL {from} and its data until you remove it. Copy each stage into PowerShell opened as administrator and read what it prints before the next. DevSweep never runs these for you.",
            Commands = stages.SelectMany(s => s.Commands).ToList(),
            NeedsAdmin = true,
            Stages = stages,
        };
    }
}
