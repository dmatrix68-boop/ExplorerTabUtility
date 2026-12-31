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
    private IReadOnlyList<Bookmark>? _items;

    /// <exception cref="IOException">The file exists but cannot be opened at the moment.</exception>
    /// <exception cref="UnauthorizedAccessException">No access to the file.</exception>
    public IReadOnlyList<Bookmark> Items => _items ??= Load();

    /// <summary>All folders in use, each once.</summary>
    public IReadOnlyList<string> GetFolders() => Items.Select(b => b.Folder).Where(f => f.Length > 0)
        .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(f => f, StringComparer.CurrentCultureIgnoreCase).ToList();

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
        // "work" and "Work" are the same folder
        var folder = NormalizeFolder(bookmark.Folder);
        folder = Items.Where(b => b != old).Select(b => b.Folder).FirstOrDefault(f => IsSame(f, folder)) ?? folder;
        bookmark = new Bookmark(bookmark.Name.Trim(), bookmark.Location.Trim(), folder);

        var items = Items.ToList();
        var index = old == null ? -1 : items.IndexOf(old);
        if (index < 0) items.Add(bookmark);
        else items[index] = bookmark;
        Write(items);
        return bookmark;
    }

    public void Delete(Bookmark bookmark) => Write(Items.Where(b => b != bookmark).ToList());

    /// <summary>Adds the bookmarks of another file, except those that exist in the same folder already.</summary>
    /// <returns>Number of added bookmarks</returns>
    /// <exception cref="FormatException">The text does not contain bookmarks.</exception>
    public int Import(string json)
    {
        var items = Items.ToList();
        var count = items.Count;
        foreach (var bookmark in Parse(json))
        {
            if (!items.Any(b => IsSameLocation(b.Location, bookmark.Location) && IsSame(b.Folder, bookmark.Folder)))
                items.Add(bookmark);
        }

        if (items.Count > count) Write(items);
        return items.Count - count;
    }

    /// <summary>Reads the own format (a flat list) and the tree of w4po/ExplorerTabUtility#131, exported or as stored.</summary>
    public static List<Bookmark> Parse(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json, ReadOptions);
            var items = new List<Bookmark>();
            Read(document.RootElement, "", items);
            return items;
        }
        catch (JsonException ex)
        {
            throw new FormatException(ex.Message, ex);
        }
    }

    public static string NormalizeFolder(string folder) =>
        string.Join("/", folder.Split('/', '\\').Select(part => part.Trim()).Where(part => part.Length > 0));

    private static void Read(JsonElement element, string folder, List<Bookmark> items)
    {
        if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray()) Read(item, folder, items);
        }
        else if (GetText(element, "Location") is { Length: > 0 } location)
        {
            var name = GetText(element, "Name");
            var ownFolder = GetText(element, "Folder") is { } path ? NormalizeFolder(path) : folder;
            items.Add(new Bookmark(string.IsNullOrWhiteSpace(name) ? location : name!, location, ownFolder));
        }
        else if (TryGetList(element, "Items", out var children))
        {
            // A "/" in the name of a folder does not separate folders there
            var name = GetText(element, "Id") == ImportedRootId ? "" : (GetText(element, "Name") ?? "").Replace('/', '-').Replace('\\', '-');
            Read(children, NormalizeFolder($"{folder}/{name}"), items);
        }
        else if (TryGetList(element, "Bookmarks", out var bookmarks))
        {
            Read(bookmarks, folder, items);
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

    private IReadOnlyList<Bookmark> Load()
    {
        if (TryRead(path, out var items)) return items;

        // Damaged: keep a copy, then use the last good version if there is one
        if (File.Exists(path) && new FileInfo(path).Length > 0)
            File.Copy(path, $"{path}.corrupt-{DateTime.Now:yyyyMMdd-HHmmss}", overwrite: true);

        return TryRead(_backupPath, out items) ? items : [];
    }

    private static bool TryRead(string file, out IReadOnlyList<Bookmark> items)
    {
        items = [];
        if (!File.Exists(file)) return false;

        try
        {
            items = Parse(File.ReadAllText(file));
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    private void Write(List<Bookmark> items)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);

        // Never truncate the file in place, the app may be ended while writing
        var tempPath = path + ".tmp";
        using (var stream = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            var bytes = new UTF8Encoding(false).GetBytes(JsonSerializer.Serialize(items, WriteOptions));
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

        _items = items;
    }

    private static bool IsSameLocation(string a, string b) => IsSame(a.TrimEnd('\\', '/'), b.TrimEnd('\\', '/'));
    private static bool IsSame(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    private static bool Contains(string text, string word) => text.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0;
}
