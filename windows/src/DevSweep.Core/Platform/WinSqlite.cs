using System.Runtime.InteropServices;

namespace DevSweep.Core.Platform;

/// <summary>
/// Read-only queries on a SQLite database through Windows' own <c>winsqlite3.dll</c> (in System32 on every Windows 10
/// and 11): six source-generated P/Invokes, Native AOT and trim safe, nothing bundled. Only ever used on a
/// <b>copy</b> of another app's database (<see cref="QueryCopy"/>), never on the live file.
/// </summary>
public static partial class WinSqlite
{
    private const string Library = "winsqlite3.dll";
    private const int Ok = 0;
    private const int Row = 100;
    private const int Done = 101;
    private const int OpenReadWrite = 0x2;
    private const int OpenCreate = 0x4;

    /// <summary>
    /// Copies <paramref name="database"/> and its <c>-wal</c> and <c>-shm</c> files (read with sharing allowed, so the app
    /// that owns it isn't disturbed) into a new folder under %TEMP%, runs <paramref name="sql"/> on the copy and deletes
    /// it. Each row is its text columns (null for NULL). Null when the database isn't there, can't be copied or read,
    /// or SQLite isn't available.
    /// </summary>
    public static IReadOnlyList<string?[]>? QueryCopy(string database, string sql, int columns)
    {
        ArgumentNullException.ThrowIfNull(database);
        ArgumentNullException.ThrowIfNull(sql);
        if (!File.Exists(database))
        {
            return null;
        }

        string folder = Path.Join(Path.GetTempPath(), "devsweep-sqlite-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(folder);
            string copy = Path.Join(folder, Path.GetFileName(database));
            foreach (string suffix in (string[])["", "-wal", "-shm"])
            {
                string source = database + suffix;
                if (File.Exists(source))
                {
                    using var from = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                    using var to = new FileStream(copy + suffix, FileMode.CreateNew, FileAccess.Write);
                    from.CopyTo(to);
                }
            }

            // Read-write so SQLite can fold the copied -wal into what it reads; only the copy is ever written.
            return Query(copy, sql, columns, create: false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
        finally
        {
            try
            {
                Directory.Delete(folder, recursive: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Left in %TEMP%; Windows' storage cleanup removes it.
            }
        }
    }

    /// <summary>Runs <paramref name="sql"/> on <paramref name="database"/> directly (tests build their fixture databases with it).</summary>
    public static IReadOnlyList<string?[]>? Query(string database, string sql, int columns, bool create)
    {
        ArgumentNullException.ThrowIfNull(database);
        ArgumentNullException.ThrowIfNull(sql);
        try
        {
            return QueryCore(database, sql, columns, create);
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            return null;
        }
    }

    private static List<string?[]>? QueryCore(string database, string sql, int columns, bool create)
    {
        if (sqlite3_open_v2(database, out nint db, OpenReadWrite | (create ? OpenCreate : 0), 0) != Ok)
        {
            _ = sqlite3_close_v2(db);
            return null;
        }

        try
        {
            var rows = new List<string?[]>();
            if (sqlite3_prepare_v2(db, sql, -1, out nint statement, 0) != Ok)
            {
                return null;
            }

            try
            {
                int step;
                while ((step = sqlite3_step(statement)) == Row)
                {
                    var row = new string?[columns];
                    for (int i = 0; i < columns; i++)
                    {
                        nint text = sqlite3_column_text(statement, i);
                        row[i] = text == 0 ? null : Marshal.PtrToStringUTF8(text);
                    }

                    rows.Add(row);
                }

                return step == Done ? rows : null;
            }
            finally
            {
                _ = sqlite3_finalize(statement);
            }
        }
        finally
        {
            _ = sqlite3_close_v2(db);
        }
    }

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial int sqlite3_open_v2(string filename, out nint db, int flags, nint vfs);

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial int sqlite3_prepare_v2(nint db, string sql, int bytes, out nint statement, nint tail);

    [LibraryImport(Library)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial int sqlite3_step(nint statement);

    [LibraryImport(Library)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial nint sqlite3_column_text(nint statement, int column);

    [LibraryImport(Library)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial int sqlite3_finalize(nint statement);

    [LibraryImport(Library)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial int sqlite3_close_v2(nint db);
}
