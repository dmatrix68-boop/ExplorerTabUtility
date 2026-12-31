using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using ExplorerTabUtility.Helpers;

namespace ExplorerTabUtility.UI.Views;

/// <summary>A folder in the tree of the bookmark manager.</summary>
/// <param name="path">Full folder of the bookmarks, empty for the root</param>
public sealed class BookmarkFolderNode(string path, string name, int count) : INotifyPropertyChanged
{
    private bool _isExpanded = true;
    private bool _isSelected;
    private bool _isEditing;
    private bool _isDropTarget;

    public event PropertyChangedEventHandler? PropertyChanged;

    public string Path { get; } = path;
    public string Name { get; } = name;
    public string Count { get; } = count == 0 ? "" : count.ToString();
    public List<BookmarkFolderNode> Children { get; } = [];

    public bool IsExpanded { get => _isExpanded; set => Set(ref _isExpanded, value); }
    public bool IsSelected { get => _isSelected; set => Set(ref _isSelected, value); }
    public bool IsEditing { get => _isEditing; set => Set(ref _isEditing, value); }
    public bool IsDropTarget { get => _isDropTarget; set => Set(ref _isDropTarget, value); }

    /// <summary>This folder and all below it.</summary>
    public IEnumerable<BookmarkFolderNode> All()
    {
        yield return this;
        foreach (var child in Children)
            foreach (var node in child.All())
                yield return node;
    }

    /// <param name="root">Node without a path, gets all folders</param>
    /// <param name="folders">Every folder including the parents of subfolders</param>
    /// <param name="counts">Bookmarks directly in a folder</param>
    public static void AddFolders(BookmarkFolderNode root, IEnumerable<string> folders, IReadOnlyDictionary<string, int> counts)
    {
        var nodes = new Dictionary<string, BookmarkFolderNode> { [""] = root };
        foreach (var folder in folders)
        {
            counts.TryGetValue(folder, out var count);
            nodes[folder] = new BookmarkFolderNode(folder, BookmarkStore.GetFolderName(folder), count);
        }

        foreach (var node in nodes.Values)
            if (node != root) nodes[BookmarkStore.GetParentFolder(node.Path)].Children.Add(node);
    }

    private void Set(ref bool field, bool value, [CallerMemberName] string? property = null)
    {
        if (field == value) return;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
    }
}
