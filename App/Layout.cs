using System;
using System.Runtime.InteropServices;

namespace KizCopy;

static class Layout
{
    [DllImport("user32.dll")] static extern IntPtr GetKeyboardLayout(uint thread);
    [DllImport("user32.dll")] static extern int GetKeyboardLayoutList(int count, [Out] IntPtr[]? layouts);
    [DllImport("user32.dll")] static extern IntPtr ActivateKeyboardLayout(IntPtr layout, uint flags);

    // Standard US keyboard mapping used by HID scanners.
    static bool IsUS(IntPtr hkl) => (hkl.ToInt64() & 0xFFFFFFFFL) == 0x04090409;
    public static bool English => IsUS(GetKeyboardLayout(0));

    public static bool Switch()
    {
        if (English) return true;
        var layouts = new IntPtr[GetKeyboardLayoutList(0, null)];
        GetKeyboardLayoutList(layouts.Length, layouts);
        foreach (var layout in layouts)
        {
            if (!IsUS(layout)) continue;
            ActivateKeyboardLayout(layout, 0);
            break;
        }
        return English;
    }
}
