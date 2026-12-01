#region License Information (GPL v3)

/*
    ShareX - A program that allows you to take screenshots and share any file type
    Copyright (c) 2007-2026 ShareX Team

    This program is free software; you can redistribute it and/or
    modify it under the terms of the GNU General Public License
    as published by the Free Software Foundation; either version 2
    of the License, or (at your option) any later version.

    This program is distributed in the hope that it will be useful,
    but WITHOUT ANY WARRANTY; without even the implied warranty of
    MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
    GNU General Public License for more details.

    You should have received a copy of the GNU General Public License
    along with this program; if not, write to the Free Software
    Foundation, Inc., 51 Franklin Street, Fifth Floor, Boston, MA  02110-1301, USA.

    Optionally you can also view the license at <http://www.gnu.org/licenses/>.
*/

#endregion License Information (GPL v3)

using System.Collections.Generic;

namespace ShareX.Platform.Linux.Native;

/// <summary>Maps portable virtual key codes to X keysyms and their names, as used by XGrabKey and the XDG shortcuts specification.</summary>
internal static class XKeyMap
{
    private static readonly Dictionary<int, (uint Keysym, string Name)> SpecialKeys = new Dictionary<int, (uint, string)>
    {
        [VirtualKeys.Back] = (0xFF08, "BackSpace"),
        [VirtualKeys.Tab] = (0xFF09, "Tab"),
        [VirtualKeys.Return] = (0xFF0D, "Return"),
        [VirtualKeys.Pause] = (0xFF13, "Pause"),
        [VirtualKeys.CapsLock] = (0xFFE5, "Caps_Lock"),
        [VirtualKeys.Escape] = (0xFF1B, "Escape"),
        [VirtualKeys.Space] = (0x0020, "space"),
        [VirtualKeys.PageUp] = (0xFF55, "Page_Up"),
        [VirtualKeys.PageDown] = (0xFF56, "Page_Down"),
        [VirtualKeys.End] = (0xFF57, "End"),
        [VirtualKeys.Home] = (0xFF50, "Home"),
        [VirtualKeys.Left] = (0xFF51, "Left"),
        [VirtualKeys.Up] = (0xFF52, "Up"),
        [VirtualKeys.Right] = (0xFF53, "Right"),
        [VirtualKeys.Down] = (0xFF54, "Down"),
        [VirtualKeys.PrintScreen] = (0xFF61, "Print"),
        // VK_PRINT: what ShareX saved for the Print Screen key before it mapped Avalonia's Print to PrintScreen.
        [0x2A] = (0xFF61, "Print"),
        [VirtualKeys.Insert] = (0xFF63, "Insert"),
        [VirtualKeys.Delete] = (0xFFFF, "Delete"),
        [VirtualKeys.Multiply] = (0xFFAA, "KP_Multiply"),
        [VirtualKeys.Add] = (0xFFAB, "KP_Add"),
        [VirtualKeys.Subtract] = (0xFFAD, "KP_Subtract"),
        [VirtualKeys.Decimal] = (0xFFAE, "KP_Decimal"),
        [VirtualKeys.Divide] = (0xFFAF, "KP_Divide"),
        [VirtualKeys.NumLock] = (0xFF7F, "Num_Lock"),
        [VirtualKeys.ScrollLock] = (0xFF14, "Scroll_Lock"),
        [VirtualKeys.OemSemicolon] = (0x003B, "semicolon"),
        [VirtualKeys.OemPlus] = (0x003D, "equal"),
        [VirtualKeys.OemComma] = (0x002C, "comma"),
        [VirtualKeys.OemMinus] = (0x002D, "minus"),
        [VirtualKeys.OemPeriod] = (0x002E, "period"),
        [VirtualKeys.OemQuestion] = (0x002F, "slash"),
        [VirtualKeys.OemTilde] = (0x0060, "grave"),
        [VirtualKeys.OemOpenBrackets] = (0x005B, "bracketleft"),
        [VirtualKeys.OemPipe] = (0x005C, "backslash"),
        [VirtualKeys.OemCloseBrackets] = (0x005D, "bracketright"),
        [VirtualKeys.OemQuotes] = (0x0027, "apostrophe")
    };

