using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Windows;
using System.Threading;
using System.Windows.Input;
using System.Windows.Media;
using System.Threading.Tasks;
using System.Windows.Controls;
using System.Collections.Generic;
using System.Windows.Controls.Primitives;
using System.Runtime.InteropServices;
using ExplorerTabUtility.Helpers;
using ExplorerTabUtility.Hooks;
using ExplorerTabUtility.Managers;
using Keyboard = System.Windows.Input.Keyboard;

namespace ExplorerTabUtility.UI.Views;

// ReSharper disable once RedundantExtendsListEntry
/// <summary>Manages the bookmarks in a tree of folders, with drag and drop.</summary>
public partial class BookmarkManagerWindow : Window
{
    private const string BookmarkFormat = "ExplorerTabUtility.Bookmarks";
    private const int ClipboardInUse = unchecked((int)0x800401D0); // CLIPBRD_E_CANT_OPEN
    private static readonly TimeSpan ExpandDelay = TimeSpan.FromMilliseconds(700);
    private static BookmarkManagerWindow? _current;

    private readonly ExplorerWatcher _explorerWatcher;
    private readonly HashSet<string> _collapsed = new(StringComparer.OrdinalIgnoreCase);
    private BookmarkFolderNode _root = new("", "", 0);
    private string _folder = "";
    private bool _isUpdating;
    private bool _isOpening;
    private string? _copiedJson;

    // Drag and drop. The dragged item is a BookmarkFolderNode or a list of bookmarks of this window.
    private Point? _dragStart;
    private object? _dragCandidate;
    private object? _dragged;
    private Bookmark? _selectOnMouseUp;
    private BookmarkFolderNode? _dropTarget;
    private DateTime _dropTargetSince;

    public static readonly DependencyProperty CutContentProperty =
        DependencyProperty.Register(nameof(CutContent), typeof(object), typeof(BookmarkManagerWindow));

    /// <summary>What the next paste moves: a list of bookmarks, the full name of a folder or nothing.</summary>
    public object? CutContent
    {
        get => GetValue(CutContentProperty);
        private set => SetValue(CutContentProperty, value);
    }

    private static BookmarkStore Store => BookmarkPopup.Store;

