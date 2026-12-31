using System;
using System.Threading;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows.Interop;
using ExplorerTabUtility.WinAPI;

namespace ExplorerTabUtility.Helpers;

/// <summary>
/// Hands over tasks to the Windhawk mod in windhawk/explorer-tab-utility-companion.wh.cpp, which runs inside Explorer.
/// Every method returns "not done" if the mod is missing or refuses, then the app has to do the task itself.
/// </summary>
public static class CompanionMod
{
    // Protocol, keep in sync with the mod. Incompatible changes need a new number in all names.
    private const string PresenceEvent = @"Local\ExplorerTabUtility.Companion.1";
    private const string HostTitle = "ExplorerTabUtility.Host.1";
    private const string HostFlagsProp = "ExplorerTabUtility.Flags";
    private const string AttachedProp = "ExplorerTabUtility.Companion.1";
    private const string HiddenProp = "ExplorerTabUtility.Hidden.1";
    private const string RequestMessage = "ExplorerTabUtility.Request.1";

    private const int FlagHideNewWindows = 1;
    private const int FlagWindowPerDesktop = 2;

    private enum Request
    {
        Hide = 1,
        Show = 2,
        SelectTab = 3,
        GetActiveIndex = 4,
        MoveNewTab = 5
    }

    private const int HWND_MESSAGE = -3;
    private const uint RequestTimeoutMs = 1_000;

    private static readonly uint RequestMessageId = WinApi.RegisterWindowMessage(RequestMessage);
    private static HwndSource? _host;

    /// <summary>Whether the mod is loaded in Explorer.</summary>
    public static bool IsActive
    {
        get
        {
            try
            {
                if (!EventWaitHandle.TryOpenExisting(PresenceEvent, out var presence)) return false;
                presence.Dispose();
                return true;
            }
            catch (UnauthorizedAccessException)
            {
                return true; // It exists, that is enough
            }
        }
    }

    /// <summary>
    /// Tells the mod what to do with new windows. Must be called on the UI thread.
    /// The mod looks for the host window whenever Explorer opens a window, so it also notices when the app has ended.
    /// </summary>
    public static void Publish(bool hideNewWindows, bool windowPerDesktop)
    {
        _host ??= new HwndSource(new HwndSourceParameters(HostTitle)
        {
            ParentWindow = new IntPtr(HWND_MESSAGE),
            WindowStyle = 0,
            Width = 0,
            Height = 0
        });

        var flags = (hideNewWindows ? FlagHideNewWindows : 0) | (windowPerDesktop ? FlagWindowPerDesktop : 0);
        WinApi.SetProp(_host.Handle, HostFlagsProp, new IntPtr(flags));
    }

    public static bool IsAttached(nint window) => WinApi.GetProp(window, AttachedProp) != 0;
    public static bool IsHidden(nint window) => WinApi.GetProp(window, HiddenProp) != 0;

    public static bool Hide(nint window)
    {
        if (!IsHidden(window)) return Send(window, Request.Hide) != 0;

        // The mod was faster, only confirm that the app takes care of the window now
        return WinApi.PostMessage(window, RequestMessageId, (nint)Request.Hide, 0);
    }

    /// <summary>Also prevents that the mod hides the window later, if it was not visible yet.</summary>
    public static bool Show(nint window) => Send(window, Request.Show) != 0;

    /// <summary>For windows the mod has hidden although the app does not want it. Does not wait for Explorer.</summary>
    public static void ShowIfHidden(nint window)
    {
        if (IsHidden(window))
            WinApi.PostMessage(window, RequestMessageId, (nint)Request.Show, 0);
    }

    public static bool SelectTab(nint window, nint tab) => Send(window, Request.SelectTab, tab) != 0;

    /// <returns>The position behind the active tab, 0 if unknown.</returns>
    public static int GetPositionAfterActiveTab(nint window) => (int)Send(window, Request.GetActiveIndex);

    /// <summary>Moves a tab that was just added at the end. Explorer needs a moment until it is part of the tab strip.</summary>
    public static async Task<bool> MoveNewTabAsync(nint window, nint tab, int position)
    {
        var moved = await Helper.DoUntilNotDefaultAsync(
            () => Send(window, Request.MoveNewTab, tab, position) != 0, 1_000, 30);

        if (!moved) Debug.WriteLine("The companion mod could not move the new tab");
        return moved;
    }

    private static nint Send(nint window, Request request, nint parameter = 0, int argument = 0)
    {
        if (!IsAttached(window)) return 0;

        var sent = WinApi.SendMessageTimeout(window, RequestMessageId, (nint)((argument << 8) | (int)request), parameter,
            WinApi.SMTO_ABORTIFHUNG, RequestTimeoutMs, out var result);
        return sent != 0 ? result : 0;
    }
}
