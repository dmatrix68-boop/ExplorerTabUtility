// ReSharper disable InconsistentNaming

using System.Runtime.InteropServices;

namespace ExplorerTabUtility.WinAPI;

[StructLayout(LayoutKind.Sequential)]
public struct MONITORINFO
{
    public int Size;
    public RECT Monitor;
    public RECT WorkArea;
    public uint Flags;
}
