using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Controls;
using ExplorerTabUtility.Helpers;
using ExplorerTabUtility.Hooks;
using Keyboard = System.Windows.Input.Keyboard;

namespace ExplorerTabUtility.UI.Views;

// ReSharper disable once RedundantExtendsListEntry
/// <summary>Adds or edits a bookmark.</summary>
public partial class BookmarkEditWindow : Window
{
    private static BookmarkEditWindow? _current;
    private static string _lastFolder = string.Empty;

    private readonly Bookmark? _old;
    public Bookmark? Saved { get; private set; }

    private BookmarkEditWindow(string name, string location, string folder, Bookmark? old)
    {
        InitializeComponent();

        _old = old;
        TitleText.Text = Title = Localizer.Get(old == null ? "Bookmarks.Add" : "Bookmarks.Edit");
        CbFolders.ItemsSource = BookmarkPopup.Store.GetFolders();
        TxtName.Text = name;
        TxtFolder.Text = folder;
        TxtLocation.Text = location;
        TxtName.SelectAll();
        TxtName.Focus();
    }

    /// <summary>Asks for the details of the folder in the active tab. A folder that is saved already is edited.</summary>
    public static void SaveActiveTab(ExplorerWatcher explorerWatcher, nint windowHandle)
    {
        if (_current != null)
        {
            Activate(_current);
            return;
        }

        if (explorerWatcher.GetActiveTab(windowHandle) is not { } tab) return;
        ShowDialog(tab.Name, tab.Location, null);
    }

    public static Bookmark? ShowDialog(Bookmark bookmark, Window owner) =>
        ShowDialog(bookmark.Name, bookmark.Location, owner, bookmark);

    public static Bookmark? ShowDialog(string name, string location, Window? owner, Bookmark? old = null, string? folder = null)
    {
        if (_current != null)
        {
            Activate(_current);
            return null;
        }

        try
        {
            old ??= BookmarkPopup.Store.FindByLocation(location);
            _current = new BookmarkEditWindow(old?.Name ?? name, location, old?.Folder ?? folder ?? _lastFolder, old) { Owner = owner };
            _current.Loaded += (sender, _) => Activate((Window)sender);
            _current.ShowDialog();
            return _current.Saved;
        }
        catch (Exception ex) when (BookmarkPopup.IsFileError(ex))
        {
            BookmarkPopup.ShowError(ex);
            return null;
        }
        finally
        {
            _current = null;
        }
    }

    private static void Activate(Window window)
    {
        if (window.Activate()) return;

        Helper.BypassWinForegroundRestrictions();
        window.Activate();
    }

    private void Save()
    {
        if (!BtnSave.IsEnabled) return;

        try
        {
            var bookmark = new Bookmark(TxtName.Text, TxtLocation.Text, TxtFolder.Text);
            Saved = BookmarkPopup.Store.Save(bookmark, _old);
            _lastFolder = Saved.Folder;
            Close();
        }
        catch (Exception ex) when (BookmarkPopup.IsFileError(ex))
        {
            BookmarkPopup.ShowError(ex, this); // Stays open, so nothing typed is lost
        }
    }

    private void Text_Changed(object sender, TextChangedEventArgs e) =>
        BtnSave.IsEnabled = !string.IsNullOrWhiteSpace(TxtName.Text) && !string.IsNullOrWhiteSpace(TxtLocation.Text);

    private void CbFolders_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (CbFolders.SelectedItem is not string folder) return;

        TxtFolder.Text = folder;
        TxtFolder.CaretIndex = folder.Length;
        TxtFolder.Focus();
        CbFolders.SelectedItem = null; // The same folder can be chosen again
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && !CbFolders.IsDropDownOpen)
        {
            e.Handled = true;
            Close();
        }
        else if (e.Key == Key.Enter && Keyboard.FocusedElement is TextBox)
        {
            e.Handled = true;
            Save();
        }
    }

    private void BtnSave_Click(object sender, RoutedEventArgs e) => Save();
    private void BtnCancel_Click(object sender, RoutedEventArgs e) => Close();
    private void DragHandle_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) => DragMove();
}
