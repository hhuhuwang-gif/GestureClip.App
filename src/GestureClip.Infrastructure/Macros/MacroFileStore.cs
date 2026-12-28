using System.Text.Json;
using System.IO;
using GestureClip.Core.Macros;
using GestureClip.Infrastructure.Paths;

namespace GestureClip.Infrastructure.Macros;

public sealed class MacroFileStore(AppPathProvider paths)
{
    public string DirectoryPath => Path.Combine(paths.RootDirectory, "macros");

    public async Task<string> SaveAsync(RecordedMacro macro)
    {
        macro.Validate();
        Directory.CreateDirectory(DirectoryPath);
        var name = $"macro-{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.json";
        var target = Path.Combine(DirectoryPath, name);
        var temporary = target + ".tmp";
        await using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                         bufferSize: 4096, useAsync: true))
            await JsonSerializer.SerializeAsync(stream, macro);
        File.Move(temporary, target);
        return target;
    }

    public async Task RenameAsync(string path, string name)
    {
        var target = EnsureLibraryPath(path);
        var macro = await LoadAsync(target);
        var updated = macro with { Name = name };
        updated.Validate();
        var temporary = target + ".tmp";
        try
        {
            await using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None,
                             bufferSize: 4096, useAsync: true))
                await JsonSerializer.SerializeAsync(stream, updated);
            File.Move(temporary, target, overwrite: true);
        }
        catch
        {
            if (File.Exists(temporary)) File.Delete(temporary);
            throw;
        }
    }

    /// <summary>Overwrites an existing library macro (used after editing recorded steps).</summary>
    public async Task SaveExistingAsync(string path, RecordedMacro macro)
    {
        var target = EnsureLibraryPath(path);
        macro.Validate();
        await WriteAtomicAsync(target, macro);
    }

    private static async Task WriteAtomicAsync(string target, RecordedMacro macro)
    {
        var temporary = target + ".tmp";
        try
        {
            await using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None,
                             bufferSize: 4096, useAsync: true))
                await JsonSerializer.SerializeAsync(stream, macro);
            File.Move(temporary, target, overwrite: true);
        }
        catch
        {
            if (File.Exists(temporary)) File.Delete(temporary);
            throw;
        }
    }

    /// <summary>Reads every readable macro in the library (corrupt files are skipped).</summary>
    public async Task<IReadOnlyList<RecordedMacro>> ReadAllAsync(CancellationToken cancellationToken = default)
    {
        var macros = new List<RecordedMacro>();
        foreach (var path in ListFiles())
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                macros.Add(await LoadAsync(path).ConfigureAwait(false));
            }
            catch (Exception)
            {
                // Corrupt or unsupported macro file: skip so one bad file cannot block export.
            }
        }

        return macros;
    }

    /// <summary>Imports macros as new library files, skipping files whose name and events already exist.</summary>
    public async Task<int> ImportAsync(IReadOnlyList<RecordedMacro> macros, CancellationToken cancellationToken = default)
    {
        var existing = await ReadAllAsync(cancellationToken).ConfigureAwait(false);
        var signatures = existing.Select(BuildSignature).ToHashSet(StringComparer.Ordinal);
        var imported = 0;
        foreach (var macro in macros)
        {
            cancellationToken.ThrowIfCancellationRequested();
            macro.Validate();
            if (!signatures.Add(BuildSignature(macro)))
            {
                continue;
            }

            await SaveAsync(macro).ConfigureAwait(false);
            imported++;
        }

        return imported;
    }

    private static string BuildSignature(RecordedMacro macro)
        => macro.Name + "|" + JsonSerializer.Serialize(macro.Events);

    public void Delete(string path)
    {
        var target = EnsureLibraryPath(path);
        if (File.Exists(target)) File.Delete(target);
    }

    private string EnsureLibraryPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("无效的操作宏路径。", nameof(path));
        var root = Path.GetFullPath(DirectoryPath) + Path.DirectorySeparatorChar;
        var full = Path.GetFullPath(path);
        if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("无效的操作宏路径。");
        return full;
    }

    public async Task<RecordedMacro> LoadAsync(string path)
    {
        await using var stream = File.OpenRead(path);
        var macro = await JsonSerializer.DeserializeAsync<RecordedMacro>(stream)
            ?? throw new InvalidDataException("操作宏文件为空。");
        macro.Validate();
        return macro;
    }

    public IReadOnlyList<string> ListFiles() => Directory.Exists(DirectoryPath)
        ? Directory.GetFiles(DirectoryPath, "macro-*.json").OrderDescending(StringComparer.Ordinal).ToArray()
        : [];

    public async Task<IReadOnlyList<MacroLibraryEntry>> ListEntriesAsync(CancellationToken cancellationToken = default)
    {
        var entries = new List<MacroLibraryEntry>();
        foreach (var path in ListFiles())
            entries.Add(await MacroMetadataReader.ReadAsync(path, cancellationToken).ConfigureAwait(false));
        return entries;
    }

    /// <summary>List readable macros while reporting corrupt files separately so one bad file cannot hide the rest.</summary>
    public async Task<(IReadOnlyList<MacroLibraryEntry> Entries, IReadOnlyList<string> InvalidPaths)> ListLibraryAsync(CancellationToken cancellationToken = default)
    {
        var entries = new List<MacroLibraryEntry>();
        var invalid = new List<string>();
        foreach (var path in ListFiles())
        {
            try
            {
                entries.Add(await MacroMetadataReader.ReadAsync(path, cancellationToken).ConfigureAwait(false));
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception)
            {
                invalid.Add(path);
            }
        }

        return (entries, invalid);
    }
}
