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

using Avalonia.Input;
using ShareX.ImageEditor.Presentation.ViewModels;
using Xunit;

namespace ShareX.ImageEditor.Tests;

public sealed class ToolbarHotkeyHelperTests
{
    [Theory]
    [InlineData(KeyModifiers.Control, KeyModifiers.Control, "Ctrl+A")]
    [InlineData(KeyModifiers.Meta, KeyModifiers.Control, "Meta+A")]
    [InlineData(KeyModifiers.Control | KeyModifiers.Shift, KeyModifiers.Meta, "Control+Shift+A")]
    [InlineData(KeyModifiers.Meta | KeyModifiers.Control, KeyModifiers.Meta, "Ctrl+Control+A")]
    [InlineData(KeyModifiers.Meta, KeyModifiers.Meta, "Ctrl+A")]
    public void FormatPreservesNonCommandControlAndMetaModifiers(KeyModifiers modifiers, KeyModifiers commandModifier, string expected)
    {
        Assert.Equal(expected, ToolbarHotkeyHelper.Format(Key.A, modifiers, commandModifier));
    }
}
