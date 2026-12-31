using System;
using System.IO;
using System.Linq;
using ExplorerTabUtility.Helpers;

static class BookmarkStoreTests
{
    // As exported by w4po/ExplorerTabUtility#131
    private const string ExportedTree = """
        {"Items":[
          {"$type":"Folder","Items":[
            {"$type":"Bookmark","Location":"C:\\Work","Id":"11111111-0000-0000-0000-000000000000","Name":"Work"},
            {"$type":"Folder","Items":[
              {"$type":"Bookmark","Location":"D:\\Müller","Id":"22222222-0000-0000-0000-000000000000","Name":"Müller"},
              {"$type":"Folder","Items":[],"Id":"33333333-0000-0000-0000-000000000000","Name":"Empty"}
            ],"Id":"44444444-0000-0000-0000-000000000000","Name":"A/B"}
          ],"Id":"00000000-0000-0000-0000-000000000001","Name":"Bookmark bar"},
          {"$type":"Folder","Items":[
            {"$type":"Bookmark","Location":"::{20D04FE0-3AEA-1069-A2D8-08002B30309D}","Id":"55555555-0000-0000-0000-000000000000","Name":"This PC"}
          ],"Id":"00000000-0000-0000-0000-000000000002","Name":"Other bookmarks"}
        ],"Id":"00000000-0000-0000-0000-000000000000","Name":""}
        """;

