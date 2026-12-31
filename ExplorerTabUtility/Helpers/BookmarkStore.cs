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

    // Marks files whose order matters, older versions ignore it
    private const string CustomOrder = "CustomOrder";

    private static StringComparer NameComparer => StringComparer.CurrentCultureIgnoreCase;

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

    /// <summary>All folders including empty ones, each once and followed by its subfolders.</summary>
    public IReadOnlyList<string> GetFolders() => Current.Folders;

    /// <summary>Bookmarks directly in a folder, not those of its subfolders.</summary>
    public IReadOnlyList<Bookmark> GetBookmarks(string folder) => Items.Where(b => IsSame(b.Folder, folder)).ToList();

    public Bookmark? FindByLocation(string location) => Items.FirstOrDefault(b => IsSameLocation(b.Location, location));

    /// <summary>Bookmarks that contain all words in their name, folder or location, matches in the name first.</summary>
    public IReadOnlyList<Bookmark> Search(string text)
    {
        var words = text.Split([' '], StringSplitOptions.RemoveEmptyEntries);
        var folders = Current.Folders.Select((folder, index) => (folder, index)).ToDictionary(f => f.folder, f => f.index);
        return Items
            .Where(b => words.All(w => Contains(b.Name, w) || Contains(b.Folder, w) || Contains(b.Location, w)))
            .OrderBy(b => b.Folder.Length == 0 ? -1 : folders[b.Folder])
            .ThenByDescending(b => words.All(w => Contains(b.Name, w)))
            .ToList();
    }

    /// <summary>Adds a bookmark at the end of its folder, or replaces <paramref name="old"/> by it.</summary>
    /// <returns>The bookmark as it was saved</returns>
    public Bookmark Save(Bookmark bookmark, Bookmark? old = null)
    {
        bookmark = new Bookmark(bookmark.Name.Trim(), bookmark.Location.Trim(), NormalizeFolder(bookmark.Folder));

        var items = Items.ToList();
        var index = old == null ? -1 : items.IndexOf(old);
        if (index >= 0 && IsSame(old!.Folder, bookmark.Folder)) items[index] = bookmark;
        else
        {
            if (index >= 0) items.RemoveAt(index);
            index = items.Count;
            items.Add(bookmark);
        }

        Write(items, Current.Folders);
        return Items[index];
    }

    /// <summary>Adds the bookmarks that do not exist in the same folder already.</summary>
    /// <param name="bookmarks">Bookmarks of one folder if an index is given</param>
    /// <param name="index">Position in the folder, by default at the end</param>
    /// <returns>Number of added bookmarks</returns>
    public int Add(IEnumerable<Bookmark> bookmarks, int? index = null) => Add(bookmarks, [], index);

    private int Add(IEnumerable<Bookmark> bookmarks, IReadOnlyCollection<string> folders, int? index = null)
    {
        var items = Items.ToList();
        var count = items.Count;
        foreach (var bookmark in bookmarks)
        {
            if (!items.Any(b => IsSameLocation(b.Location, bookmark.Location) && IsSame(b.Folder, bookmark.Folder)))
                items.Add(bookmark);
        }

        var added = items.Count - count;
        if (added > 0 && index != null) items = Insert(items.Take(count), items.Skip(count).ToList(), index, out _);
        if (added > 0 || folders.Any(f => !Current.Folders.Contains(f, StringComparer.OrdinalIgnoreCase)))
            Write(items, Current.Folders.Concat(folders));
        return added;
    }

    public void Delete(params IReadOnlyCollection<Bookmark> bookmarks) =>
        Write(Items.Where(b => !bookmarks.Contains(b)), Current.Folders);

    /// <param name="bookmarks">Keep their order</param>
    /// <param name="folder">Can be their own folder to change the order</param>
    /// <param name="index">Position among the other bookmarks of the folder, by default at the end</param>
    /// <returns>The moved bookmarks</returns>
    public IReadOnlyList<Bookmark> Move(IReadOnlyCollection<Bookmark> bookmarks, string folder, int? index = null)
    {
        var moved = Items.Where(bookmarks.Contains).Select(b => IsSame(b.Folder, folder) ? b : new Bookmark(b.Name, b.Location, folder)).ToList();
        if (moved.Count == 0) return moved;

        var items = Insert(Items.Where(b => !bookmarks.Contains(b)), moved, index, out var start);
        if (!items.Where(b => IsSame(b.Folder, folder)).SequenceEqual(GetBookmarks(folder))) Write(items, Current.Folders);
        else return moved; // Nothing changed

        return Items.Skip(start).Take(moved.Count).ToList();
    }

    /// <summary>Moves bookmarks of one folder up (-1) or down (1). Afterwards they are next to each other.</summary>
    /// <returns>The moved bookmarks</returns>
    public IReadOnlyList<Bookmark> MoveBy(IReadOnlyCollection<Bookmark> bookmarks, int step)
    {
        if (bookmarks.Count == 0) return [];

        var folder = bookmarks.First().Folder;
        var all = GetBookmarks(folder).ToList();
        var edge = step < 0 ? all.FindIndex(bookmarks.Contains) : all.FindLastIndex(bookmarks.Contains);
        return Move(bookmarks, folder, all.Take(edge).Count(b => !bookmarks.Contains(b)) + step);
    }

    /// <summary>Puts bookmarks of one folder at a position within it. The order of different folders does not matter.</summary>
    private static List<Bookmark> Insert(IEnumerable<Bookmark> items, List<Bookmark> bookmarks, int? index, out int start)
    {
        var inFolder = items.ToLookup(b => IsSame(b.Folder, bookmarks[0].Folder));
        var result = inFolder[false].ToList();
        var position = Clamp(index ?? int.MaxValue, inFolder[true].Count());
        start = result.Count + position;
        result.AddRange(inFolder[true]);
        result.InsertRange(start, bookmarks);
        return result;
    }

    /// <summary>Sorts the bookmarks and folders directly in a folder.</summary>
    public void SortByName(string folder)
    {
        var inFolder = Items.ToLookup(b => IsSame(b.Folder, folder));
        Write(inFolder[false].Concat(inFolder[true].OrderBy(b => b.Name, NameComparer)),
            GetTree(Current.Folders, folder, GetSubfolders(folder).OrderBy(GetFolderName, NameComparer)));
    }

    public bool IsSortedByName(string folder) => IsSorted(GetBookmarks(folder).Select(b => b.Name)) && IsSorted(GetSubfolders(folder).Select(GetFolderName));

    private static bool IsSorted(IEnumerable<string> names)
    {
        var list = names.ToList();
        return list.SequenceEqual(list.OrderBy(n => n, NameComparer));
    }

    /// <summary>Folders directly in a folder.</summary>
    public IReadOnlyList<string> GetSubfolders(string folder) => GetSubfolders(Current.Folders, folder);

    private static List<string> GetSubfolders(IEnumerable<string> folders, string folder) =>
        folders.Where(f => IsSame(GetParentFolder(f), folder)).ToList();

    /// <summary>All folders, each followed by its subfolders.</summary>
    /// <param name="folders">Including the parents of all subfolders</param>
    /// <param name="arranged">Folder whose subfolders get another order</param>
    /// <param name="order">All subfolders of <paramref name="arranged"/></param>
    private static List<string> GetTree(IEnumerable<string> folders, string? arranged = null, IEnumerable<string>? order = null)
    {
        var children = folders.ToLookup(GetParentFolder, StringComparer.OrdinalIgnoreCase);
        var tree = new List<string>();
        Add("");
        return tree;

        void Add(string parent)
        {
            foreach (var folder in arranged != null && IsSame(parent, arranged) ? order! : children[parent])
            {
                tree.Add(folder);
                Add(folder);
            }
        }
    }

    private static int Clamp(int value, int max) => Math.Max(0, Math.Min(value, max));

    public void AddFolder(string folder) => Write(Items, Current.Folders.Concat([NormalizeFolder(folder)]));

    /// <returns>Full name for a new folder, with a number if there is one with this name</returns>
    public string GetFreeFolder(string parent, string name)
    {
        var folder = Combine(parent, name);
        for (var i = 2; FolderExists(folder); i++) folder = Combine(parent, $"{name} ({i})");
        return folder;
    }

    /// <summary>Bookmarks for the clipboard, without their folder.</summary>
    public static Content Copy(IEnumerable<Bookmark> bookmarks) => new(bookmarks.Select(b => new Bookmark(b.Name, b.Location)), []);

    /// <summary>A folder with everything in it for the clipboard, without its parents.</summary>
    public Content Copy(string folder)
    {
        var parent = GetParentFolder(folder);
        var start = parent.Length == 0 ? 0 : parent.Length + 1;
        return new Content(
            Items.Where(b => IsWithin(b.Folder, folder)).Select(b => new Bookmark(b.Name, b.Location, b.Folder.Substring(start))),
            Current.Folders.Where(f => IsWithin(f, folder)).Select(f => f.Substring(start)));
    }

    /// <summary>Adds a copied folder at the end of another one, with a new name if there is one with its name.</summary>
    /// <returns>The new folder</returns>
    public string Paste(Content copiedFolder, string parent)
    {
        var name = copiedFolder.Folders[0];
        var newFolder = GetFreeFolder(parent, name);
        Write(Items.Concat(copiedFolder.Items.Select(b => new Bookmark(b.Name, b.Location, Replace(b.Folder)))),
            Current.Folders.Concat(copiedFolder.Folders.Select(Replace)));
        return newFolder;

        string Replace(string path) => newFolder + path.Substring(name.Length);
    }

    /// <summary>
    /// Moves or renames a folder with everything in it. If the new one exists, both are merged and it keeps its position.
    /// </summary>
    /// <param name="folder">The folder to move</param>
    /// <param name="newFolder">Its new full name, can be the same to change the order</param>
    /// <param name="index">Position among the other folders there, by default unchanged or in another parent at the end</param>
    public void MoveFolder(string folder, string newFolder, int? index = null)
    {
        newFolder = NormalizeFolder(newFolder);
        if (folder.Length == 0 || newFolder.Length == 0 || (IsWithin(newFolder, folder) && !IsSame(newFolder, folder)))
            throw new ArgumentException("A folder cannot be moved into itself");

        // An existing parent keeps its spelling
        var parent = GetParentFolder(newFolder);
        parent = Current.Folders.FirstOrDefault(f => IsSame(f, parent)) ?? parent;
        newFolder = Combine(parent, GetFolderName(newFolder));

        var isMerging = !IsSame(folder, newFolder) && FolderExists(newFolder);
        if (isMerging) newFolder = Current.Folders.First(f => IsSame(f, newFolder));
        var before = GetSubfolders(parent).Where(f => !isMerging || !IsSame(f, folder)).ToList();
        var position = before.FindIndex(f => IsSame(f, isMerging ? newFolder : folder)); // -1 if it comes from another parent
        if (!isMerging && index != null) position = index.Value;

        var content = new Content(
            Items.Select(b => IsWithin(b.Folder, folder) ? new Bookmark(b.Name, b.Location, Replace(b.Folder)) : b),
            // The moved ones last, their new parents must not get ahead of other folders
            Current.Folders.Where(f => !IsWithin(f, folder)).Concat(Current.Folders.Where(f => IsWithin(f, folder)).Select(Replace)));
        var siblings = GetSubfolders(content.Folders, parent);
        siblings.RemoveAll(f => IsSame(f, newFolder));
        siblings.Insert(Clamp(position < 0 && index == null ? int.MaxValue : position, siblings.Count), newFolder);
        Write(content.Items, GetTree(content.Folders, parent, siblings));

        string Replace(string path) => newFolder + path.Substring(folder.Length);
    }

    /// <summary>Moves a folder up (-1) or down (1) within its parent.</summary>
    public void MoveFolderBy(string folder, int step)
    {
        var siblings = GetSubfolders(GetParentFolder(folder)).ToList();
        var index = siblings.FindIndex(f => IsSame(f, folder));
        if (index >= 0 && index + step >= 0 && index + step < siblings.Count) MoveFolder(folder, folder, index + step);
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
    /// exported or as stored. Own files of versions without an own order were always shown sorted by name.
    /// </summary>
    public static Content Parse(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json, ReadOptions);
            var items = new List<Bookmark>();
            var folders = new List<string>();
            var root = document.RootElement;
            Read(root, "", items, folders);
            return new Content(items, folders, sort: IsUnordered(root));
        }
        catch (JsonException ex)
        {
            throw new FormatException(ex.Message, ex);
        }
    }

    private static bool IsUnordered(JsonElement root)
    {
        if (root.ValueKind == JsonValueKind.Array) return root.EnumerateArray().Any(item => GetText(item, "Folder") != null);
        return TryGetList(root, "Folders", out _) &&
               !(root.TryGetProperty(CustomOrder, out var value) && value.ValueKind == JsonValueKind.True);
    }

    /// <summary>
    /// Bookmarks and folders that match: every folder and its parents are listed, always in the same spelling
    /// and each followed by its subfolders.
    /// </summary>
    public sealed class Content
    {
        public IReadOnlyList<Bookmark> Items { get; }
        public IReadOnlyList<string> Folders { get; }

        public Content(IEnumerable<Bookmark> items, IEnumerable<string> folders, bool sort = false)
        {
            if (sort) items = items.OrderBy(b => b.Name, NameComparer);
            var known = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var folder in folders) Register(folder);
            Items = items.Select(b => Register(b.Folder) is var folder && folder == b.Folder ? b : new Bookmark(b.Name, b.Location, folder)).ToList();
            Folders = GetTree(sort ? known.Values.OrderBy(GetFolderName, NameComparer) : known.Values);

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

    /// <summary>Text for <see cref="Parse"/>.</summary>
    public static string ToJson(Content content) => JsonSerializer.Serialize(new Dictionary<string, object>
    {
        [CustomOrder] = true, ["Bookmarks"] = content.Items, ["Folders"] = content.Folders
    }, WriteOptions);

    private static byte[] Serialize(Content content) => new UTF8Encoding(false).GetBytes(ToJson(content));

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