    // Shifted XKB keysyms for US-layout number and punctuation keys. KDE's xdg-desktop-portal parses
    // preferred_trigger directly into QKeySequence(modifiers | keysym), so "CTRL+SHIFT+1" becomes Ctrl+Shift+1,
    // which KGlobalAccel never matches when pressing Shift+1 produces "!" (Ctrl+!).
    private static readonly Dictionary<int, string> ShiftedSymbols = new Dictionary<int, string>
    {
        ['0'] = "parenright",
        ['1'] = "exclam",
        ['2'] = "at",
        ['3'] = "numbersign",
        ['4'] = "dollar",
        ['5'] = "percent",
        ['6'] = "asciicircum",
        ['7'] = "ampersand",
        ['8'] = "asterisk",
        ['9'] = "parenleft",
        [VirtualKeys.OemSemicolon] = "colon",
        [VirtualKeys.OemPlus] = "plus",
        [VirtualKeys.OemComma] = "less",
        [VirtualKeys.OemMinus] = "underscore",
        [VirtualKeys.OemPeriod] = "greater",
        [VirtualKeys.OemQuestion] = "question",
        [VirtualKeys.OemTilde] = "asciitilde",
        [VirtualKeys.OemOpenBrackets] = "braceleft",
        [VirtualKeys.OemPipe] = "bar",
        [VirtualKeys.OemCloseBrackets] = "braceright",
        [VirtualKeys.OemQuotes] = "quotedbl"
    };

    public static bool TryGetKeysym(int keyCode, out uint keysym, out string name)
    {
        if (VirtualKeys.IsLetter(keyCode))
        {
            // Lower case keysyms, Shift is a modifier.
            keysym = (uint)char.ToLowerInvariant((char)keyCode);
            name = ((char)keysym).ToString();
            return true;
        }

        if (VirtualKeys.IsDigit(keyCode))
        {
            keysym = (uint)keyCode;
            name = ((char)keyCode).ToString();
            return true;
        }

        if (VirtualKeys.IsFunctionKey(keyCode))
        {
            int number = keyCode - VirtualKeys.F1 + 1;
            keysym = (uint)(0xFFBE + number - 1);
            name = "F" + number;
            return true;
        }

        if (VirtualKeys.IsNumPadDigit(keyCode))
        {
            int number = keyCode - VirtualKeys.NumPad0;
            keysym = (uint)(0xFFB0 + number);
            name = "KP_" + number;
            return true;
        }

        if (SpecialKeys.TryGetValue(keyCode, out (uint Keysym, string Name) special))
        {
            keysym = special.Keysym;
            name = special.Name;
            return true;
        }

        keysym = 0;
        name = "";
        return false;
    }

    public static uint ToX11Modifiers(HotkeyModifiers modifiers)
    {
        uint mask = 0;
        if (modifiers.HasFlag(HotkeyModifiers.Shift)) mask |= X11.ShiftMask;
        if (modifiers.HasFlag(HotkeyModifiers.Control)) mask |= X11.ControlMask;
        if (modifiers.HasFlag(HotkeyModifiers.Alt)) mask |= X11.Mod1Mask;
        if (modifiers.HasFlag(HotkeyModifiers.Super)) mask |= X11.Mod4Mask;
        return mask;
    }

    /// <summary>
    /// Formats a trigger for the XDG shortcuts specification, for example "CTRL+SHIFT+Print".
    /// When <paramref name="consumeShiftForSymbols"/> is true (KDE), Shift + digit/punctuation keys are folded
    /// into their shifted XKB keysym name (for example "CTRL+exclam" for Ctrl+Shift+1) so KGlobalAccel matches them.
    /// </summary>
    public static string? ToShortcutTrigger(PlatformHotkey hotkey, bool consumeShiftForSymbols = false)
    {
        if (!TryGetKeysym(hotkey.KeyCode, out _, out string name))
        {
            return null;
        }

        HotkeyModifiers modifiers = hotkey.Modifiers;
        if (consumeShiftForSymbols &&
            modifiers.HasFlag(HotkeyModifiers.Shift) &&
            ShiftedSymbols.TryGetValue(hotkey.KeyCode, out string? shiftedName))
        {
            modifiers &= ~HotkeyModifiers.Shift;
            name = shiftedName;
        }

        List<string> parts = new List<string>(5);
        if (modifiers.HasFlag(HotkeyModifiers.Control)) parts.Add("CTRL");
        if (modifiers.HasFlag(HotkeyModifiers.Alt)) parts.Add("ALT");
        if (modifiers.HasFlag(HotkeyModifiers.Shift)) parts.Add("SHIFT");
        if (modifiers.HasFlag(HotkeyModifiers.Super)) parts.Add("LOGO");
        parts.Add(name);
        return string.Join("+", parts);
    }
}