    private BookmarkManagerWindow(ExplorerWatcher explorerWatcher)
    {
        InitializeComponent();

        _explorerWatcher = explorerWatcher;
        Refresh();
        Store.Changed += Refresh;
        Activated += (_, _) =>
        {
            if (!IsCutPending) CutContent = null; // Something else was copied in the meantime
        };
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
        BtnSort.IsEnabled = !Store.IsSortedByName(_folder);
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

    /// <summary>Selects bookmarks and gives them the focus, new items do not have it.</summary>
    private void FocusBookmarks(IReadOnlyList<Bookmark> bookmarks)
    {
        if (bookmarks.Count == 0) return;

        // First, because it selects only this one
        BookmarkList.UpdateLayout();
        BookmarkList.ScrollIntoView(bookmarks[0]);
        (BookmarkList.ItemContainerGenerator.ContainerFromItem(bookmarks[0]) as ListBoxItem)?.Focus();
        SelectBookmarks(bookmarks);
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
        catch (Exception ex) when (BookmarkPopup.IsFileError(ex) || ex is FormatException or ExternalException) // Clipboard in use
        {
            BookmarkPopup.ShowError(ex, this);
        }
    }

    private bool Ask(string question, string title) =>
        CustomMessageBox.Show(this, question, title, MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;

    private void AddFolder() => Run(() =>
    {
        var folder = Store.GetFreeFolder(_folder, Localizer.Get("Bookmarks.NewFolder"));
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

    private void MoveFolder(string folder, string newFolder, int? index = null) => Run(() =>
    {
        if (!string.Equals(folder, newFolder, StringComparison.OrdinalIgnoreCase) && Store.FolderExists(newFolder) &&
            !Ask(Localizer.Format("Bookmarks.Merge.Question", newFolder), Localizer.Get("Bookmarks.Merge"))) return;

        Store.MoveFolder(folder, newFolder, index);
        SelectFolder(newFolder);
    });

    private void MoveBookmarksBy(int step) => Run(() => FocusBookmarks(Store.MoveBy(SelectedBookmarks, step)));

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

    private void BtnSort_Click(object sender, RoutedEventArgs e) => Run(() =>
    {
        if (Ask(Localizer.Format("Bookmarks.Sort.Question", SelectedNode.Name), Localizer.Get("Bookmarks.Sort"))) Store.SortByName(_folder);
    });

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

        if (GetMoveStep(e) is { } step) Run(() => Store.MoveFolderBy(_folder, step));
        else if (e.Key == Key.F2 && _folder.Length > 0) SelectedNode.IsEditing = true;
        else if (e.Key == Key.Delete) DeleteFolder();
        else if (e.Key == Key.Escape && CutContent != null) EndCut();
        else return;
        e.Handled = true;
    }

    private void BookmarkList_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (GetMoveStep(e) is { } step) MoveBookmarksBy(step);
        else if (e.Key == Key.F2) EditBookmark();
        else if (e.Key == Key.Delete) DeleteBookmarks();
        else if (e.Key == Key.Enter) OpenBookmarks();
        else if (e.Key == Key.Escape && CutContent != null) EndCut();
        else return;
        e.Handled = true;
    }

    /// <returns>-1 for Alt+Up, 1 for Alt+Down</returns>
    private static int? GetMoveStep(KeyEventArgs e) => Keyboard.Modifiers != ModifierKeys.Alt ? null : e.SystemKey switch
    {
        Key.Up => -1,
        Key.Down => 1,
        _ => null
    };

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

    #region Clipboard and context menus

    // The commands are for the selected bookmarks in the list and for the selected folder in the tree
    private void Copy_CanExecute(object sender, CanExecuteRoutedEventArgs e)
    {
        e.CanExecute = sender == BookmarkList ? BookmarkList.SelectedItems.Count > 0 : _folder.Length > 0;
        e.Handled = true;
    }

    private void Cut_Executed(object sender, ExecutedRoutedEventArgs e) => Copy(sender, isCut: true);
    private void Copy_Executed(object sender, ExecutedRoutedEventArgs e) => Copy(sender, isCut: false);

    private void Copy(object pane, bool isCut) => Run(() =>
    {
        // In the shown order, not in the one they were selected
        var selected = SelectedBookmarks;
        var bookmarks = Store.GetBookmarks(_folder).Where(selected.Contains).ToList();
        var content = pane == BookmarkList ? BookmarkStore.Copy(bookmarks) : Store.Copy(_folder);

        // Other apps get the paths
        var json = BookmarkStore.ToJson(content);
        var paths = string.Join(Environment.NewLine, content.Items.Select(b => b.Location));
        var data = new Dictionary<uint, byte[]> { [(uint)DataFormats.GetDataFormat(BookmarkFormat).Id] = Encoding.UTF8.GetBytes(json) };
        if (paths.Length > 0) data[(uint)DataFormats.GetDataFormat(DataFormats.UnicodeText).Id] = Encoding.Unicode.GetBytes(paths + '\0');

        // Not with the WPF clipboard: it blocks if another app, such as the clipboard history, reads the data at once
        for (var i = 0; !ClipboardManager.SetClipboardData(data); i++)
        {
            if (i == 10) Marshal.ThrowExceptionForHR(ClipboardInUse);
            Thread.Sleep(50);
        }

        _copiedJson = json;
        CutContent = !isCut ? null : pane == BookmarkList ? bookmarks : _folder;
    });

    private static string? GetCopiedJson()
    {
        try
        {
            return Clipboard.GetDataObject()?.GetData(BookmarkFormat) is MemoryStream stream
                ? Encoding.UTF8.GetString(stream.ToArray()).TrimEnd('\0')
                : null;
        }
        catch (ExternalException)
        {
            return null; // In use by another app
        }
    }

    private bool IsCutPending => CutContent != null && GetCopiedJson() == _copiedJson;

    private void EndCut()
    {
        try
        {
            if (IsCutPending) Clipboard.Clear();
        }
        catch (ExternalException)
        {
            // In use by another app. Pasting again would only add a copy.
        }
        CutContent = null;
    }

    private void Paste_CanExecute(object sender, CanExecuteRoutedEventArgs e)
    {
        e.Handled = true;
        try
        {
            e.CanExecute = IsCutPending
                ? CutContent is not string folder || !BookmarkStore.IsWithin(_folder, folder)
                : Clipboard.ContainsData(BookmarkFormat) || Clipboard.ContainsFileDropList();
        }
        catch (ExternalException)
        {
            e.CanExecute = false;
        }
    }

    private void Paste_Executed(object sender, ExecutedRoutedEventArgs e) => Run(() =>
    {
        var isCut = IsCutPending;
        var index = sender == BookmarkList ? GetPasteIndex(isCut ? CutContent as List<Bookmark> : null) : null;

        if (isCut) PasteCut(index);
        else if (GetCopiedJson() is { } json)
        {
            var content = BookmarkStore.Parse(json);
            if (content.Folders.Count > 0) SelectFolder(Store.Paste(content, _folder));
            else ShowPasted(AddBookmarks(content.Items.Select(b => new Bookmark(b.Name, b.Location, _folder)).ToList(), _folder, index));
        }
        // Folders from File Explorer, always as bookmarks and never moved
        else if (Clipboard.ContainsFileDropList()) AddFolders(Clipboard.GetFileDropList().Cast<string>().ToArray(), _folder, index);
        return;

        void ShowPasted(IReadOnlyList<Bookmark> bookmarks)
        {
            if (sender == BookmarkList) FocusBookmarks(bookmarks);
            else SelectBookmarks(bookmarks);
        }

        void PasteCut(int? position)
        {
            if (CutContent is string folder)
            {
                var newFolder = BookmarkStore.Combine(_folder, BookmarkStore.GetFolderName(folder));
                if (newFolder == folder) EndCut();
                else MoveFolder(folder, newFolder);
                if (!Store.FolderExists(folder)) EndCut(); // Otherwise the user did not want to merge them
            }
            else
            {
                var moved = Store.Move((List<Bookmark>)CutContent!, _folder, position);
                EndCut();
                ShowPasted(moved);
            }
        }
    });

    /// <returns>Position after the last selected bookmark among those that are not moved, null for the end</returns>
    private int? GetPasteIndex(List<Bookmark>? moved)
    {
        var selected = SelectedBookmarks;
        if (selected.Count == 0) return null;

        var bookmarks = Store.GetBookmarks(_folder).ToList();
        return bookmarks.Take(bookmarks.FindLastIndex(selected.Contains) + 1).Count(b => moved?.Contains(b) != true);
    }

    /// <summary>Without a selected bookmark, new ones are pasted at the end.</summary>
    private void FocusEmptyArea()
    {
        BookmarkList.UnselectAll();
        BookmarkList.Focus();
    }

    // Selects what the menu is for, the list does it for its items
    private void Pane_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        var source = e.OriginalSource as DependencyObject;
        if (FindParent<TextBox>(source) != null || FindParent<ScrollBar>(source) != null) return;

        if (sender == FolderTree) FindParent<TreeViewItem>(source)?.Focus();
        else if (FindParent<ListBoxItem>(source) == null) FocusEmptyArea();
    }

    private void Pane_ContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        var source = e.OriginalSource as DependencyObject;
        if (FindParent<TextBox>(source) != null) return; // Has its own menu

        e.Handled = true;
        if (FindParent<ScrollBar>(source) != null) return;

        // A new one each time, it always has the current language and colors
        var menu = new ContextMenu { Style = (Style)FindResource("TextBoxContextMenuStyle"), PlacementTarget = (UIElement)sender };
        if (e.CursorLeft < 0 && source is UIElement element)
        {
            // Opened with the keyboard
            menu.PlacementTarget = element;
            menu.Placement = PlacementMode.Relative;
            menu.HorizontalOffset = 40;
            menu.VerticalOffset = 20;
        }

        var hasBookmarks = BookmarkList.SelectedItems.Count > 0;
        if (sender == BookmarkList)
        {
            Add(Localizer.Get("HotKeyAction.Open"), "\uE8A7", OpenBookmarks, hasBookmarks);
            AddClipboardCommands();
            Add(Localizer.Get("Bookmarks.Edit"), "\uE104", EditBookmark, BookmarkList.SelectedItems.Count == 1);
            Add(Localizer.Get("Bookmarks.Delete"), "\uE107", DeleteBookmarks, hasBookmarks);
        }
        else
        {
            Add(Localizer.Get("Bookmarks.OpenAll"), "\uE8A7", () => _ = OpenAllAsync(Store.GetBookmarks(_folder)), BtnOpenAll.IsEnabled);
            Add(Localizer.Get("Bookmarks.NewFolder"), "\uE8F4", AddFolder, true);
            AddClipboardCommands();
            Add(Localizer.Get("Bookmarks.RenameFolder"), "\uE104", () => SelectedNode.IsEditing = true, _folder.Length > 0);
            Add(Localizer.Get("Bookmarks.DeleteFolder"), "\uE107", DeleteFolder, _folder.Length > 0);
        }
        menu.IsOpen = true;
        return;

        void AddClipboardCommands()
        {
            menu.Items.Add(new Separator { Style = (Style)FindResource("TextBoxContextMenuSeparatorStyle") });
            AddCommand(Localizer.Get("Edit.Cut"), "\uE8C6", ApplicationCommands.Cut);
            AddCommand(Localizer.Get("Edit.Copy"), "\uE8C8", ApplicationCommands.Copy);
            AddCommand(Localizer.Get("Edit.Paste"), "\uE77F", ApplicationCommands.Paste);
            menu.Items.Add(new Separator { Style = (Style)FindResource("TextBoxContextMenuSeparatorStyle") });
        }

        void AddCommand(string text, string icon, ICommand command)
        {
            var item = AddItem(text, icon);
            item.CommandTarget = (IInputElement)sender;
            item.Command = command;
        }

        void Add(string text, string icon, Action action, bool isEnabled)
        {
            var item = AddItem(text, icon);
            item.IsEnabled = isEnabled;
            item.Click += (_, _) => action();
        }

        MenuItem AddItem(string text, string icon)
        {
            var item = new MenuItem
            {
                Style = (Style)FindResource("TextBoxContextMenuItemStyle"),
                Header = text,
                Icon = new TextBlock { Text = icon, FontSize = 14 }
            };
            menu.Items.Add(item);
            return item;
        }
    }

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

