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
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using SkiaSharp;

namespace ShareX.AvaloniaUI.Imaging
{
    /// <summary>
    /// Helper class for converting between Avalonia Bitmap and SKBitmap
    /// </summary>
    /// <summary>
    /// Helper class for converting between Avalonia Bitmap and SKBitmap
    /// </summary>
    public static class BitmapConversionHelpers
    {
        /// <summary>Creates a preview that fits the requested pixel size without enlarging the source.</summary>
        public static Bitmap CreatePreview(SKBitmap source, PixelSize maximumSize)
        {
            ArgumentNullException.ThrowIfNull(source);
            if (maximumSize.Width <= 0 || maximumSize.Height <= 0)
                throw new ArgumentOutOfRangeException(nameof(maximumSize));

            double scale = Math.Min(1, Math.Min((double)maximumSize.Width / source.Width,
                (double)maximumSize.Height / source.Height));
            int width = Math.Max(1, (int)Math.Round(source.Width * scale));
            int height = Math.Max(1, (int)Math.Round(source.Height * scale));
            if (width == source.Width && height == source.Height)
                return ToAvaloniBitmap(source);

            // Resize the pixels before transferring them to Avalonia. Encoding a full-size
            // PNG for a small preview makes large captures slow and blocks notification UI.
            using SKBitmap resized = source.Resize(
                new SKImageInfo(width, height, SKColorType.Bgra8888,
                    source.AlphaType == SKAlphaType.Opaque ? SKAlphaType.Opaque : SKAlphaType.Premul),
                new SKSamplingOptions(SKCubicResampler.Mitchell)) ??
                throw new InvalidOperationException("Unable to resize the image preview.");
            return ToAvaloniBitmap(resized);
        }

        /// <summary>
        /// Converts an Avalonia bitmap to a premultiplied BGRA SKBitmap.
        /// Rendered bitmaps use the platform's channel order (RGBA on macOS), so Avalonia converts the pixels when it differs.
        /// </summary>
        public static SKBitmap ToSKBitmap(Bitmap avaloniaBitmap)
        {
            ArgumentNullException.ThrowIfNull(avaloniaBitmap);

            PixelSize size = avaloniaBitmap.PixelSize;
            SKBitmap skBitmap = new(new SKImageInfo(size.Width, size.Height, SKColorType.Bgra8888, SKAlphaType.Premul));
            try
            {
                using LockedFramebuffer target = new(skBitmap.GetPixels(), size, skBitmap.RowBytes, avaloniaBitmap.Dpi,
                    PixelFormat.Bgra8888, AlphaFormat.Premul, null);
                avaloniaBitmap.CopyPixels(target);
                skBitmap.NotifyPixelsChanged();
                return skBitmap;
            }
            catch
            {
                skBitmap.Dispose();
                throw;
            }
        }

        /// <summary>
        /// Convert SKBitmap to Avalonia Bitmap using WriteableBitmap for high performance.
        /// </summary>
        public static Bitmap ToAvaloniBitmap(SKBitmap skBitmap)
        {
            ArgumentNullException.ThrowIfNull(skBitmap);
            var bitmap = new WriteableBitmap(
                new PixelSize(skBitmap.Width, skBitmap.Height), new Vector(96, 96),
                Avalonia.Platform.PixelFormat.Bgra8888, Avalonia.Platform.AlphaFormat.Premul);
            try
            {
                using var locked = bitmap.Lock();
                using SKPixmap pixels = skBitmap.PeekPixels();
                var info = new SKImageInfo(skBitmap.Width, skBitmap.Height, SKColorType.Bgra8888,
                    skBitmap.AlphaType == SKAlphaType.Opaque ? SKAlphaType.Opaque : SKAlphaType.Premul);
                if (pixels == null || !pixels.ReadPixels(info, locked.Address, locked.RowBytes))
                    throw new InvalidOperationException("Unable to convert the image pixels.");
                if (skBitmap.AlphaType == SKAlphaType.Opaque)
                {
                    // Opaque Skia buffers may leave alpha bytes undefined.
                    unsafe
                    {
                        for (int y = 0; y < info.Height; y++)
                        {
                            byte* row = (byte*)locked.Address + y * locked.RowBytes;
                            for (int x = 0; x < info.Width; x++) row[x * 4 + 3] = 255;
                        }
                    }
                }
                return bitmap;
            }
            catch
            {
                bitmap.Dispose();
                throw;
            }
        }
    }
}
