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

using ShareX.Platform;
using Xunit;

namespace ShareX.Tools.Tests;

public sealed class VideoTrimmerPreviewTests
{
    [Fact]
    public async Task LoadFramePreviewContinuesPastFrameErrorsAndSkipsSpuriousSeek()
    {
        using VideoTrimmerViewModel viewModel = new("ffmpeg", getSupport: () => FeatureSupport.Supported);
        viewModel.Duration = 10;
        viewModel.Position = 5;

        List<double> requestedPositions = [];
        await viewModel.LoadFramePreviewAsync(
            "video.mp4",
            CancellationToken.None,
            (_, _) => Task.FromResult(120d),
            (_, position, _) =>
            {
                requestedPositions.Add(position);
                if (requestedPositions.Count == 3)
                {
                    throw new InvalidOperationException("decode failed");
                }
                return Task.FromResult<byte[]>([1]);
            },
            _ => null);

        Assert.Equal(120d, viewModel.Duration);
        Assert.Equal(120d, viewModel.End);
        Assert.Equal(0d, viewModel.Position);
        Assert.Equal(12, requestedPositions.Count);
        Assert.Equal(Enumerable.Range(0, 12).Select(i => 120d * i / 12), requestedPositions);
        Assert.Equal(string.Empty, viewModel.StatusText);
    }

    [Fact]
    public async Task LoadFramePreviewPropagatesCancellation()
    {
        using VideoTrimmerViewModel viewModel = new("ffmpeg", getSupport: () => FeatureSupport.Supported);
        using CancellationTokenSource cts = new();
        int calls = 0;

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => viewModel.LoadFramePreviewAsync(
            "video.mp4",
            cts.Token,
            (_, _) => Task.FromResult(60d),
            (_, _, token) =>
            {
                calls++;
                cts.Cancel();
                token.ThrowIfCancellationRequested();
                return Task.FromResult<byte[]>([1]);
            },
            _ => null));

        Assert.Equal(1, calls);
    }
}
