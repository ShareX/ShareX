using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Skia;
using ShareX.AvaloniaUI.Imaging;
using SkiaSharp;
using System.Runtime.InteropServices;
using Xunit;

namespace ShareX.ImageEditor.Tests;

public sealed class BitmapConversionHelpersTests
{
    static BitmapConversionHelpersTests()
    {
        SkiaPlatform.Initialize();
    }

    // macOS renders to RGBA, Windows and Linux to BGRA.
    [Theory]
    [InlineData(true, AlphaFormat.Premul)]
    [InlineData(false, AlphaFormat.Premul)]
    [InlineData(true, AlphaFormat.Opaque)]
    [InlineData(false, AlphaFormat.Opaque)]
    [InlineData(true, AlphaFormat.Unpremul)]
    [InlineData(false, AlphaFormat.Unpremul)]
    public void ToSKBitmapKeepsRedAndBlueForEveryChannelOrder(bool rgba, AlphaFormat alphaFormat)
    {
        SKColor[] expected = [SKColors.Red, SKColors.Lime, SKColors.Blue, new(10, 120, 230), SKColors.White, SKColors.Black];
        using WriteableBitmap source = new(new PixelSize(3, 2), new Vector(96, 96),
            rgba ? PixelFormat.Rgba8888 : PixelFormat.Bgra8888, alphaFormat);

        using (ILockedFramebuffer frame = source.Lock())
        {
            for (int i = 0; i < expected.Length; i++)
            {
                SKColor c = expected[i];
                byte[] pixel = rgba ? [c.Red, c.Green, c.Blue, 255] : [c.Blue, c.Green, c.Red, 255];
                Marshal.Copy(pixel, 0, frame.Address + (i / 3 * frame.RowBytes) + (i % 3 * 4), 4);
            }
        }

        using SKBitmap result = BitmapConversionHelpers.ToSKBitmap(source);

        Assert.Equal(SKColorType.Bgra8888, result.ColorType);
        Assert.Equal(expected, result.Pixels);
    }
}