    public static void Run()
    {
        var folder = Path.Combine(Path.GetTempPath(), "EtuBookmarkTests-" + Guid.NewGuid().ToString("N"));
        var path = Path.Combine(folder, "sub", "bookmarks.json");
        try
        {
            RunIn(path);
        }
        finally
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        }
    }

    private static void RunIn(string path)
    {
        var store = new BookmarkStore(path);
        Check(store.Items.Count == 0 && !File.Exists(path), "missing file is an empty list");

        var work = store.Save(new Bookmark(" Work ", @"C:\Work", @" Office \ Projects/ "));
        store.Save(new Bookmark("Umlaute äöü 书签", @"C:\Müller", "office/projects"));
        store.Save(new Bookmark("Downloads", @"C:\Users\Me\Downloads"));
        Check(work.Name == "Work" && work.Folder == "Office/Projects", "name and folder are cleaned up");
        Check(store.GetFolders().SequenceEqual(["Office", "Office/Projects"]), "folders ignore case and include their parents");
        Check(new BookmarkStore(path).Items.Select(b => (b.Name, b.Location, b.Folder))
            .SequenceEqual(store.Items.Select(b => (b.Name, b.Location, b.Folder))), "saved bookmarks are read again");

        Check(store.Search("proj MÜLL").Single().Location == @"C:\Müller", "search finds all words in any field");
        Check(store.Search("").First().Name == "Downloads", "bookmarks without folder come first");
        Check(store.Search("nothing").Count == 0 && store.FindByLocation(@"c:\work\") == work, "search without match, location ignores case");

        var renamed = store.Save(new Bookmark("Job", work.Location, "OFFICE"), work);
        Check(store.Items.Count == 3 && store.Items[0] == renamed && renamed.Folder == "Office", "editing replaces the bookmark");
        store.Delete(renamed);
        Check(new BookmarkStore(path).Items.Count == 2, "deleting is saved");

        CheckFolders(path + ".folders");
        CheckExport(path + ".export");

        // Import
        var imported = BookmarkStore.Parse(ExportedTree);
        Check(imported.Items.Select(b => $"{b.Folder}|{b.Name}").SequenceEqual(["|Work", "A-B|Müller", "Other bookmarks|This PC"]), "exported tree is read");
        var stored = BookmarkStore.Parse($$"""{"Bookmarks":[{{ExportedTree}}],"LastSaveFolders":[],"LastSaveFolderId":"00000000-0000-0000-0000-000000000000"}""");
        Check(imported.Folders.SequenceEqual(["A-B", "A-B/Empty", "Other bookmarks"]), "empty folders are read");
        Check(stored.Items.Count == 3, "stored tree is read");
        Check(store.Import(ExportedTree) == 3 && store.Import(ExportedTree) == 0, "importing twice adds nothing");
        Check(store.Import(File.ReadAllText(path)) == 0, "own format can be imported");
        foreach (var wrong in new[] { "", "{", "null", "5", "{}", "[1]", """{"Language":"de"}""", "[{\"Name\":\"x\"}]" })
        {
            CheckThrows<FormatException>(() => store.Import(wrong), $"'{wrong}' is rejected");
        }
        Check(new BookmarkStore(path).Items.Count == 5, "rejected files change nothing");

        // A damaged file must not cost bookmarks
        store.Save(new Bookmark("Last", @"C:\Last"));
        foreach (var damaged in new[] { "", "\0\0\0\0", "[{\"Name\":" })
        {
            File.WriteAllText(path, damaged);
            Check(new BookmarkStore(path).Items.Count == 5, "damaged file: backup is used");
        }
        Check(Directory.GetFiles(Path.GetDirectoryName(path), "*.corrupt-*").Length > 0, "damaged file is kept");
        new BookmarkStore(path).Save(new Bookmark("New", @"C:\New"));
        Check(new BookmarkStore(path).Items.Count == 6 && BookmarkStore.Parse(File.ReadAllText(path + ".bak")).Items.Count == 5,
            "saving after a damage keeps the good backup");

        // Neither may a file that cannot be used at the moment
        store = new BookmarkStore(path);
        Check(store.Items.Count == 6, "file is readable again");
        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            CheckThrows<IOException>(() => _ = new BookmarkStore(path).Items, "locked file is reported, not treated as empty");
            CheckThrows<IOException>(() => store.Save(new Bookmark("Lost", @"C:\Lost")), "failed saving is reported");
            Check(store.Items.Count == 6, "failed saving changes nothing");
        }
        store.Save(new Bookmark("Seven", @"C:\Seven"));
        Check(new BookmarkStore(path).Items.Count == 7, "saving works again afterwards");
        Console.WriteLine("PASS: bookmark storage, search, import, export and recovery");
    }

    private static void CheckFolders(string path)
    {
        // Format of the first version, without empty folders
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        File.WriteAllText(path, """[{"Name":"One","Location":"C:\\1","Folder":"A/B"},{"Name":"Two","Location":"C:\\2","Folder":""}]""");
        var store = new BookmarkStore(path);
        var changes = 0;
        store.Changed += () => changes++;
        var one = store.Items[0];

        store.AddFolder("C / D");
        Check(Folders() == "A|A/B|C|C/D" && changes == 1, "empty folder is saved");
        Check(store.Move([one], "c/d").Single().Folder == "C/D" && Folders() == "A|A/B|C|C/D", "moving keeps the empty folder");
        store.MoveFolder("C/D", "A/D");
        Check(Folders() == "A|A/B|A/D|C" && store.Items[0].Folder == "A/D", "folder is moved with its bookmarks");
        store.MoveFolder("A", "a");
        Check(Folders() == "a|a/B|a/D|C" && store.Items[0].Folder == "a/D", "only the case is changed");
        store.MoveFolder("a/D", "C");
        Check(Folders() == "a|a/B|C" && store.Items[0].Folder == "C", "folders are merged");
        store.AddFolder("Ab");
        store.DeleteFolder("a");
        Check(Folders() == "Ab|C" && store.Items.Count == 2, "similar names are not deleted");
        CheckThrows<ArgumentException>(() => store.MoveFolder("C", "C/X"), "folder cannot be moved into itself");
        CheckThrows<ArgumentException>(() => store.MoveFolder("C", ""), "folder needs a name");
        store.DeleteFolder("C");
        Check(store.Items.Single().Name == "Two", "folder is deleted with its bookmarks");
        Check(store.Add([new Bookmark("x", @"C:\2\"), new Bookmark("Three", @"C:\3", "New"), new Bookmark("3", @"c:\3", "new")]) == 1, "duplicates are not added");
        store.Delete(store.Items);
        Check(Folders() == "Ab|New" && BookmarkStore.Combine("New", @"a/b\c") == "New/a-b-c", "folders outlive their bookmarks");

        string Folders()
        {
            Check(new BookmarkStore(path).GetFolders().SequenceEqual(store.GetFolders()), "folders are read again");
            return string.Join("|", store.GetFolders());
        }
    }

    private static void CheckExport(string path)
    {
        var store = new BookmarkStore(path);
        store.Save(new Bookmark("Zeta", @"C:\Z", "Work"));
        store.Save(new Bookmark("Ärger 书签", @"\\server\share", "Work"));
        store.Save(new Bookmark("Deep", @"C:\D", "Work/Sub"));
        store.Save(new Bookmark("Other", @"C:\O", "Workshop"));
        store.Save(new Bookmark("Top", @"C:\T"));
        store.AddFolder("Work/Empty");
        Check(string.Join("|", store.GetBookmarks("work").Select(b => b.Name)) == "Ärger 书签|Zeta" && store.GetBookmarks("").Single().Name == "Top",
            "bookmarks directly in a folder");

        var file = path + ".all.json";
        Check(store.Export(file) == 5 && ImportNew(file, 5) == "Work|Work/Empty|Work/Sub|Workshop", "everything is exported");
        Check(store.Export(file, "Work") == 3 && ImportNew(file, 3) == "Work|Work/Empty|Work/Sub", "folder is exported with its subfolders, the file is replaced");
        Check(store.Export(file, "Work/Empty") == 0 && ImportNew(file, 0) == "Work|Work/Empty", "empty folder is exported");
        Check(store.Import(File.ReadAllText(file)) == 0, "own export adds nothing");

        var before = File.ReadAllText(path);
        foreach (var own in new[] { path, path.ToUpperInvariant(), path + ".bak", Path.Combine(Path.GetDirectoryName(path), ".", Path.GetFileName(path)) })
            CheckThrows<ArgumentException>(() => store.Export(own, "Work"), "bookmark file is not replaced by an export");
        Check(File.ReadAllText(path) == before, "exporting changes nothing");

        string ImportNew(string exported, int count)
        {
            var other = new BookmarkStore(path + ".other-" + Guid.NewGuid().ToString("N"));
            Check(other.Import(File.ReadAllText(exported)) == count, "export is imported completely");
            Check(other.Items.All(b => store.Items.Any(s => (s.Name, s.Location, s.Folder) == (b.Name, b.Location, b.Folder))), "import equals the export");
            return string.Join("|", other.GetFolders());
        }
    }

    private static void Check(bool condition, string name)
    {
        if (!condition) throw new Exception("FAIL: " + name);
    }

    private static void CheckThrows<T>(Action action, string name) where T : Exception
    {
        try { action(); }
        catch (T) { return; }
        throw new Exception("FAIL: " + name);
    }
}
