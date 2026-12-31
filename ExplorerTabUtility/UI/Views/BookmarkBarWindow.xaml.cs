using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ExplorerTabUtility.Helpers;
using ExplorerTabUtility.Hooks;
using ExplorerTabUtility.WinAPI;
using Keyboard = System.Windows.Input.Keyboard;

namespace ExplorerTabUtility.UI.Views;

// ReSharper disable once RedundantExtendsListEntry
/// <summary>Shows the bookmarks at the top of the screen, the folders as menus. Closes after a choice.</summary>
public partial class BookmarkBarWindow : Window
{
    private const double MaxNameWidth = 200;
    private const string BookmarkIcon = "\uE1CE";
    private const string FolderIcon = "\uE8B7";
    private const string OpenAllIcon = "\uE8A7";
    private const string MoreIcon = "\uE10C";

    private static BookmarkBarWindow? _current;

    private readonly ExplorerWatcher _explorerWatcher;
    private readonly nint _windowHandle;
    private readonly Rect _area;
    private bool _isClosing;

    private BookmarkBarWindow(ExplorerWatcher explorerWatcher, nint windowHandle)
    {
        InitializeComponent();

        _explorerWatcher = explorerWatcher;
        _windowHandle = windowHandle;
        BtnAdd.IsEnabled = explorerWatcher.GetActiveTab(windowHandle) != null;

        AddItems(BarMenu, "");
        if (BarMenu.Items.Count == 0) EmptyText.Visibility = Visibility.Visible;

        _area = GetWorkArea();
        MaxWidth = _area.Width;
        Left = _area.Left;
        Top = _area.Top;
    }

    /// <summary>Shows the bar on the screen with the mouse, or closes it.</summary>
    /// <param name="explorerWatcher">Opens the folders</param>
    /// <param name="windowHandle">Window whose current tab is used, any other window opens a new tab</param>
    public static void Toggle(ExplorerWatcher explorerWatcher, nint windowHandle)
    {
        if (_current != null)
        {
            _current.CloseWindow();
            return;
        }

        // Hotkeys with the scope "Global" do not tell the window
        if (windowHandle == 0 && Helper.IsFileExplorerForeground(out var foregroundWindow)) windowHandle = foregroundWindow;

        try
        {
            _current = new BookmarkBarWindow(explorerWatcher, windowHandle);
            _current.Show();
            _current.TakeFocus();
        }
        catch (Exception ex) when (BookmarkPopup.IsFileError(ex))
        {
            BookmarkPopup.ShowError(ex);
        }
    }

    #region Items

    /// <summary>Adds the subfolders and bookmarks of a folder in their own order.</summary>
    private void AddItems(ItemsControl parent, string folder)
    {
        foreach (var subfolder in BookmarkPopup.Store.GetSubfolders(folder)) parent.Items.Add(CreateFolderItem(subfolder));

        foreach (var bookmark in BookmarkPopup.Store.GetBookmarks(folder))
        {
            var item = CreateItem(bookmark.Name, BookmarkIcon);
            item.ToolTip = bookmark.Location;
            item.Click += (_, _) =>
            {
                var modifiers = Keyboard.Modifiers;
                CloseWindow();
                _ = BookmarkPopup.OpenAsync(_explorerWatcher, _windowHandle, bookmark.Location, modifiers);
            };
            parent.Items.Add(item);
        }
    }

    private MenuItem CreateFolderItem(string folder)
    {
        var item = CreateItem(BookmarkStore.GetFolderName(folder), FolderIcon);
        AddItems(item, folder);
        if (item.Items.Count == 0)
        {
            var empty = CreateItem(Localizer.Get("Bookmarks.EmptyFolder"));
            empty.IsEnabled = false;
            item.Items.Add(empty);
        }

        var bookmarks = BookmarkPopup.Store.GetBookmarks(folder);
        if (bookmarks.Count < 2) return item;

        var openAll = CreateItem(Localizer.Get("Bookmarks.OpenAll"), OpenAllIcon);
        openAll.ToolTip = Localizer.Get("Bookmarks.OpenAll.ToolTip");
        openAll.Click += (_, _) =>
        {
            var modifiers = Keyboard.Modifiers;
            CloseWindow();
            _ = BookmarkPopup.OpenAllAsync(_explorerWatcher, _windowHandle, bookmarks, modifiers);
        };
        item.Items.Add(new Separator());
        item.Items.Add(openAll);
        return item;
    }

