using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace DComEasy.App;

// Both renderers must see the same embedded faces: GDI+ paints selectable
// tables, while GDI paints native edits, menus and TextRenderer controls.
// These resources deliberately live for the process lifetime, like UiTheme.
// No font is written to disk or installed into the user's Windows font set.
internal static class BundledFonts
{
    // GDI+ binds one source face per family in a private collection. Keeping
    // weights separate prevents it from synthesizing Bold from Regular (or
    // rendering Regular using the Bold file), despite reporting the right name.
    private static readonly PrivateFontCollection RegularCollection = new();
    private static readonly PrivateFontCollection BoldCollection = new();
    private static readonly List<IntPtr> FontMemory = [];
    private static readonly List<IntPtr> GdiFonts = [];
    private static FontFamily RegularFamily { get; }
    private static FontFamily BoldFamily { get; }

    internal static Font CreateFont(float size, FontStyle style, GraphicsUnit unit)
        => new((style & FontStyle.Bold) != 0 ? BoldFamily : RegularFamily, size, style, unit);

    static BundledFonts()
    {
        try
        {
            var regular = AddFace("DComEasy.App.ReportSans.ttf");
            var bold = AddFace("DComEasy.App.ReportSans-Bold.ttf");
            BoldCollection.AddMemoryFont(bold.Memory, bold.Length);
            RegularCollection.AddMemoryFont(regular.Memory, regular.Length);
            RegularFamily = RegularCollection.Families.Single();
            BoldFamily = BoldCollection.Families.Single();
            if (RegularFamily.Name != "DComEasy Report Sans" || BoldFamily.Name != "DComEasy Report Sans"
                || !RegularFamily.IsStyleAvailable(FontStyle.Regular) || !BoldFamily.IsStyleAvailable(FontStyle.Bold))
                throw new InvalidOperationException("The bundled UI font faces are invalid.");
        }
        catch
        {
            RegularCollection.Dispose();
            BoldCollection.Dispose();
            foreach (var handle in GdiFonts) RemoveFontMemResourceEx(handle);
            foreach (var memory in FontMemory) Marshal.FreeHGlobal(memory);
            throw;
        }
    }

    private static (IntPtr Memory, int Length) AddFace(string resource)
    {
        using var input = typeof(BundledFonts).Assembly.GetManifestResourceStream(resource)
            ?? throw new InvalidOperationException($"Required embedded font is missing: {resource}");
        var bytes = new byte[checked((int)input.Length)];
        input.ReadExactly(bytes);
        var memory = Marshal.AllocHGlobal(bytes.Length);
        FontMemory.Add(memory); // GDI+ may retain a reference to the input data.
        Marshal.Copy(bytes, 0, memory, bytes.Length);
        var count = 0u;
        var handle = AddFontMemResourceEx(memory, (uint)bytes.Length, IntPtr.Zero, ref count);
        if (handle == IntPtr.Zero)
            throw new InvalidOperationException($"Cannot load the bundled font into GDI: {resource}");
        GdiFonts.Add(handle);
        return (memory, bytes.Length);
    }

    [DllImport("gdi32.dll")]
    private static extern IntPtr AddFontMemResourceEx(IntPtr memory, uint size, IntPtr reserved, ref uint count);

    [DllImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RemoveFontMemResourceEx(IntPtr handle);
}
