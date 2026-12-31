# Explorer Tab Utility

> [!TIP]
> Force new File Explorer windows to open as tabs in Windows 11, making your workflow cleaner and more organized!

<div align="center">
  <img src="https://cdn.jsdelivr.net/gh/w4po/ExplorerTabUtility@master/Assets/ExplorerTabUtilityLogo.gif" alt="Explorer Tab Utility Logo">
  
  [![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](https://opensource.org/licenses/MIT)
  [![Windows 11](https://img.shields.io/badge/Windows%2011-22H2+-blue.svg)](https://www.microsoft.com/windows/windows-11)
  [![.NET](https://img.shields.io/badge/.NET-10.0-purple.svg)](https://dotnet.microsoft.com/download)
  [![.NET Framework](https://img.shields.io/badge/.NET%20Framework-4.8.1-purple.svg)](https://dotnet.microsoft.com/download/dotnet-framework)
</div>

> [!IMPORTANT]
> This application requires Windows 11 (22H2 Build 22621 or later) with the File Explorer Tabs feature.

## 🤔 Why Explorer Tab Utility?

<div align="center">
  <img src="https://cdn.jsdelivr.net/gh/w4po/ExplorerTabUtility@master/Assets/TheWhy.png" alt="Why use Explorer Tab Utility">
</div>

Say goodbye to cluttered desktops with multiple Explorer windows! Explorer Tab Utility automatically converts new windows into tabs, providing a cleaner and more organized file management experience.

## ✨ Features

<details>
<summary>🔄 Automatic Window to Tab Conversion</summary>

- Seamlessly converts new Explorer windows into tabs
- Switches to existing tabs if path is already opened
- Supports virtual desktop switching with a hotkey
- Supports attaching/detaching tabs
- Handles "Show in folder" file selection elegantly
- Handles opening multiple tabs at once

**See it in action:**
![Window to tab conversion](https://cdn.jsdelivr.net/gh/w4po/ExplorerTabUtility@master/Assets/WindowToTab.gif)
</details>

<details>
<summary>🖨️ Duplicate Current Tab</summary>

- Quickly duplicate the current tab/window
- Choose whether to duplicate as a tab or new window (toggle `Tab` option)
- Preserves the current location and selected items

**See it in action:**
![Duplicate current tab](https://cdn.jsdelivr.net/gh/w4po/ExplorerTabUtility@master/Assets/DuplicateTab.gif)
</details>

<details>
<summary>♻️ Reopen Closed Tabs</summary>

- Reopen previously closed tabs/windows: a window that was closed as a whole comes back with all of its tabs, tabs closed one by one come back one by one
- Choose whether to reopen as a tab or new window (toggle `Tab` option)
- Restores the exact location and selected items
- History is saved across application restarts (enable "Save closed history" in settings)

**See it in action:**
![Reopen closed tabs](https://cdn.jsdelivr.net/gh/w4po/ExplorerTabUtility@master/Assets/ReopenClosedTab.gif)
</details>

<details>
<summary>🔄 Restore Previous Windows</summary>

- Restore previously opened windows after a File-Explorer restart/crash or system reboot
- Also works after closing the last window: if it had several tabs, opening File Explorer again offers to restore them
- Configurable via "Restore previous windows" setting
- Confirmation dialog allows you to choose whether to restore them
- "Don't ask again" in the dialog remembers the answer: *Yes* always restores without asking, *No* turns the feature off. Both can be changed again in the Preferences

![Restore Previous Windows](https://cdn.jsdelivr.net/gh/w4po/ExplorerTabUtility@master/Assets/RestorePrevious.png)
</details>

<details>
<summary>📋 Detach & Snap Windows</summary>

- Detach current tab to a new window
- Snap windows to screen edges (right/left/top/bottom)
- Chain multiple actions with a single hotkey
- Example setup (CTRL + Q):
  1. First profile: Detach current tab
  2. Second profile: Snap original window to the left
  3. Third profile: Snap new window to the right (with customizable delay)
- Customize delays to match your system's performance

**See it in action:**
![Detach & Snap](https://cdn.jsdelivr.net/gh/w4po/ExplorerTabUtility@master/Assets/DetachSnap.gif)
</details>

<details>
<summary>⬅️ Navigate Back & Forward</summary>

- Navigate back/forward/up in File Explorer using:
  - Keyboard shortcuts (customizable)
  - Mouse clicks on any empty space in the folder
- Perfect for quick navigation between directories

**See it in action:**
![Navigate back/up](https://cdn.jsdelivr.net/gh/w4po/ExplorerTabUtility@master/Assets/NavigateBack.gif)
</details>

<details>
<summary>📁 Custom Path Navigation</summary>

- Assign hotkeys to quickly open your favorite locations
- Choose whether to open as a tab or new window (toggle `Tab` option)
- Supports multiple formats:
  - Standard paths: `C:\Users\Documents`
  - Environment variables: `%USERPROFILE%\Downloads`
  - Windows CLSID paths: `{A8CDFF1C-4878-43be-B5FD-F8091C1C60D0}` (Special Folders)
  - Programs and files: `C:\file.txt`
  - URLs: `https://github.com/w4po/ExplorerTabUtility` (opens in default browser)
- Perfect for frequently accessed locations
- Instant access to system folders using CLSIDs

**See it in action:**
![Custom location](https://cdn.jsdelivr.net/gh/w4po/ExplorerTabUtility@master/Assets/CustomLocation.gif)
</details>

<details>
<summary>🔍 Tab Search/Switcher</summary>

- Quickly find and switch between open Explorer tabs/windows
- Search by typing part of a folder name or path
- Keyboard navigation with up/down arrows and Enter to select
- Special modifiers for different actions:
  - Default: Switch to existing tab or open location in a new tab
  - SHIFT key: Open selected location in a new window instead of a tab
  - CTRL key: Duplicate the tab even if it already exists
- Clear recently closed windows history with a single click

![Tab Search](https://cdn.jsdelivr.net/gh/w4po/ExplorerTabUtility@master/Assets/TabSearch.gif)
</details>

<details>
<summary>🔖 Bookmarks</summary>

- Save the folder of the current tab with a hotkey (`BookmarkSave`), optionally in folders and subfolders such as `Work/Projects`
- Open the bookmarks with a hotkey (`BookmarkSearch`) and type part of a name, folder or path
- Up/down arrows select a bookmark, then:
  - Enter or click: Open it in the current tab
  - CTRL key: Open it in a new tab
  - SHIFT key: Open it in a new window
  - F2: Edit it
  - Del: Delete it
- Show the bookmarks as a bar at the top of the screen with a hotkey (`BookmarkBar`):
  - It appears on the screen with the mouse, folders open as menus. What does not fit is in the menu at the end
  - Click with the mouse, or use the arrow keys and Enter. CTRL and SHIFT work as above
  - It closes after a choice, with Esc, with the same hotkey (if its scope is Global) or if another window is used
- The buttons next to the search box add the current folder, import bookmarks from a file and open the bookmark manager
- The bookmark manager shows the folders as a tree:
  - Drag bookmarks and folders to move them into a folder or between others, several bookmarks at once with CTRL or SHIFT. ALT + up/down moves them too
  - *Sort by name* sorts the bookmarks and folders of the selected folder again
  - Drag folders from File Explorer to the tree or the list to add them
  - CTRL + X/C/V cuts, copies and pastes bookmarks and folders, also in the context menu. Bookmarks are pasted after the selected one. Folders copied in File Explorer are pasted as bookmarks, and copied bookmarks as paths in other apps
  - *Open all* opens all bookmarks of the selected folder in tabs, with SHIFT in a new window. The same button is next to each folder in the search window
  - Double-click or Enter opens a bookmark, F2 edits a bookmark or renames a folder, Del deletes it
- Bookmarks are stored in `%APPDATA%\ExplorerTabUtility\FolderBookmarks.json`
- The bookmark manager exports the selected folder, or all bookmarks if the top entry is selected. The file can be imported on another PC, and so can the bookmarks of the build from [w4po/ExplorerTabUtility#131](https://github.com/w4po/ExplorerTabUtility/pull/131) (`Bookmarks.json`)

There are no default hotkeys, add them on the shortcuts page.
</details>

<details>
<summary>🪟 Force New Window with Ctrl+Shift</summary>

- Hold Ctrl+Shift while opening a location to force it to open as a new window
- Temporarily overrides the window hook and tab reuse settings
- Perfect for when you need a separate window without disabling the tab functionality
</details>

<details>
<summary>⚡ Performance & Reliability</summary>

- Lightweight and resource-efficient
- Fast and responsive tab creation
- Stable COM-based implementation
- Reliable window state management
</details>

## 🚀 Getting Started

1. Download the latest version from the [Releases](https://github.com/dmatrix68-boop/ExplorerTabUtility/releases) page

    > The packages in `winget` and `choco` are still version 2.5.0 of the original project by [w4po](https://github.com/w4po/ExplorerTabUtility).
    > "Check for updates" offers the releases of this fork as of version 2.8.1.
2. Run the application
3. Look for the tray icon and you're ready to go!

    ![Menu](https://cdn.jsdelivr.net/gh/w4po/ExplorerTabUtility@master/Assets/Menu.png)

## ⚙️ Configuration

> [!NOTE]
> The application runs in the system tray minimized by default.
> To configure it, double-click or right-click the tray icon.

<details>
<summary>🔧 General Settings</summary>

- **Window Hook**: Enable/disable automatic window-to-tab conversion
- **Reuse Tabs**: Switch to existing tabs instead of opening duplicates
- **Keyboard Hook**: Enable/disable keyboard shortcuts
- **Mouse Hook**: Enable/disable mouse navigation features
- **Startup**: Configure automatic startup with Windows
- **Settings Persistence**:
  * Your settings are stored in a JSON file located in your AppData folder:
  ```
  %APPDATA%\ExplorerTabUtility\settings.json
  ```
  If you need to reset to default settings, simply delete the settings.json file.
</details>

<details>
<summary>⚙️ Preferences</summary>

- **Language**: *Automatic* uses the language of Windows. Included are English, German and Simplified Chinese, the app switches without a restart. See [Translations](#-translations) for other languages
- **Theme**: *Light*, *Dark* or *Automatic* (app mode of Windows, also when it changes while the app is running)
- **Auto update**: Automatically check for updates on startup to ensure you're always using the latest version
- **I have theme issues**: Use an alternative window hiding method that preserves your custom File Explorer theme. Enable this if you experience theme-related issues
- **Save closed history**: Save recently closed windows for reopening later (ReopenClosed, Tab Search)
- **Restore previous windows**: Offer to restore previously opened windows after a restart or crash, or after closing the last window with several tabs
- **Ask before restoring**: Show the confirmation dialog before restoring. Disable it to always restore without asking; enable it to undo "Don't ask again"
- **Separate window for each virtual desktop**: Open new tabs only in a window on the current virtual desktop. If there is none, a new window is opened there. Each desktop keeps its own target window (`SetTargetWindow`)
- **Open new tabs next to the current tab**: Otherwise they are opened at the end. Uses "Duplicate tab" of File Explorer, so its menu is briefly visible (not with the [companion mod](#-windhawk-companion-mod-optional)). Tabs opened with Explorer's own "+" button are not affected
- **Hide tray icon**: Hide the system tray icon for a cleaner taskbar experience.
  * You must first configure a hotkey with the `ToggleVisibility` action before enabling this option

![Preferences](https://cdn.jsdelivr.net/gh/w4po/ExplorerTabUtility@master/Assets/Preferences.png)
</details>

<details>
<summary>🗂️ Tab Sets</summary>

- Up to ten sets of folders that are opened together as tabs, one folder per line. Missing folders are skipped
- **Add open tabs** takes over the folders that are currently open
- **Add shortcut** creates a hotkey profile for the set (action `OpenTabSet`), then choose its hotkeys on the Shortcuts page
- **Open this set with File Explorer** opens one of the sets when the first File Explorer window opens (Win+E, taskbar). Not used when a particular folder is opened or when previous windows are restored
</details>

<details>
<summary>⌨️ Hotkey Profile Management</summary>

### Profile Options
- Create new profiles
- Import profiles from file
- Export profiles to file
- Enable/disable individual profiles

### Profile Settings
Each profile contains the following settings:

1. **Basic Configuration**
   - Hotkey: Set keyboard shortcut (supports modifier keys)
   - Scope: Global (system-wide) or Explorer (only in File Explorer)
   - Action Type:
     - `Open`: Open a specific location
     - `Duplicate`: Duplicate the current tab
     - `ReopenClosed`: Reopen the last closed tab, or the last closed window with all of its tabs
     - `OpenTabSet`: Open all folders of a tab set, in the current or in a new window (toggle `Tab` option)
     - `TabSearch`: Open the tab search/switcher popup
     - `BookmarkSearch`: Open the bookmarks
     - `BookmarkBar`: Show the bookmarks at the top of the screen
     - `BookmarkSave`: Save the folder of the current tab as a bookmark
     - `NavigateBack`: Navigate back in the current tab
     - `NavigateForward`: Navigate forward in the current tab
     - `NavigateUp`: Navigate up one directory level
     - `SetTargetWindow`: Mark the current window as the target for new tabs
     - `ToggleWinHook`: Toggle the window hook on/off
     - `ToggleReuseTabs`: Toggle tab reuse on/off
     - `ToggleVisibility`: Show/hide the main window
     - `DetachTab`: Detach the current tab to a new window
     - `Snap`: Snap the current window to the screen edges (right/left/top/bottom)
   - Path Field (for `Open` action)
     - Optional: Leave empty to open new tab
     - Supports multiple path formats (see Custom Path Navigation section)

2. **Advanced Settings**
   - Execution Delay: Slider to set delay before action execution
   - Key Handling: Toggle whether hotkeys are passed to other applications
   - Profile Deletion: Remove unwanted profiles

![Form](https://cdn.jsdelivr.net/gh/w4po/ExplorerTabUtility@master/Assets/Form.png)

> [!TIP]
> Use the "Handled" toggle to prevent or allow hotkey propagation to other applications that might be listening for the same key combination.

> [!NOTE]
> The `SetTargetWindow` action lets you choose which Explorer window will receive new tabs. This is useful when you have multiple Explorer windows open or working on different virtual desktops and want to control where new tabs appear.
</details>

## 🧩 Windhawk Companion Mod (optional)

If you use [Windhawk](https://windhawk.net), the mod [`explorer-tab-utility-companion`](windhawk/explorer-tab-utility-companion.wh.cpp) takes over tasks that are faster or smoother from inside File Explorer:

| Task | App alone | With the mod |
|---|---|---|
| Hide a new window that becomes a tab | After Explorer has reported it, may flash briefly | Before it is shown for the first time, also with custom themes |
| Switch to an open tab | Activates the tabs one after the other | Selects the tab directly |
| Open new tabs next to the current tab | Uses the context menu of the tab | Moves the tab directly |

The app detects the mod automatically, see the end of the Preferences. If the mod is missing, or cannot do a task after a Windows update, the app does it itself as before. If the app is closed or does not respond, the mod shows hidden windows again. If Windows starts a separate File Explorer process for a folder, its window can exist before Windhawk has loaded the mod. The app then hides this window itself.

**Installation** (Windows 11 x64):

1. Open Windhawk and choose **Create a new mod**
2. Replace the whole text with the content of [`explorer-tab-utility-companion.wh.cpp`](windhawk/explorer-tab-utility-companion.wh.cpp)
3. Click **Compile Mod** and exit the editing mode. The first start may take a moment, Windhawk loads the symbols of File Explorer from Microsoft

Do not combine it with other mods that turn windows into tabs.

## 🌐 Translations

Each language is a JSON file with all texts of the app. You can add a language or replace single texts without building the app:

1. Click **Translate** in the Preferences. This creates `_template.json` with all English texts in `%APPDATA%\ExplorerTabUtility\Languages`
2. Copy the file and name the copy after the [code](https://learn.microsoft.com/windows/win32/intl/language-identifier-constants-and-strings) of the language, e.g. `fr.json` or `pt-BR.json`
3. Enter the name of the language at `LanguageName` and translate the texts on the right. Keep placeholders like `{0}`
4. Select the language in the Preferences. After further changes open the list again to reload the file

Texts that are missing in the file are shown in English. To change only some texts of an included language, create e.g. a `de.json` with just these texts. Files in this folder are kept when the app is updated.

**To include a language in the app**, add the file to [`ExplorerTabUtility/Languages`](ExplorerTabUtility/Languages) and send a pull request. `tools/check-languages.ps1` finds missing, superfluous and unused texts, it also runs with every build on GitHub.

## 🔧 Technical Details

<details>
<summary>Implementation Overview</summary>

### Core Components

#### 1. 🔌 COM Integration
- Direct interaction with Windows Shell through native COM interfaces:
  - `Shell32`: Core shell functionality and file system operations
  - `SHDocVw`: Explorer window and tab management
  - Custom COM interface implementations for reliable shell interactions
- Efficient PIDL (Pointer to ID List) handling for file system operations
- Thread-safe COM object lifecycle management

#### 2. 🪟 Window Management
- Advanced window tracking and state management:
  - Concurrent collections for thread-safe window tracking
  - Efficient tab handle caching and validation
  - Smart window-to-tab conversion logic
- Support for special folder navigation (CLSID paths)

#### 3. ⚡ Process & Event System
- Robust Explorer process monitoring:
  - Automatic recovery from Explorer crashes
  - Event-driven architecture for responsive UI
  - Efficient window event hooking
- Asynchronous operation handling:
  - STA (Single-threaded Apartment) task scheduler
  - Non-blocking COM operations
  - Proper synchronization with SemaphoreSlim

#### 4. 🚀 Performance Optimizations
- Smart caching mechanisms:
  - Window handle caching
  - Path comparison optimization
  - Tab state tracking
- Efficient resource management:
  - Proper COM object disposal
  - Memory-efficient collections
  - Minimal window recreation

#### 5. 🎨 Modern UI
- Modern WPF-based user interface:
  - XAML-based UI components for better flexibility and design
  - Custom themes and styles in dedicated XAML files
  - Improved visual consistency with Windows 11 design language
- Enhanced system tray integration:
  - Modern WPF-based TaskbarIcon implementation
  - XAML-based context menu with Windows 11 iconography
  - Custom icons and hover effects for better visual feedback
- Tab Search popup with modern styling and keyboard navigation
- About page with developer information and support options

### Key Technologies
- .NET 10 and .NET Framework 4.8.1
- Windows COM APIs
  - Shell32 and SHDocVw interfaces
  - Native P/Invoke
- Advanced threading with STA scheduler
- Concurrent collections for thread safety
- WPF (Windows Presentation Foundation) for modern UI
</details>

## 🗑️ Uninstallation

The utility can be uninstalled in several ways depending on how you installed it:

- **If you installed using the installer**: Use the standard Windows uninstaller
  - Go to "Settings > Apps > Installed apps"
  - Find "Explorer Tab Utility" and click "Uninstall"
  - Or use Control Panel > Programs and Features
  - Or run the uninstaller directly from the installation directory

- **If you installed via winget**:
  ```powershell
  winget uninstall w4po.ExplorerTabUtility
  ```

- **If you installed via Chocolatey**:
  ```powershell
  choco uninstall explorertabutility
  ```

- **If you used the portable version**: Simply delete the application folder
  - If you enabled the `Add to startup` option, make sure to disable it first before deletion

## Antivirus Detection

> [!WARNING]
> The utility might be flagged by antivirus software as suspicious. This is a **false positive** caused by our use of:
> - COM interactions (for File Explorer tab management)
> - Low-level keyboard & mouse hooks (for hotkey support)
>
> The tool is completely open source, and you can:
> - Review the source code in this repository
> - Build it yourself using Visual Studio
> - Verify its safety and functionality

### Adding to Windows Defender Exclusions

If Windows Defender is blocking the utility, you can add it to the exclusions list:

1. Open Windows Security
2. Go to `Virus & threat protection`
3. Click `Manage settings` under `Virus & threat protection settings`
4. Scroll down to `Exclusions` and click `Add or remove exclusions`
5. Click `Add an exclusion` and select `Folder`
6. Browse to the Explorer Tab Utility folder location

Alternatively, you can use PowerShell (Run as Administrator):
```powershell
Add-MpPreference -ExclusionPath "PATH_TO_UTILITY_FOLDER"
```

## ℹ️ Notes

> [!NOTE]
> While this utility is optimized for best performance, some operations might experience delays due to limitations in Windows File Explorer itself:
> - The File Explorer's tab interface lacks proper APIs for programmatic control
> - Some operations in File Explorer are inherently laggy, especially with multiple simultaneous window operations
> - Windows Shell doesn't expose all the necessary functionality for seamless tab management

Despite these Windows limitations, the utility implements the best possible solutions using available Windows APIs and COM interfaces.

## Contributing

Contributions are welcome! Feel free to submit issues and pull requests.

## License

This project is licensed under the MIT License - see the [LICENSE](LICENSE) file for details.

## Acknowledgements

This project makes use of the following excellent open-source packages:

<p align="center">
  <a href="https://github.com/HavenDV/H.Hooks">
    <img src="https://img.shields.io/badge/H.Hooks-Keyboard%20Hook-purple?style=for-the-badge" alt="H.Hooks"/>
  </a>
  <a href="https://github.com/hardcodet/wpf-notifyicon">
    <img src="https://img.shields.io/badge/Hardcodet.NotifyIcon.Wpf-System%20Tray-blue?style=for-the-badge" alt="Hardcodet NotifyIcon"/>
  </a>
</p>

- **[H.Hooks](https://github.com/HavenDV/H.Hooks)** - Efficient and reliable keyboard hook implementation
- **[Hardcodet.NotifyIcon.Wpf](https://github.com/hardcodet/wpf-notifyicon)** - Modern WPF-based system tray icon implementation

Special thanks to the maintainers of these packages for their excellent work!

The Simplified Chinese translation is based on the work of [@NeedJustWord](https://github.com/NeedJustWord) in [w4po/ExplorerTabUtility#131](https://github.com/w4po/ExplorerTabUtility/pull/131). The bookmarks are based on the idea in the same pull request. Thank you!

## Code Signing
<table>
 <tbody>
  <tr>
   <td align="center"><img alt="[SignPath]" src="https://avatars.githubusercontent.com/u/34448643" height="30"/></td>
   <td>Free code signing provided by <a href="https://signpath.io?utm_source=foundation&utm_medium=github&utm_campaign=ExplorerTabUtility">SignPath.io</a>, certificate by <a href="https://signpath.org?utm_source=foundation&utm_medium=github&utm_campaign=ExplorerTabUtility">SignPath Foundation</a></td>
  </tr>
 </tbody>
</table>
