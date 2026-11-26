using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace ShowMyTemps;

/// Uygulamaya gömülü fontları (Google Sans) sisteme kurmadan, sadece bu süreç için yükler.
/// GDI (TextRenderer, ayar penceresi) için AddFontMemResourceEx, GDI+ (overlay, grafikler)
/// için PrivateFontCollection kullanılır. Font verisi uygulama boyunca bellekte kalır.
internal static class EmbeddedFonts
{
    [DllImport("gdi32.dll")]
    private static extern IntPtr AddFontMemResourceEx(IntPtr pbFont, uint cbFont, IntPtr pdv, ref uint pcFonts);

    private static readonly PrivateFontCollection Collection = new();
    private static bool _loaded;

    public static void Load()
    {
        if (_loaded) return;
        _loaded = true;
        var asm = typeof(EmbeddedFonts).Assembly;
        foreach (var res in asm.GetManifestResourceNames())
        {
            if (!res.EndsWith(".ttf", StringComparison.OrdinalIgnoreCase)) continue;
            try
            {
                using var s = asm.GetManifestResourceStream(res);
                if (s == null) continue;
                var data = new byte[s.Length];
                s.ReadExactly(data);
                // PrivateFontCollection belleğin geçerli kalmasını ister: hiç serbest bırakılmaz
                IntPtr mem = Marshal.AllocCoTaskMem(data.Length);
                Marshal.Copy(data, 0, mem, data.Length);
                uint count = 0;
                AddFontMemResourceEx(mem, (uint)data.Length, IntPtr.Zero, ref count);
                Collection.AddMemoryFont(mem, data.Length);
            }
            catch { /* font yüklenemezse sistem fontlarıyla devam edilir */ }
        }
    }

    public static FontFamily? Find(string family)
    {
        foreach (var f in Collection.Families)
            if (string.Equals(f.Name, family, StringComparison.OrdinalIgnoreCase)) return f;
        return null;
    }

    public static IEnumerable<string> Names => Collection.Families.Select(f => f.Name);
}
