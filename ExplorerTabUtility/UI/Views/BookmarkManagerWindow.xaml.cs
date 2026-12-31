using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Threading.Tasks;
using System.Windows.Controls;
using System.Collections.Generic;
using System.Windows.Controls.Primitives;
using ExplorerTabUtility.Helpers;
using ExplorerTabUtility.Hooks;
using Keyboard = System.Windows.Input.Keyboard;

namespace ExplorerTabUtility.UI.Views;

// ReSharper disable once RedundantExtendsListEntry
/// <summary>Manages the bookmarks in a tree of folders, with drag and drop.</summary>
public partial class BookmarkManagerWindow : Window
{
    private const string DragFormat = "ExplorerTabUtility.Bookmarks";
    private static readonly TimeSpan ExpandDelay = TimeSpan.FromMilliseconds(700);
    private static BookmarkManagerWindow? _current;

    private readonly ExplorerWatcher _explorerWatcher;
    private readonly HashSet<string> _collapsed = new(StringComparer.OrdinalIgnoreCase);
    private BookmarkFolderNode _root = new("", "", 0);
    private string _folder = "";
    private bool _isUpdating;
    private bool _isOpening;

    // Drag and drop. The dragged item is a BookmarkFolderNode or a list of bookmarks of this window.
    private Point? _dragStart;
    private object? _dragCandidate;
    private object? _dragged;
    private Bookmark? _selectOnMouseUp;
    private BookmarkFolderNode? _dropTarget;
    private DateTime _dropTargetSince;

    private static BookmarkStore Store => BookmarkPopup.Store;

    private BookmarkManagerWindow(ExplorerWatcher explorerWatcher)
    {
        InitializeComponent();

        _explorerWatcher = explorerWatcher;
        Refresh();
        Store.Changed += Refresh;
        Closed += (_, _) =>
        {
            Store.Changed -= Refresh;
            _current = null;
        };
    }

    public static void Open(ExplorerWatcher explorerWatcher)
    {
        try
        {
            if (_current == null)
            {
                _current = new BookmarkManagerWindow(explorerWatcher);
                _current.Show();
            }

            if (_current.WindowState == WindowState.Minimized) _current.WindowState = WindowState.Normal;
            _current.Activate();
        }
        catch (Exception ex) when (BookmarkPopup.IsFileError(ex))
        {
            BookmarkPopup.ShowError(ex);
        }
    }

    #region Content

    private void Refresh()
    {
        var folders = Store.GetFolders();
        // The selected folder can be gone or spelled differently, then show its parent
        while (_folder.Length > 0 && !Store.FolderExists(_folder)) _folder = BookmarkStore.GetParentFolder(_folder);
        _folder = folders.FirstOrDefault(IsSelectedFolder) ?? "";

        foreach (var node in _root.All())
        {
            if (node.IsExpanded) _collapsed.Remove(node.Path);
            else _collapsed.Add(node.Path);
        }

        var counts = Store.Items.GroupBy(b => b.Folder).ToDictionary(g => g.Key, g => g.Count());
        counts.TryGetValue("", out var rootCount);
        _root = new BookmarkFolderNode("", Localizer.Get("HotKeyAction.BookmarkSearch"), rootCount);
        BookmarkFolderNode.AddFolders(_root, folders, counts);
        foreach (var node in _root.All())
        {
            // The selected folder must be visible
            node.IsExpanded = !_collapsed.Contains(node.Path) || (node.Path != _folder && BookmarkStore.IsWithin(_folder, node.Path));
            node.IsSelected = node.Path == _folder;
        }

        var hadFocus = FolderTree.IsKeyboardFocusWithin;
        _isUpdating = true; // The tree selects another item when its items are replaced
        FolderTree.ItemsSource = new[] { _root };
        FolderTree.UpdateLayout();
        _isUpdating = false;
        if (hadFocus) FocusFolder();

        UpdateList();
        return;

        bool IsSelectedFolder(string folder) => string.Equals(folder, _folder, StringComparison.OrdinalIgnoreCase);
    }

