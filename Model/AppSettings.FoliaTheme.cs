using System.Threading;

namespace WinExSpectrumTest.Model;

public partial class AppSettings
{
    private FoliaThemeSettings _foliaTheme = FoliaThemeSettings.Default;
    private FoliaThemeSettings _foliaResolvedTheme = FoliaThemeSettings.Default;
    private readonly object FoliaThemeGate = new();
    private bool _foliaSystemLight;
    internal FoliaThemeSettings FoliaResolvedTheme => Volatile.Read(ref _foliaResolvedTheme);
    public FoliaThemeSettings FoliaTheme
    {
        get => Volatile.Read(ref _foliaTheme);
        set
        {
            var normalized = (value ?? FoliaThemeSettings.Default).Normalize();
            lock (FoliaThemeGate)
            {
                if (normalized == _foliaTheme) return;
                Volatile.Write(ref _foliaTheme, normalized);
                ResolveFoliaTheme();
            }
            Changed?.Invoke(nameof(FoliaTheme));
        }
    }

    internal void UpdateFoliaSystemTheme(bool light)
    {
        lock (FoliaThemeGate)
        {
            if (_foliaSystemLight == light) return;
            _foliaSystemLight = light;
            if (_foliaTheme.Variant != "system") return;
            ResolveFoliaTheme();
        }
        Changed?.Invoke(nameof(FoliaTheme));
    }

    private void ResolveFoliaTheme() => Volatile.Write(ref _foliaResolvedTheme,
        _foliaTheme.Variant == "system" ? _foliaTheme with { Variant = _foliaSystemLight ? "light" : "dark" } : _foliaTheme);
}
