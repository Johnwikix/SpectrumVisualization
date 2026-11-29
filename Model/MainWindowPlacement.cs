namespace WinExSpectrumTest.Model;

internal readonly record struct MainWindowPlacement(
    int X, int Y, int Width, int Height, bool IsMaximized, bool IsFullScreen)
{
    internal bool HasValidBounds => Width > 0 && Height > 0 &&
        (long)X + Width <= int.MaxValue && (long)Y + Height <= int.MaxValue;
}