    private void UpdateList()
    {
        var bookmarks = Store.GetBookmarks(_folder);
        BookmarkList.ItemsSource = bookmarks;
        EmptyText.Visibility = bookmarks.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        UpdateButtons();
    }

    private void UpdateButtons()
    {
        var count = BookmarkList.SelectedItems.Count;
        BtnEdit.IsEnabled = count == 1 || (count == 0 && _folder.Length > 0);
        BtnDelete.IsEnabled = count > 0 || _folder.Length > 0;
        BtnOpenAll.IsEnabled = BookmarkList.Items.Count > 0 && !_isOpening;
        BtnExport.IsEnabled = Store.Items.Count > 0 || Store.GetFolders().Count > 0;
    }

    private BookmarkFolderNode SelectedNode => _root.All().First(n => n.Path == _folder);
    private List<Bookmark> SelectedBookmarks => BookmarkList.SelectedItems.Cast<Bookmark>().ToList();

    private void SelectFolder(string folder)
    {
        _folder = folder;
        Refresh();
    }

    private void SelectBookmarks(IEnumerable<Bookmark> bookmarks)
    {
        BookmarkList.UnselectAll();
        foreach (var bookmark in bookmarks.Where(b => b.Folder == _folder)) BookmarkList.SelectedItems.Add(bookmark);
        if (BookmarkList.SelectedItem != null) BookmarkList.ScrollIntoView(BookmarkList.SelectedItem);
    }

    private void FocusFolder()
    {
        ItemsControl? container = FolderTree;
        foreach (var node in _root.All().Where(n => BookmarkStore.IsWithin(_folder, n.Path)))
            container = container?.ItemContainerGenerator.ContainerFromItem(node) as ItemsControl;
        container?.Focus();
    }

    #endregion

    #region Actions