        else if (sender == BookmarkList) FocusEmptyArea();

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
            DragDrop.DoDragDrop((DependencyObject)sender, new DataObject(BookmarkFormat, ""), DragDropEffects.Move);
        }
        finally
        {
            _dragged = null;
            ShowDropPlace(null);
        }
    }

    private void ResetDrag()
    {
        _dragStart = null;
        _dragCandidate = null;
        _selectOnMouseUp = null;
    }

    // Also when the mouse enters another element, otherwise the line would flicker
    private void Window_DragOver(object sender, DragEventArgs e)
    {
        var place = GetDropPlace(e);
        e.Effects = GetEffect(e, place);
        e.Handled = true;

        ShowDropPlace(e.Effects == DragDropEffects.None ? null : place);
        if (place?.Node is { IsExpanded: false } node) ExpandAfterDelay(node);
        ScrollAtEdge(e);
    }

    private void Window_DragLeave(object sender, DragEventArgs e) => ShowDropPlace(null);

    private void Window_Drop(object sender, DragEventArgs e)
    {
        var place = GetDropPlace(e);
        e.Effects = GetEffect(e, place);
        e.Handled = true;
        ShowDropPlace(null);
        if (place == null || e.Effects == DragDropEffects.None) return;

        // Later, the source of the drag waits until this method returns
        var dragged = _dragged;
        var files = dragged == null ? e.Data.GetData(DataFormats.FileDrop) as string[] : null;
        Dispatcher.BeginInvoke(() =>
        {
            if (dragged is BookmarkFolderNode node) MoveFolder(node.Path, BookmarkStore.Combine(place.Folder, node.Name), place.Index);
            else if (dragged is List<Bookmark> bookmarks) Run(() => SelectBookmarks(Store.Move(bookmarks, place.Folder, place.Index)));
            else if (files != null) AddFolders(files, place.Folder, place.Index);
        });
    }

    /// <param name="folder">Folder that gets the dragged items</param>
    /// <param name="index">Position among the entries that are not dragged, by default at the end</param>
    /// <param name="node">Set to highlight the folder instead of a position</param>
    /// <param name="line">Where to show the position, relative to <see cref="DropLineArea"/></param>
    private sealed class DropPlace(string folder, int? index = null, BookmarkFolderNode? node = null, Rect? line = null)
    {
        public string Folder { get; } = folder;
        public int? Index { get; } = index;
        public BookmarkFolderNode? Node { get; } = node;
        public Rect? Line { get; } = line;
    }

    private DropPlace? GetDropPlace(DragEventArgs e)
    {
        var source = e.OriginalSource as DependencyObject;
        if (FindParent<TreeViewItem>(source) is { DataContext: BookmarkFolderNode node } treeItem) return GetTreePlace(e, treeItem, node);
        if (!new Rect(BookmarkList.RenderSize).Contains(e.GetPosition(BookmarkList))) return null;

        // Folders are not shown in the list
        return _dragged is BookmarkFolderNode ? new DropPlace(_folder) : GetListPlace(e, FindParent<ListBoxItem>(source));
    }

    private DropPlace GetTreePlace(DragEventArgs e, TreeViewItem item, BookmarkFolderNode node)
    {
        // At the edges folders get between others, everything else gets into the folder
        if (_dragged is not BookmarkFolderNode dragged || node.Path.Length == 0 ||
            item.Template.FindName("Border", item) is not FrameworkElement header) return new DropPlace(node.Path, node: node);

        var y = e.GetPosition(header).Y;
        var isBefore = y < header.ActualHeight / 4;
        if (!isBefore && y <= header.ActualHeight * 3 / 4) return new DropPlace(node.Path, node: node);

        var line = GetLine(header, isBefore);
        if (!isBefore && node is { IsExpanded: true, Children.Count: > 0 }) return new DropPlace(node.Path, 0, line: line);

        var parent = BookmarkStore.GetParentFolder(node.Path);
        var index = Store.GetSubfolders(parent).Where(f => f != dragged.Path).TakeWhile(f => f != node.Path).Count();
        return new DropPlace(parent, isBefore || node == dragged ? index : index + 1, line: line);
    }

    private DropPlace GetListPlace(DragEventArgs e, ListBoxItem? item)
    {
        var bookmarks = BookmarkList.Items.Cast<Bookmark>().ToList();
        var index = bookmarks.Count;
        Rect? line = null;

        // Below the last one counts as after it
        var isBefore = item != null && e.GetPosition(item).Y < item.ActualHeight / 2;
        if (item != null) index = bookmarks.IndexOf((Bookmark)item.DataContext) + (isBefore ? 0 : 1);
        else if (index > 0) item = BookmarkList.ItemContainerGenerator.ContainerFromIndex(index - 1) as ListBoxItem;
        if (item != null) line = GetLine(item, isBefore);

        var dragged = _dragged as List<Bookmark>;
        return new DropPlace(_folder, bookmarks.Take(index).Count(b => dragged?.Contains(b) != true), line: line);
    }

    private Rect GetLine(FrameworkElement element, bool isBefore) =>
        new(element.TranslatePoint(new Point(0, isBefore ? 0 : element.ActualHeight), DropLineArea), new Size(element.ActualWidth, 0));

    private DragDropEffects GetEffect(DragEventArgs e, DropPlace? place)
    {
        if (place == null) return DragDropEffects.None;

        if (_dragged != null)
        {
            var canMove = _dragged is BookmarkFolderNode node ? CanMove(node, place) : CanMove((List<Bookmark>)_dragged, place);
            return canMove ? DragDropEffects.Move : DragDropEffects.None;
        }

        // Folders from File Explorer. Never "Move", it would delete them.
        if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return DragDropEffects.None;
        return e.AllowedEffects.HasFlag(DragDropEffects.Link) ? DragDropEffects.Link : e.AllowedEffects & DragDropEffects.Copy;
    }

    private static bool CanMove(BookmarkFolderNode node, DropPlace place)
    {
        if (BookmarkStore.IsWithin(place.Folder, node.Path)) return false;
        if (BookmarkStore.GetParentFolder(node.Path) != place.Folder) return true;
        return place.Index != null && place.Index != Store.GetSubfolders(place.Folder).ToList().IndexOf(node.Path);
    }

    private static bool CanMove(List<Bookmark> bookmarks, DropPlace place)
    {
        if (bookmarks.Any(b => b.Folder != place.Folder)) return true;
        if (place.Index is not { } index) return false;

        // Not if they are next to each other at this position already
        return !Store.GetBookmarks(place.Folder).Skip(index).Take(bookmarks.Count).All(bookmarks.Contains);
    }

    private void AddFolders(string[] paths, string folder, int? index) => Run(() =>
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

        FocusBookmarks(AddBookmarks(bookmarks, folder, index));
        Activate();
    });

    /// <returns>The bookmarks as they were saved, including those that were there already</returns>
    private List<Bookmark> AddBookmarks(IReadOnlyCollection<Bookmark> bookmarks, string folder, int? index)
    {
        Store.Add(bookmarks, index);
        SelectFolder(folder);
        return Store.GetBookmarks(folder)
            .Where(b => bookmarks.Any(n => string.Equals(n.Location, b.Location, StringComparison.OrdinalIgnoreCase))).ToList();
    }

    private void ShowDropPlace(DropPlace? place)
    {
        SetDropTarget(place?.Node);
        DropLine.Visibility = place?.Line == null ? Visibility.Collapsed : Visibility.Visible;
        if (place?.Line is not { } line) return;

        DropLine.Width = line.Width;
        Canvas.SetLeft(DropLine, line.X);
        Canvas.SetTop(DropLine, line.Y - DropLine.Height / 2);
    }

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
        ScrollAtEdge(FolderTree.Template.FindName("FolderScroll", FolderTree) as ScrollViewer, e);
        ScrollAtEdge(BookmarkList.Template.FindName("ListScroll", BookmarkList) as ScrollViewer, e);
    }

    private static void ScrollAtEdge(ScrollViewer? viewer, DragEventArgs e)
    {
        if (viewer == null) return;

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
