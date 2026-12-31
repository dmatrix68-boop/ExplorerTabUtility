#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace ExplorerTabUtility.Helpers;

/// <summary>A saved folder. Never changed, an edited bookmark replaces the old one.</summary>
/// <param name="folder">Folder of the bookmark list, subfolders are separated by "/", empty for none</param>
public sealed class Bookmark(string name, string location, string folder = "")
{
    public string Name { get; } = name;
    public string Location { get; } = location;
    public string Folder { get; } = folder;
}

/// <summary>
/// Reads and writes the bookmark file. Changes are only kept if they could be saved, and a file that
/// cannot be read is never overwritten without a copy.
/// </summary>
public sealed class BookmarkStore(string path)
{
    // The bookmark bar of the bookmarks in w4po/ExplorerTabUtility#131, its name says nothing here
    private const string ImportedRootId = "00000000-0000-0000-0000-000000000001";

    private static readonly JsonSerializerOptions WriteOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };
    private static readonly JsonDocumentOptions ReadOptions = new()
    {
        AllowTrailingCommas = true,
        CommentHandling = JsonCommentHandling.Skip
    };

    private readonly string _backupPath = path + ".bak";
    private Content? _content;

    /// <summary>The bookmarks or folders were changed and saved.</summary>
    public event Action? Changed;

    /// <exception cref="IOException">The file exists but cannot be opened at the moment.</exception>
    /// <exception cref="UnauthorizedAccessException">No access to the file.</exception>
    public IReadOnlyList<Bookmark> Items => Current.Items;

    private Content Current => _content ??= Load();

    /// <summary>All folders including empty ones and the parents of subfolders, each once.</summary>
    public IReadOnlyList<string> GetFolders() =>
        Current.Folders.OrderBy(f => f, StringComparer.CurrentCultureIgnoreCase).ToList();

    /// <summary>Bookmarks directly in a folder, not those of its subfolders.</summary>
    public IReadOnlyList<Bookmark> GetBookmarks(string folder) => Items
        .Where(b => IsSame(b.Folder, folder))
        .OrderBy(b => b.Name, StringComparer.CurrentCultureIgnoreCase)
        .ToList();

    public Bookmark? FindByLocation(string location) => Items.FirstOrDefault(b => IsSameLocation(b.Location, location));

    /// <summary>Bookmarks that contain all words in their name, folder or location, matches in the name first.</summary>
    public IReadOnlyList<Bookmark> Search(string text)
    {
        var words = text.Split([' '], StringSplitOptions.RemoveEmptyEntries);
        return Items
            .Where(b => words.All(w => Contains(b.Name, w) || Contains(b.Folder, w) || Contains(b.Location, w)))
            .OrderBy(b => b.Folder, StringComparer.CurrentCultureIgnoreCase)
            .ThenByDescending(b => words.All(w => Contains(b.Name, w)))
            .ThenBy(b => b.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    /// <summary>Adds a bookmark, or replaces <paramref name="old"/> by it.</summary>
    /// <returns>The bookmark as it was saved</returns>
    public Bookmark Save(Bookmark bookmark, Bookmark? old = null)
    {
        bookmark = new Bookmark(bookmark.Name.Trim(), bookmark.Location.Trim(), NormalizeFolder(bookmark.Folder));

        var items = Items.ToList();
        var index = old == null ? -1 : items.IndexOf(old);
        if (index < 0)
        {
            index = items.Count;
            items.Add(bookmark);
        }
        else items[index] = bookmark;

        Write(items, Current.Folders);
        return Items[index];
    }

    /// <summary>Adds the bookmarks that do not exist in the same folder already.</summary>
    /// <returns>Number of added bookmarks</returns>
    public int Add(IEnumerable<Bookmark> bookmarks) => Add(bookmarks, []);

    private int Add(IEnumerable<Bookmark> bookmarks, IReadOnlyCollection<string> folders)
    {
        var items = Items.ToList();
        var count = items.Count;
        foreach (var bookmark in bookmarks)
        {
            if (!items.Any(b => IsSameLocation(b.Location, bookmark.Location) && IsSame(b.Folder, bookmark.Folder)))
                items.Add(bookmark);
        }

        if (items.Count > count || folders.Any(f => !Current.Folders.Contains(f, StringComparer.OrdinalIgnoreCase)))
            Write(items, Current.Folders.Concat(folders));
        return items.Count - count;
    }

    public void Delete(params IReadOnlyCollection<Bookmark> bookmarks) =>
        Write(Items.Where(b => !bookmarks.Contains(b)), Current.Folders);

    /// <returns>The moved bookmarks</returns>
    public IReadOnlyList<Bookmark> Move(IReadOnlyCollection<Bookmark> bookmarks, string folder)
    {
        var indexes = Enumerable.Range(0, Items.Count).Where(i => bookmarks.Contains(Items[i])).ToList();
        Write(Items.Select(b => bookmarks.Contains(b) ? new Bookmark(b.Name, b.Location, folder) : b), Current.Folders);
        return indexes.Select(i => Items[i]).ToList();
    }

    public void AddFolder(string folder) => Write(Items, Current.Folders.Concat([NormalizeFolder(folder)]));

    /// <summary>Moves or renames a folder with everything in it. If the new one exists, both are merged.</summary>
    public void MoveFolder(string folder, string newFolder)
    {
        newFolder = NormalizeFolder(newFolder);
        if (folder.Length == 0 || newFolder.Length == 0 || (IsWithin(newFolder, folder) && !IsSame(newFolder, folder)))
            throw new ArgumentException("A folder cannot be moved into itself");

        Write(Items.Select(b => IsWithin(b.Folder, folder) ? new Bookmark(b.Name, b.Location, Replace(b.Folder)) : b),
            Current.Folders.Select(f => IsWithin(f, folder) ? Replace(f) : f));

        string Replace(string path) => newFolder + path.Substring(folder.Length);
    }

    /// <summary>Deletes a folder with everything in it.</summary>
    public void DeleteFolder(string folder) =>
        Write(Items.Where(b => !IsWithin(b.Folder, folder)), Current.Folders.Where(f => !IsWithin(f, folder)));

    public bool FolderExists(string folder) => Current.Folders.Contains(folder, StringComparer.OrdinalIgnoreCase);

    /// <returns>Whether the path is the folder itself or in one of its subfolders</returns>
    public static bool IsWithin(string path, string folder) => folder.Length == 0 || IsSame(path, folder) ||
        path.StartsWith(folder + "/", StringComparison.OrdinalIgnoreCase);

    public static string GetFolderName(string folder) => folder.Substring(folder.LastIndexOf('/') + 1);
    public static string GetParentFolder(string folder) => folder.Substring(0, Math.Max(folder.LastIndexOf('/'), 0));
    public static string Combine(string folder, string name) => NormalizeFolder($"{folder}/{ToFolderName(name)}");

    /// <summary>Within a name, "/" does not separate folders.</summary>
    private static string ToFolderName(string name) => name.Replace('/', '-').Replace('\\', '-');

    /// <summary>Adds the bookmarks and folders of another file, except those that exist already.</summary>
    /// <returns>Number of added bookmarks</returns>
    /// <exception cref="FormatException">The text does not contain bookmarks.</exception>
    public int Import(string json)
    {
        var content = Parse(json);
        return Add(content.Items, content.Folders);
    }

    /// <summary>Writes a folder with everything in it to another file that can be imported.</summary>
    /// <param name="file">Must not be the bookmark file, see <see cref="IsOwnFile"/></param>
    /// <param name="folder">The bookmarks keep their full folder, empty for all bookmarks</param>
    /// <returns>Number of exported bookmarks</returns>
    public int Export(string file, string folder = "")
    {
        if (IsOwnFile(file)) throw new ArgumentException("The bookmark file cannot be replaced by an export");

        var content = new Content(Items.Where(b => IsWithin(b.Folder, folder)), Current.Folders.Where(f => IsWithin(f, folder)));
        File.WriteAllBytes(file, Serialize(content));
        return content.Items.Count;
    }

    /// <returns>Whether it is the file of this store or its backup</returns>
    public bool IsOwnFile(string file)
    {
        var fullPath = Path.GetFullPath(file);
        return IsSame(fullPath, Path.GetFullPath(path)) || IsSame(fullPath, Path.GetFullPath(_backupPath));
    }

    /// <summary>
    /// Reads the own format (bookmarks and folders as flat lists) and the tree of w4po/ExplorerTabUtility#131,
    /// exported or as stored.
    /// </summary>
    public static Content Parse(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json, ReadOptions);
            var items = new List<Bookmark>();
            var folders = new List<string>();
            Read(document.RootElement, "", items, folders);
            return new Content(items, folders);
        }
        catch (JsonException ex)
        {
            throw new FormatException(ex.Message, ex);
        }
    }

    /// <summary>Bookmarks and folders that match: every folder and its parents are listed, always in the same spelling.</summary>
    public sealed class Content
    {
        public IReadOnlyList<Bookmark> Items { get; }
        public IReadOnlyList<string> Folders { get; }

        public Content(IEnumerable<Bookmark> items, IEnumerable<string> folders)
        {
            var known = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var folder in folders) Register(folder);
            Items = items.Select(b => Register(b.Folder) is var folder && folder == b.Folder ? b : new Bookmark(b.Name, b.Location, folder)).ToList();
            Folders = known.Values.ToList();

            // "work" and "Work" are the same folder, the first one wins
            string Register(string folder)
            {
                var current = "";
                foreach (var part in folder.Split(['/'], StringSplitOptions.RemoveEmptyEntries))
                {
                    var next = current.Length == 0 ? part : $"{current}/{part}";
                    if (!known.TryGetValue(next, out current!)) known[next] = current = next;
                }
                return current;
            }
        }
    }

    public static string NormalizeFolder(string folder) =>
        string.Join("/", folder.Split('/', '\\').Select(part => part.Trim()).Where(part => part.Length > 0));

    private static void Read(JsonElement element, string folder, List<Bookmark> items, List<string> folders)
    {
        if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray()) Read(item, folder, items, folders);
        }
        else if (GetText(element, "Location") is { Length: > 0 } location)
        {
            var name = GetText(element, "Name");
            var ownFolder = GetText(element, "Folder") is { } path ? NormalizeFolder(path) : folder;
            items.Add(new Bookmark(string.IsNullOrWhiteSpace(name) ? location : name!, location, ownFolder));
        }
        else if (TryGetList(element, "Items", out var children))
        {
            var name = GetText(element, "Id") == ImportedRootId ? "" : GetText(element, "Name") ?? "";
            var ownFolder = Combine(folder, name);
            folders.Add(ownFolder);
            Read(children, ownFolder, items, folders);
        }
        else if (TryGetList(element, "Bookmarks", out var bookmarks))
        {
            Read(bookmarks, folder, items, folders);
            if (!TryGetList(element, "Folders", out var names)) return;
            foreach (var name in names.EnumerateArray())
                if (name.ValueKind == JsonValueKind.String) folders.Add(NormalizeFolder(name.GetString()!));
        }
        else
        {
            throw new FormatException("No bookmarks found");
        }
    }

    private static string? GetText(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) &&
        value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static bool TryGetList(JsonElement element, string name, out JsonElement list)
    {
        list = default;
        return element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out list) &&
               list.ValueKind == JsonValueKind.Array;
    }

    private Content Load()
    {
        if (TryRead(path, out var content)) return content!;

        // Damaged: keep a copy, then use the last good version if there is one
        if (File.Exists(path) && new FileInfo(path).Length > 0)
            File.Copy(path, $"{path}.corrupt-{DateTime.Now:yyyyMMdd-HHmmss}", overwrite: true);

        return TryRead(_backupPath, out content) ? content! : new Content([], []);
    }

    private static bool TryRead(string file, out Content? content)
    {
        content = null;
        if (!File.Exists(file)) return false;

        try
        {
            content = Parse(File.ReadAllText(file));
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    private static byte[] Serialize(Content content) => new UTF8Encoding(false).GetBytes(
        JsonSerializer.Serialize(new { Bookmarks = content.Items, content.Folders }, WriteOptions));

    private void Write(IEnumerable<Bookmark> items, IEnumerable<string> folders)
    {
        var content = new Content(items, folders);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);

        // Never truncate the file in place, the app may be ended while writing
        var tempPath = path + ".tmp";
        using (var stream = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            var bytes = Serialize(content);
            stream.Write(bytes, 0, bytes.Length);
            stream.Flush(flushToDisk: true);
        }

        // A damaged file must not replace the good backup
        if (TryRead(path, out _)) File.Replace(tempPath, path, _backupPath, ignoreMetadataErrors: true);
        else
        {
            File.Delete(path);
            File.Move(tempPath, path);
        }

        _content = content;
        Changed?.Invoke();
    }

    private static bool IsSameLocation(string a, string b) => IsSame(a.TrimEnd('\\', '/'), b.TrimEnd('\\', '/'));
    private static bool IsSame(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    private static bool Contains(string text, string word) => text.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0;
}
