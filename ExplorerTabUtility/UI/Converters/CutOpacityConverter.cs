using System;
using System.Windows.Data;
using System.Globalization;
using System.Linq;
using System.Collections.Generic;
using ExplorerTabUtility.Helpers;
using ExplorerTabUtility.UI.Views;

namespace ExplorerTabUtility.UI.Converters;

/// <summary>
/// Dims a bookmark or folder (first value) that is in <see cref="BookmarkManagerWindow.CutContent"/> (second value).
/// </summary>
public class CutOpacityConverter : IMultiValueConverter
{
    public object Convert(object?[] values, Type targetType, object? parameter, CultureInfo culture)
    {
        // Subfolders are in the element of their folder and dimmed with it
        var isCut = (values[0], values[1]) switch
        {
            (Bookmark bookmark, IReadOnlyCollection<Bookmark> bookmarks) => bookmarks.Contains(bookmark),
            (BookmarkFolderNode node, string folder) => node.Path == folder,
            _ => false
        };
        return isCut ? 0.5 : 1.0;
    }

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) => throw new NotSupportedException();
}
