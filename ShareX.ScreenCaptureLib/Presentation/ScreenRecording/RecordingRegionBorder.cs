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

using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using ShareX.AvaloniaUI.Windows;

namespace ShareX.ScreenCaptureLib;

public sealed class RecordingRegionBorder : Control
{
    private static readonly IPen BackdropPen = new ImmutablePen(
        new ImmutableSolidColorBrush(Color.FromArgb(220, 20, 20, 20)),
        1,
        new ImmutableDashStyle([5, 5], 0));

    private IBrush _accentBrush = Brushes.Goldenrod;
    private double _borderScaling;

    public IBrush AccentBrush
    {
        get => _accentBrush;
        set
        {
            _accentBrush = value;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Window position scale used to draw the border one physical pixel wide so fractional scaling (for example 125%)
    /// never bleeds the outline inside the recorded region. When unset, falls back to the hosting TopLevel's render scale.
    /// </summary>
    public double BorderScaling
    {
        get => _borderScaling;
        set
        {
            double normalized = double.IsFinite(value) && value > 0 ? value : 0;
            if (System.Math.Abs(_borderScaling - normalized) > 0.0001)
            {
                _borderScaling = normalized;
                InvalidateVisual();
            }
        }
    }

    internal double ResolveScaling()
    {
        if (_borderScaling > 0)
        {
            return _borderScaling;
        }

        double renderScaling = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;
        return WindowScaling.GetPositionScaling(renderScaling);
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);

        double scaling = ResolveScaling();
        double pixelWidth = Bounds.Width * scaling;
        double pixelHeight = Bounds.Height * scaling;
        if (pixelWidth <= 1 || pixelHeight <= 1)
        {
            return;
        }

        // Draw in physical pixel units through the centers of the outer 1-pixel ring so the stroke stays strictly
        // inside the 1-pixel frame reserved outside the recorded region at 100%, 125%, 150%, 200%, etc.
        double pixel = 1.0 / scaling;
        Rect pixelBorder = new(0.5, 0.5, pixelWidth - 1, pixelHeight - 1);
        IPen accentPen = new Pen(_accentBrush, 1, new DashStyle([5, 5], 5));

        using (context.PushRenderOptions(new RenderOptions { EdgeMode = EdgeMode.Aliased }))
        using (context.PushTransform(Matrix.CreateScale(pixel, pixel)))
        {
            context.DrawRectangle(null, BackdropPen, pixelBorder);
            context.DrawRectangle(null, accentPen, pixelBorder);
        }
    }
}