    private void Run(Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex) when (BookmarkPopup.IsFileError(ex) || ex is FormatException)
        {
            BookmarkPopup.ShowError(ex, this);
        }
    }

    private bool Ask(string question, string title) =>
        CustomMessageBox.Show(this, question, title, MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;

    private void AddFolder() => Run(() =>
    {
        var name = Localizer.Get("Bookmarks.NewFolder");
        var folder = BookmarkStore.Combine(_folder, name);
        for (var i = 2; Store.FolderExists(folder); i++) folder = BookmarkStore.Combine(_folder, $"{name} ({i})");

        Store.AddFolder(folder);
        SelectFolder(folder);
        SelectedNode.IsEditing = true;
    });

    private void EndRename(TextBox box, bool save)
    {
        if (box.DataContext is not BookmarkFolderNode { IsEditing: true } node) return;

        node.IsEditing = false; // First, the focus gets lost again below
        var hadFocus = box.IsKeyboardFocusWithin;
        var newFolder = BookmarkStore.Combine(BookmarkStore.GetParentFolder(node.Path), box.Text);
        if (save && !string.IsNullOrWhiteSpace(box.Text) && newFolder != node.Path) MoveFolder(node.Path, newFolder);
        if (hadFocus) FocusFolder();
    }

    private void MoveFolder(string folder, string newFolder) => Run(() =>
    {
        if (!string.Equals(folder, newFolder, StringComparison.OrdinalIgnoreCase) && Store.FolderExists(newFolder) &&
            !Ask(Localizer.Format("Bookmarks.Merge.Question", newFolder), Localizer.Get("Bookmarks.Merge"))) return;

        Store.MoveFolder(folder, newFolder);
        SelectFolder(newFolder);
    });

    private void DeleteFolder() => Run(() =>
    {
        if (_folder.Length == 0) return;

        var count = Store.Items.Count(b => BookmarkStore.IsWithin(b.Folder, _folder));
        if (Ask(Localizer.Format("Bookmarks.DeleteFolder.Question", _folder, count), Localizer.Get("Bookmarks.DeleteFolder")))
            Store.DeleteFolder(_folder);
    });

    private void DeleteBookmarks() => Run(() =>
    {
        var bookmarks = SelectedBookmarks;
        if (bookmarks.Count == 0) return;

        var question = bookmarks.Count == 1
            ? Localizer.Format("Bookmarks.Delete.Question", bookmarks[0].Name)
            : Localizer.Format("Bookmarks.DeleteMany.Question", bookmarks.Count);
        if (Ask(question, Localizer.Get("Bookmarks.Delete"))) Store.Delete(bookmarks);
    });

    private void EditBookmark()
    {
        if (SelectedBookmarks is { Count: 1 } selected && BookmarkEditWindow.ShowDialog(selected[0], this) is { } saved)
            SelectBookmarks([saved]);
    }

    private void OpenBookmarks()
    {
        var bookmarks = SelectedBookmarks;
        if (bookmarks.Count == 1) _ = BookmarkPopup.OpenAsync(_explorerWatcher, 0, bookmarks[0].Location, Keyboard.Modifiers);
        else if (bookmarks.Count > 1) _ = OpenAllAsync(Store.GetBookmarks(_folder).Where(bookmarks.Contains).ToList());
    }

    private async Task OpenAllAsync(IReadOnlyCollection<Bookmark> bookmarks)
    {
        if (_isOpening) return; // Their tabs would get mixed

        _isOpening = true;
        UpdateButtons();
        try
        {
            await BookmarkPopup.OpenAllAsync(_explorerWatcher, 0, bookmarks, Keyboard.Modifiers, this);
        }
        finally
        {
            Dispatcher.Invoke(() =>
            {
                _isOpening = false;
                UpdateButtons();
            });
        }
    }

    private void BtnNewFolder_Click(object sender, RoutedEventArgs e) => AddFolder();

    private void BtnAdd_Click(object sender, RoutedEventArgs e)
    {
        if (BookmarkEditWindow.ShowDialog("", "", this, folder: _folder) is not { } saved) return;
        SelectFolder(saved.Folder);
        SelectBookmarks([saved]);
    }

    // The buttons are for the selected bookmarks, without any for the folder
    private void BtnEdit_Click(object sender, RoutedEventArgs e)
    {
        if (BookmarkList.SelectedItems.Count > 0) EditBookmark();
        else if (_folder.Length > 0) SelectedNode.IsEditing = true;
    }

    private void BtnDelete_Click(object sender, RoutedEventArgs e)
    {
        if (BookmarkList.SelectedItems.Count > 0) DeleteBookmarks();
        else DeleteFolder();
    }

    private void BtnOpenAll_Click(object sender, RoutedEventArgs e) => _ = OpenAllAsync(Store.GetBookmarks(_folder));

    private void BtnImport_Click(object sender, RoutedEventArgs e) => Run(() => BookmarkPopup.Import(this));

    private void BtnExport_Click(object sender, RoutedEventArgs e) => Run(() => BookmarkPopup.Export(_folder, this));

    #endregion

    #region Events

    private void FolderTree_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        if (_isUpdating || e.NewValue is not BookmarkFolderNode node || node.Path == _folder) return;
        _folder = node.Path;
        UpdateList();
    }

    // Shows what the buttons are for
    private void FolderTree_GotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e) => BookmarkList.UnselectAll();

    private void BookmarkList_SelectionChanged(object sender, SelectionChangedEventArgs e) => UpdateButtons();

    private void FolderTree_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.OriginalSource is TextBox) return;

        if (e.Key == Key.F2 && _folder.Length > 0) SelectedNode.IsEditing = true;
        else if (e.Key == Key.Delete) DeleteFolder();
        else return;
        e.Handled = true;
    }

    private void BookmarkList_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.F2) EditBookmark();
        else if (e.Key == Key.Delete) DeleteBookmarks();
        else if (e.Key == Key.Enter) OpenBookmarks();
        else return;
        e.Handled = true;
    }

    private void BookmarkItem_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left) return;
        ResetDrag();
        OpenBookmarks();
    }

    private void NameBox_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is not true) return;
        var box = (TextBox)sender;
        box.Text = ((BookmarkFolderNode)box.DataContext).Name;
        Dispatcher.BeginInvoke(() =>
        {
            box.Focus();
            box.SelectAll();
        });
    }

    private void NameBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Enter or Key.Escape)) return;
        e.Handled = true;
        EndRename((TextBox)sender, e.Key == Key.Enter);
    }

    private void NameBox_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        // Its context menu takes the focus too
        if (e.NewFocus is not (MenuItem or System.Windows.Controls.ContextMenu)) EndRename((TextBox)sender, true);
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) => DragMove();
    private void BtnClose_Click(object sender, RoutedEventArgs e) => Close();

    #endregion

    #region Drag and drop

    private void Pane_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        ResetDrag();
        if (e.ClickCount > 1) return;

        var source = e.OriginalSource as DependencyObject;
        if (FindParent<ScrollBar>(source) != null || FindParent<ToggleButton>(source) != null || FindParent<TextBox>(source) != null) return;

        if (FindParent<TreeViewItem>(source)?.DataContext is BookmarkFolderNode { Path.Length: > 0 } node)
        {
            _dragCandidate = node;
        }
        else if (FindParent<ListBoxItem>(source) is { DataContext: Bookmark bookmark } item)
        {
            _dragCandidate = bookmark;

            // Would select only this one, but all selected ones can be dragged
            if (item.IsSelected && BookmarkList.SelectedItems.Count > 1 && Keyboard.Modifiers == ModifierKeys.None)
            {
                _selectOnMouseUp = bookmark;
                item.Focus();
                e.Handled = true;
            }
        }

        if (_dragCandidate != null) _dragStart = e.GetPosition(this);
    }

    private void Pane_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_selectOnMouseUp != null) SelectBookmarks([_selectOnMouseUp]);
        ResetDrag();
    }

    private void Pane_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (_dragStart is not { } start || e.LeftButton != MouseButtonState.Pressed) return;

        var distance = e.GetPosition(this) - start;
        if (Math.Abs(distance.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(distance.Y) < SystemParameters.MinimumVerticalDragDistance) return;

        _dragged = _dragCandidate;
        if (_dragCandidate is Bookmark bookmark)
        {
            var selected = SelectedBookmarks;
            _dragged = selected.Contains(bookmark) ? selected : new List<Bookmark> { bookmark };
        }
        ResetDrag();

        try
        {
            DragDrop.DoDragDrop((DependencyObject)sender, new DataObject(DragFormat, ""), DragDropEffects.Move);
        }
        finally
        {
            _dragged = null;
            SetDropTarget(null);
        }
    }

    private void ResetDrag()
    {
        _dragStart = null;
        _dragCandidate = null;
        _selectOnMouseUp = null;
    }

    private void Window_DragOver(object sender, DragEventArgs e)
    {
        var node = FindParent<TreeViewItem>(e.OriginalSource as DependencyObject)?.DataContext as BookmarkFolderNode;
        e.Effects = GetEffect(e, node?.Path ?? GetListFolder(e));
        e.Handled = true;

        SetDropTarget(e.Effects == DragDropEffects.None ? null : node);
        if (node is { IsExpanded: false }) ExpandAfterDelay(node);
        ScrollAtEdge(e);
    }

    private void Window_DragLeave(object sender, DragEventArgs e) => SetDropTarget(null);

    private void Window_Drop(object sender, DragEventArgs e)
    {
        var folder = (FindParent<TreeViewItem>(e.OriginalSource as DependencyObject)?.DataContext as BookmarkFolderNode)?.Path ?? GetListFolder(e);
        e.Effects = GetEffect(e, folder);
        e.Handled = true;
        SetDropTarget(null);
        if (folder == null || e.Effects == DragDropEffects.None) return;

        // Later, the source of the drag waits until this method returns
        var dragged = _dragged;
        var files = dragged == null ? e.Data.GetData(DataFormats.FileDrop) as string[] : null;
        Dispatcher.BeginInvoke(() =>
        {
            if (dragged is BookmarkFolderNode node) MoveFolder(node.Path, BookmarkStore.Combine(folder, node.Name));
            else if (dragged is List<Bookmark> bookmarks) Run(() => Store.Move(bookmarks, folder));
            else if (files != null) AddFolders(files, folder);
        });
    }

    /// <returns>The shown folder if the mouse is over the bookmarks</returns>
    private string? GetListFolder(DragEventArgs e)
    {
        var position = e.GetPosition(BookmarkList);
        return new Rect(BookmarkList.RenderSize).Contains(position) ? _folder : null;
    }

    private DragDropEffects GetEffect(DragEventArgs e, string? folder)
    {
        if (folder == null) return DragDropEffects.None;

        var canMove = _dragged switch
        {
            BookmarkFolderNode node => !BookmarkStore.IsWithin(folder, node.Path) && BookmarkStore.GetParentFolder(node.Path) != folder,
            List<Bookmark> bookmarks => bookmarks.Any(b => b.Folder != folder),
            _ => false
        };
        if (_dragged != null) return canMove ? DragDropEffects.Move : DragDropEffects.None;

        // Folders from File Explorer. Never "Move", it would delete them.
        if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return DragDropEffects.None;
        return e.AllowedEffects.HasFlag(DragDropEffects.Link) ? DragDropEffects.Link : e.AllowedEffects & DragDropEffects.Copy;
    }

    private void AddFolders(string[] paths, string folder) => Run(() =>
    {
        var bookmarks = paths.Where(Directory.Exists).Select(path =>
        {
            var name = Path.GetFileName(path.TrimEnd('\\'));
            return new Bookmark(name.Length > 0 ? name : path, path, folder);
        }).ToList();

        if (bookmarks.Count == 0)
        {
            CustomMessageBox.Show(this, Localizer.Get("Bookmarks.OnlyFolders"), Localizer.Get("Bookmarks.Add"), icon: MessageBoxImage.Information);
            return;
        }

        Store.Add(bookmarks);
        SelectFolder(folder);
        SelectBookmarks(Store.Items.Where(b => bookmarks.Any(n => string.Equals(n.Location, b.Location, StringComparison.OrdinalIgnoreCase))));
        Activate();
    });

    private void SetDropTarget(BookmarkFolderNode? node)
    {
        if (_dropTarget != null && _dropTarget != node) _dropTarget.IsDropTarget = false;
        if (_dropTarget != node) _dropTargetSince = DateTime.UtcNow;
        _dropTarget = node;
        if (node != null) node.IsDropTarget = true;
    }

    private void ExpandAfterDelay(BookmarkFolderNode node)
    {
        if (_dropTarget == node && DateTime.UtcNow - _dropTargetSince > ExpandDelay) node.IsExpanded = true;
    }

    private void ScrollAtEdge(DragEventArgs e)
    {
        if (FolderTree.Template.FindName("FolderScroll", FolderTree) is not ScrollViewer viewer) return;

        const int edge = 20;
        var position = e.GetPosition(viewer);
        if (position.X < 0 || position.X > viewer.ActualWidth) return;
        if (position.Y >= 0 && position.Y < edge) viewer.LineUp();
        else if (position.Y <= viewer.ActualHeight && position.Y > viewer.ActualHeight - edge) viewer.LineDown();
    }

    private static T? FindParent<T>(DependencyObject? element) where T : DependencyObject
    {
        while (element is not (null or T))
            element = element is Visual ? VisualTreeHelper.GetParent(element) : LogicalTreeHelper.GetParent(element);
        return element as T;
    }

    #endregion
}
