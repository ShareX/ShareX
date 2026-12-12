using ShareX.HelpersLib;
using ShareX.Platform;
using Xunit;

namespace ShareX.Tools.Tests;

public sealed class HotkeyRegistrarTests
{
    [Fact]
    public void ReRegisteringUnregisteredHotkeyReusesLowestFreeId()
    {
        var service = new RecordingHotkeyService();
        using var registrar = new HotkeyRegistrar(service, () => 0, action => action());

        var first = new HotkeyInfo(InputKey.Control | InputKey.Shift | InputKey.D1);
        var second = new HotkeyInfo(InputKey.Control | InputKey.Shift | InputKey.D2);

        registrar.RegisterHotkey(first);
        registrar.RegisterHotkey(second);

        Assert.Equal((ushort)1, first.ID);
        Assert.Equal((ushort)2, second.ID);

        Assert.True(registrar.UnregisterHotkey(first));
        Assert.Equal((ushort)0, first.ID);

        registrar.RegisterHotkey(first);
        Assert.Equal((ushort)1, first.ID);
        Assert.Equal(new[] { 1, 2, 1 }, service.RegisteredIds);
    }

    private sealed class RecordingHotkeyService : IHotkeyService
    {
        public List<int> RegisteredIds { get; } = [];
        public FeatureSupport Support => FeatureSupport.Supported;
        public event EventHandler<HotkeyPressedEventArgs>? HotkeyPressed { add { } remove { } }

        public HotkeyRegistrationStatus Register(int id, PlatformHotkey hotkey)
        {
            RegisteredIds.Add(id);
            return HotkeyRegistrationStatus.Registered;
        }

        public bool Unregister(int id) => true;
        public void UnregisterAll() { }
        public void Dispose() { }
    }
}