    private static MenuItem CreateItem(string? name, string? icon = null, string? automationName = null)
    {
        var item = new MenuItem { Header = name, Icon = icon };
        // Menu items leave out the underscore of an access key, there is none in the names
        AutomationProperties.SetName(item, (automationName ?? name ?? "").Replace("_", "__"));
        return item;
    }

    /// <summary>Moves the items that do not fit on the screen to a menu at the end.</summary>
    private void FitItems()
    {
        var items = BarMenu.Items.Cast<MenuItem>().ToList();
        foreach (var item in items) item.MaxWidth = MaxNameWidth;
        BarMenu.UpdateLayout();

        var available = _area.Width - Buttons.ActualWidth - 20; // Border and padding
        if (items.Sum(i => i.DesiredSize.Width) <= available) return;

        var more = CreateItem(null, MoreIcon, Localizer.Get("Bookmarks.More"));
        more.ToolTip = Localizer.Get("Bookmarks.More");
        BarMenu.Items.Add(more);
        BarMenu.UpdateLayout();
        available -= more.DesiredSize.Width;

        var count = items.TakeWhile(i => (available -= i.DesiredSize.Width) >= 0).Count();
        foreach (var item in items.Skip(count))
        {
            BarMenu.Items.Remove(item);
            item.ClearValue(MaxWidthProperty);
            more.Items.Add(item);
        }
    }

    #endregion

    #region Window

    /// <summary>Area of the screen with the mouse without the taskbar.</summary>
    private Rect GetWorkArea()
    {
        var info = new MONITORINFO { Size = System.Runtime.InteropServices.Marshal.SizeOf<MONITORINFO>() };
        if (!WinApi.GetCursorPos(out var mouse) ||
            !WinApi.GetMonitorInfo(WinApi.MonitorFromPoint(mouse, WinApi.MONITOR_DEFAULTTONEAREST), ref info)) return SystemParameters.WorkArea;

        // The app is not aware of different scales, so this one is valid for all screens
        var dpi = VisualTreeHelper.GetDpi(this);
        var area = info.WorkArea;
        return new Rect(area.Left / dpi.DpiScaleX, area.Top / dpi.DpiScaleY,
            (area.Right - area.Left) / dpi.DpiScaleX, (area.Bottom - area.Top) / dpi.DpiScaleY);
    }

    private void TakeFocus()
    {
        if (!Activate())
        {
            Helper.BypassWinForegroundRestrictions();
            Activate();
        }
        if (BarMenu.Items.Count > 0) ((MenuItem)BarMenu.Items[0]!).Focus();
    }

    private void Window_Loaded(object sender, RoutedEventArgs e) => FitItems();

    private void Window_SizeChanged(object sender, SizeChangedEventArgs e) => Left = _area.Left + (_area.Width - ActualWidth) / 2;

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        // An open menu closes first
        if (e.Key != Key.Escape || BarMenu.Items.Cast<MenuItem>().Any(i => i.IsSubmenuOpen)) return;
        e.Handled = true;
        CloseWindow();
    }

    private void BtnAdd_Click(object sender, RoutedEventArgs e)
    {
        CloseWindow();
        BookmarkEditWindow.SaveActiveTab(_explorerWatcher, _windowHandle);
    }

    private void BtnManage_Click(object sender, RoutedEventArgs e)
    {
        CloseWindow();
        BookmarkManagerWindow.Open(_explorerWatcher);
    }

    private void Window_Deactivated(object sender, EventArgs e) => CloseWindow();

    private void CloseWindow()
    {
        if (_isClosing) return;
        _isClosing = true;
        _current = null;
        Close();
    }

    #endregion
}
