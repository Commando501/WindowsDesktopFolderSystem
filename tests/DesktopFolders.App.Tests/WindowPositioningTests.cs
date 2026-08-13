using System.Reflection;
using System.Windows;
using DesktopFolders.App.Services;

namespace DesktopFolders.App.Tests;

internal static class WindowPositioningTests
{
    public static Task UsesTheSelectedMonitorAndItsDpi()
    {
        var positioningType = typeof(ApplicationUpdateCoordinator).Assembly.GetType(
            "DesktopFolders.App.Services.DesktopCompanionPositioning",
            throwOnError: false);
        TestSupport.Assert(positioningType is not null, "DesktopCompanionPositioning has not been implemented.");
        var calculate = positioningType!.GetMethod(
            "CalculateTopRight",
            BindingFlags.Public | BindingFlags.Static,
            binder: null,
            types: [typeof(Rect), typeof(double), typeof(double), typeof(Size)],
            modifiers: null);
        TestSupport.Assert(calculate is not null, "CalculateTopRight has an unexpected contract.");

        var result = (Point)(calculate!.Invoke(
            null,
            [new Rect(-2560, 0, 2560, 1440), 144d, 144d, new Size(1120, 720)])
            ?? throw new InvalidOperationException("No window position was returned."));

        TestSupport.Assert(Math.Abs(result.X - (-1156d)) < 0.01, "The secondary-monitor right edge or DPI was ignored.");
        TestSupport.Assert(Math.Abs(result.Y - 36d) < 0.01, "The secondary-monitor top edge or DPI was ignored.");
        return Task.CompletedTask;
    }
}
