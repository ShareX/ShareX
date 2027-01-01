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
using Avalonia.Data;
using Avalonia.Headless;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using ShareX.UploadersLib;
using Xunit;

namespace ShareX.Tools.Tests;

/// <summary>
/// Types into text boxes bound like the custom uploader window: a list with a two-way selection next to an editor
/// that is only visible while an uploader is selected.
/// </summary>
public sealed class CustomUploaderEditorTests
{
    [Theory]
    [InlineData(nameof(CustomUploaderEditorItem.Name), 0)]
    [InlineData(nameof(CustomUploaderEditorItem.Name), 2)]
    [InlineData(nameof(CustomUploaderEditorItem.RequestURL), 0)]
    [InlineData(nameof(CustomUploaderEditorItem.RequestURL), 2)]
    public void TypingKeepsFocusAndChangesOnlyTheSelectedUploader(string property, int index) => Run(fixture =>
    {
        CustomUploaderEditorItem edited = fixture.ViewModel.Uploaders[index];
        fixture.ViewModel.SelectedUploader = edited;
        string[] expected = fixture.Values();
        expected[index] = property == nameof(CustomUploaderEditorItem.Name)
            ? expected[index].Replace(" ", "xyz ")
            : expected[index] + "xyz";

        TextBox box = fixture.Focus(property);
        foreach (string key in new[] { "x", "y", "z" })
        {
            fixture.Window.KeyTextInput(key);
            Dispatcher.UIThread.RunJobs();
            Assert.True(box.IsFocused);
            Assert.Same(edited, fixture.ViewModel.SelectedUploader);
        }

        Assert.Equal(expected, fixture.Values());
    });

    [Fact]
    public void TypingKeepsTheSelectedUploaderListedWhenItStopsMatchingTheSearch() => Run(fixture =>
    {
        CustomUploaderEditorItem edited = fixture.ViewModel.Uploaders[2];
        fixture.ViewModel.SearchText = "https://c.test/";
        Assert.Equal([edited], fixture.ViewModel.FilteredUploaders);

        TextBox box = fixture.Focus(nameof(CustomUploaderEditorItem.RequestURL));
        box.CaretIndex = "https://c".Length;
        fixture.Window.KeyTextInput("x");
        Dispatcher.UIThread.RunJobs();

        Assert.True(box.IsFocused);
        Assert.Same(edited, fixture.ViewModel.SelectedUploader);
        Assert.Equal([edited], fixture.ViewModel.FilteredUploaders);
        Assert.Equal(["A https://a.test/", "B https://b.test/", "C https://cx.test/"], fixture.Values());
    });

    [Fact]
    public void SearchingFiltersInOrderAndKeepsAMatchingSelection() => Run(fixture =>
    {
        CustomUploaderSettingsViewModel viewModel = fixture.ViewModel;
        CustomUploaderEditorItem[] all = viewModel.Uploaders.ToArray();
        viewModel.SelectedUploader = all[1];

        viewModel.SearchText = "b.test";
        Assert.Equal([all[1]], viewModel.FilteredUploaders);
        Assert.Same(all[1], viewModel.SelectedUploader);

        viewModel.SearchText = string.Empty;
        Assert.Equal(all, viewModel.FilteredUploaders);
        Assert.Same(all[1], viewModel.SelectedUploader);

        viewModel.SearchText = "c.test";
        Assert.Equal([all[2]], viewModel.FilteredUploaders);
        Assert.Same(all[2], viewModel.SelectedUploader);

        viewModel.SearchText = "nothing";
        Assert.Empty(viewModel.FilteredUploaders);
        Assert.Null(viewModel.SelectedUploader);
    });

    private static void Run(Action<Fixture> test)
    {
        using HeadlessUnitTestSession session = HeadlessUnitTestSession.StartNew(typeof(TestApplication));
        // Wait here instead of awaiting: a continuation can resume on the session's own thread, where disposing it never returns.
        session.Dispatch(() =>
        {
            Fixture fixture = new();
            try { test(fixture); }
            finally { fixture.Window.Close(); }
        }, CancellationToken.None).GetAwaiter().GetResult();
    }

    private sealed class Fixture
    {
        private readonly UploadersConfig _config = new() { CustomUploadersList = [] };
        private readonly StackPanel _editor = new();

        public CustomUploaderSettingsViewModel ViewModel { get; }
        public Window Window { get; }

        public Fixture()
        {
            foreach (string name in new[] { "A", "B", "C" })
            {
                CustomUploaderItem item = CustomUploaderItem.Init();
                item.Name = name;
                item.RequestURL = $"https://{name.ToLowerInvariant()}.test/";
                _config.CustomUploadersList.Add(item);
            }
            ViewModel = new CustomUploaderSettingsViewModel(_config);

            ListBox list = new();
            list.Bind(ItemsControl.ItemsSourceProperty, new Binding(nameof(ViewModel.FilteredUploaders)));
            list.Bind(ListBox.SelectedItemProperty, new Binding(nameof(ViewModel.SelectedUploader)) { Mode = BindingMode.TwoWay });
            _editor.Bind(Visual.IsVisibleProperty, new Binding(nameof(ViewModel.HasSelection)));
            foreach (string property in new[] { nameof(CustomUploaderEditorItem.Name), nameof(CustomUploaderEditorItem.RequestURL) })
            {
                TextBox box = new() { Name = property };
                box.Bind(TextBox.TextProperty, new Binding($"{nameof(ViewModel.SelectedUploader)}.{property}")
                {
                    Mode = BindingMode.TwoWay,
                    UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged
                });
                _editor.Children.Add(box);
            }

            Window = new Window { DataContext = ViewModel, Content = new StackPanel { Children = { list, _editor } } };
            Window.Show();
            Dispatcher.UIThread.RunJobs();
        }

        public string[] Values() => _config.CustomUploadersList.Select(x => $"{x.Name} {x.RequestURL}").ToArray();

        public TextBox Focus(string property)
        {
            Dispatcher.UIThread.RunJobs();
            TextBox box = _editor.Children.OfType<TextBox>().Single(x => x.Name == property);
            Assert.True(box.Focus());
            box.CaretIndex = box.Text!.Length;
            return box;
        }
    }

    private sealed class TestApplication : Application
    {
        public override void Initialize() => Styles.Add(new FluentTheme());

        public static AppBuilder BuildAvaloniaApp() =>
            AppBuilder.Configure<TestApplication>().UseHeadless(new AvaloniaHeadlessPlatformOptions());
    }
}
