using System;
using System.IO;
using System.Windows;
using System.Windows.Data;
using System.Windows.Input;
using System.Threading.Tasks;
using System.Windows.Controls;
using ExplorerTabUtility.Helpers;
using ExplorerTabUtility.Hooks;
using Microsoft.Win32;
using Keyboard = System.Windows.Input.Keyboard;

namespace ExplorerTabUtility.UI.Views;

// ReSharper disable once RedundantExtendsListEntry
/// <summary>Finds and opens the bookmarks.</summary>
public partial class BookmarkPopup : Window
{
    private static readonly string DataFolder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), Constants.AppName);

    /// <summary>Only used on the UI thread</summary>
    internal static BookmarkStore Store { get; } = new(Path.Combine(DataFolder, Constants.BookmarksFileName));

    private readonly ExplorerWatcher _explorerWatcher;
    private readonly nint _windowHandle;
    private readonly (string Name, string Location)? _activeTab;
    private bool _isShowingDialog;
    private bool _isClosing;

    private BookmarkPopup(ExplorerWatcher explorerWatcher, nint windowHandle)
    {
        InitializeComponent();

        _explorerWatcher = explorerWatcher;
        _windowHandle = windowHandle;
        _activeTab = explorerWatcher.GetActiveTab(windowHandle);
        BtnAdd.IsEnabled = _activeTab != null;

        UpdateList();
        SearchBox.Focus();
    }

    /// <param name="explorerWatcher">Opens the folders</param>
    /// <param name="windowHandle">Window whose current tab is used, any other window opens a new tab</param>
    public static void Open(ExplorerWatcher explorerWatcher, nint windowHandle)
    {
        // Hotkeys with the scope "Global" do not tell the window
        if (windowHandle == 0 && Helper.IsFileExplorerForeground(out var foregroundWindow)) windowHandle = foregroundWindow;

        try
        {
            var popup = new BookmarkPopup(explorerWatcher, windowHandle);
            popup.Show();
            popup.TakeFocus();
        }
        catch (Exception ex) when (IsFileError(ex))
        {
            ShowError(ex);
        }
    }

    internal static bool IsFileError(Exception ex) => ex is IOException or UnauthorizedAccessException;

    internal static void ShowError(Exception ex, Window? owner = null) => CustomMessageBox.Show(owner,
        Localizer.Format("Bookmarks.Error", ex.Message), Constants.AppName, icon: MessageBoxImage.Error);

    private void UpdateList(Bookmark? selected = null)
    {
        var bookmarks = Store.Search(SearchBox.Text);
        var view = new ListCollectionView((System.Collections.IList)bookmarks);
        view.GroupDescriptions!.Add(new PropertyGroupDescription(nameof(Bookmark.Folder)));
        BookmarkList.ItemsSource = view;

        BookmarkList.SelectedItem = selected;
        if (BookmarkList.SelectedIndex < 0 && bookmarks.Count > 0) BookmarkList.SelectedIndex = 0;
        if (selected != null) BookmarkList.ScrollIntoView(selected);

        EmptyText.Text = bookmarks.Count > 0 ? ""
            : Store.Items.Count == 0 ? Localizer.Get("Bookmarks.Empty") : Localizer.Get("Bookmarks.NoMatch");
    }

    private void MoveSelection(int step)
    {
        var count = BookmarkList.Items.Count;
        if (count == 0) return;

        BookmarkList.SelectedIndex = (BookmarkList.SelectedIndex + step + count) % count; // Wraps around
        BookmarkList.ScrollIntoView(BookmarkList.SelectedItem);
    }

    private void OpenSelected()
    {
        if (BookmarkList.SelectedItem is not Bookmark bookmark) return;

        var modifiers = Keyboard.Modifiers;
        CloseWindow();
        _ = OpenAsync(_explorerWatcher, _windowHandle, bookmark.Location, modifiers);
    }

    internal static async Task OpenAsync(ExplorerWatcher explorerWatcher, nint windowHandle, string location, ModifierKeys modifiers)
    {
        // Off the UI thread, looking for a folder on a missing network drive takes a while
        if (await Task.Run(() => IsMissing(location)))
        {
            Application.Current.Dispatcher.Invoke(() => CustomMessageBox.Show(
                Localizer.Format("Bookmarks.Missing", location), Constants.AppName, icon: MessageBoxImage.Warning));
            return;
        }

        if (modifiers.HasFlag(ModifierKeys.Shift)) await explorerWatcher.Open(location, false, windowHandle);
        else if (modifiers.HasFlag(ModifierKeys.Control)) await explorerWatcher.Open(location, true, windowHandle);
        else await explorerWatcher.OpenInCurrentTab(location, windowHandle);
    }

    private static bool IsMissing(string location)
    {
        try
        {
            var path = Helper.NormalizeLocation(location);
            return Path.IsPathRooted(path) && !Directory.Exists(path) && !File.Exists(path);
        }
        catch (ArgumentException)
        {
            return false; // Not a path, Explorer decides
        }
    }

    private void Edit(Bookmark bookmark) => RunDialog(() => UpdateList(BookmarkEditWindow.ShowDialog(bookmark, this) ?? bookmark));

    private void Delete(Bookmark bookmark) => RunDialog(() =>
    {
        var result = CustomMessageBox.Show(this, Localizer.Format("Bookmarks.Delete.Question", bookmark.Name),
            Localizer.Get("Bookmarks.Delete"), MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No);
        if (result != MessageBoxResult.Yes) return;

        Store.Delete(bookmark);
        UpdateList();
    });

    private void BtnAdd_Click(object sender, RoutedEventArgs e) => RunDialog(() =>
    {
        if (_activeTab is not { } tab || BookmarkEditWindow.ShowDialog(tab.Name, tab.Location, this) is not { } saved) return;

        SearchBox.Text = "";
        UpdateList(saved);
    });

    private void BtnImport_Click(object sender, RoutedEventArgs e) => RunDialog(() =>
    {
        if (!Import(this)) return;
        SearchBox.Text = "";
        UpdateList();
    });

    private void BtnManage_Click(object sender, RoutedEventArgs e)
    {
        CloseWindow();
        BookmarkManagerWindow.Open(_explorerWatcher);
    }

    /// <returns>Whether a file was imported</returns>
    internal static bool Import(Window owner)
    {
        var dialog = new OpenFileDialog
        {
            Title = Localizer.Get("Bookmarks.Import"),
            Filter = $"{Localizer.Get("Dialog.JsonFiles")} (*.json)|*.json|{Localizer.Get("Dialog.AllFiles")}|*.*"
        };
        if (dialog.ShowDialog(owner) != true) return false;

        var count = Store.Import(File.ReadAllText(dialog.FileName));
        CustomMessageBox.Show(owner, Localizer.Format("Bookmarks.Import.Done", count),
            Localizer.Get("Bookmarks.Import"), icon: MessageBoxImage.Information);
        return true;
    }

    /// <summary>The popup closes when it loses the focus, but not to its own dialogs.</summary>
    private void RunDialog(Action action)
    {
        _isShowingDialog = true;
        try
        {
            action();
        }
        catch (Exception ex) when (IsFileError(ex) || ex is FormatException)
        {
            ShowError(ex, this);
        }
        finally
        {
            _isShowingDialog = false;
        }

        TakeFocus();
    }

    private void TakeFocus()
    {
        if (!Activate())
        {
            Helper.BypassWinForegroundRestrictions();
            Activate();
        }
        SearchBox.Focus();
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e) => UpdateList();

    private void SearchBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        var selected = BookmarkList.SelectedItem as Bookmark;
        switch (e.Key)
        {
            case Key.Down:
                MoveSelection(1);
                break;
            case Key.Up:
                MoveSelection(-1);
                break;
            case Key.Tab:
                MoveSelection(Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? -1 : 1);
                break;
            case Key.Enter:
                OpenSelected();
                break;
            case Key.Escape:
                CloseWindow();
                break;
            case Key.F2 when selected != null:
                Edit(selected);
                break;
            // Within the text, the key deletes a character
            case Key.Delete when selected != null && SearchBox.SelectionLength == 0 && SearchBox.CaretIndex == SearchBox.Text.Length:
                Delete(selected);
                break;
            default:
                return;
        }
        e.Handled = true;
    }

    private void Item_MouseLeftButtonUp(object sender, MouseButtonEventArgs e) => OpenSelected();
    private void EditItem_Click(object sender, RoutedEventArgs e) => Edit((Bookmark)((FrameworkElement)sender).DataContext);
    private void DeleteItem_Click(object sender, RoutedEventArgs e) => Delete((Bookmark)((FrameworkElement)sender).DataContext);
    private void DragHandle_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) => DragMove();

    private void Window_Deactivated(object sender, EventArgs e)
    {
        if (!_isShowingDialog) CloseWindow();
    }

    private void CloseWindow()
    {
        if (_isClosing) return;
        _isClosing = true;
        Close();
    }
}
