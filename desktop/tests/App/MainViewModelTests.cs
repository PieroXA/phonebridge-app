using System.Net.Sockets;
using PhoneBridge.Application;
using PhoneBridge.Desktop.Localization;
using PhoneBridge.Desktop.ViewModels;
using PhoneBridge.Domain;

namespace PhoneBridge.Tests.App;

public class MainViewModelTests
{
    private sealed class Rig : IDisposable
    {
        public readonly FakeTransport Transport = new();
        public readonly FakeAddresses Addresses = new();
        public readonly FakeSettingsStore Store = new();
        public readonly FakeLocalizer Localizer = new();
        public readonly FakeTheme Theme = new();
        public readonly FakeClipboard Clipboard = new();
        public readonly FakeUsbBridge Bridge = new();
        public readonly UsbLink Usb;
        public readonly TransmissionService Service;
        public readonly MainViewModel Vm;

        public Rig(bool failingCapture = false, AppSettings? initial = null)
        {
            Func<ICaptureSource> capture = failingCapture ? () => new FailingCapture() : () => new SilentCapture();
            Service = new TransmissionService(new TransmissionPipeline(capture, new NoConverterFactory()), Transport);
            Usb = new UsbLink(Bridge, StreamProtocol.DefaultPort);
            Vm = new MainViewModel(Service, Addresses, Store, Localizer, Theme, Clipboard, Usb, initial ?? new AppSettings(), a => a());
        }

        public void Dispose() { Vm.Dispose(); Usb.Dispose(); Service.Dispose(); }
    }

    [Fact]
    public void StartsIdleWithTheStartLabel()
    {
        using var rig = new Rig();
        Assert.Equal(StatusKind.Idle, rig.Vm.StatusKind);
        Assert.False(rig.Vm.IsTransmitting);
        Assert.Equal("es:action_start", rig.Vm.PrimaryLabel);
        Assert.Equal("es:status_idle_title", rig.Vm.StatusTitle);
    }

    [Fact]
    public async Task StartWaitsForThePhone_ThenIsActive_ThenStopReturnsToIdle()
    {
        using var rig = new Rig();
        rig.Vm.Start();
        Assert.Equal(StatusKind.Waiting, rig.Vm.StatusKind);
        Assert.Equal("es:action_stop", rig.Vm.PrimaryLabel);

        rig.Transport.RaiseClient("10.0.0.5:5555");
        Assert.Equal(StatusKind.Active, rig.Vm.StatusKind);
        Assert.Equal("es:status_active_title", rig.Vm.StatusTitle);

        await rig.Vm.StopAsync();
        Assert.Equal(StatusKind.Idle, rig.Vm.StatusKind);
        Assert.Equal("es:action_start", rig.Vm.PrimaryLabel);
    }

    [Fact]
    public void PortInUseShowsATypedErrorWithTheNextStep()
    {
        using var rig = new Rig();
        rig.Transport.StartError = new SocketException((int)SocketError.AddressAlreadyInUse);
        rig.Vm.Start();

        Assert.Equal(StatusKind.Error, rig.Vm.StatusKind);
        Assert.Equal("es:error_port_body(48123)", rig.Vm.StatusBody);
        Assert.False(rig.Vm.IsTransmitting);
    }

    [Fact]
    public void CaptureFailureShowsAGenericErrorAndKeepsTheRawDetailOnlyInTheTechnicalPanel()
    {
        using var rig = new Rig(failingCapture: true);
        rig.Vm.Start();

        Assert.Equal(StatusKind.Error, rig.Vm.StatusKind);
        Assert.Equal("es:error_start_body", rig.Vm.StatusBody);
        Assert.DoesNotContain("sin dispositivo", rig.Vm.StatusBody);
        Assert.Contains(rig.Vm.TechRows, r => r.Value == "sin dispositivo");
        Assert.False(rig.Transport.IsRunning); // no queda el puerto abierto a medias
    }

    [Fact]
    public void ARetryAfterAnErrorStartsNormally()
    {
        using var rig = new Rig();
        rig.Transport.StartError = new SocketException((int)SocketError.AddressAlreadyInUse);
        rig.Vm.Start();
        rig.Transport.StartError = null;

        rig.Vm.Start();

        Assert.Equal(StatusKind.Waiting, rig.Vm.StatusKind);
    }

    [Fact]
    public void AddressShowsTheFirstRealAddressAndHidesVirtualOnesFromTheAlternatives()
    {
        var rig = new Rig();
        rig.Addresses.Addresses = new()
        {
            new("192.168.1.20", "Wi-Fi", true, false),
            new("10.0.0.7", "Ethernet", true, false),
            new("172.28.128.1", "vEthernet", false, true),
        };
        using var vm2 = new MainViewModel(rig.Service, rig.Addresses, rig.Store, rig.Localizer, rig.Theme, rig.Clipboard, rig.Usb,
            new AppSettings(), a => a());

        Assert.Equal("192.168.1.20 : 48123", vm2.AddressText);
        Assert.True(vm2.HasOtherAddresses);
        Assert.Contains("10.0.0.7", vm2.OtherAddresses);
        Assert.DoesNotContain("172.28.128.1", vm2.OtherAddresses);
        rig.Dispose();
    }

    [Fact]
    public void WithoutAddressesCopyIsDisabledAndTheHintExplainsWhy()
    {
        var rig = new Rig();
        rig.Addresses.Addresses = new();
        using var vm2 = new MainViewModel(rig.Service, rig.Addresses, rig.Store, rig.Localizer, rig.Theme, rig.Clipboard, rig.Usb,
            new AppSettings(), a => a());

        Assert.Equal("es:address_none", vm2.AddressText);
        Assert.Equal("es:address_none_hint", vm2.AddressHint);
        Assert.False(vm2.CopyAddressCommand.CanExecute(null));
        rig.Dispose();
    }

    [Fact]
    public void CopyPutsTheAddressOnTheClipboardAndTheFeedbackFadesAfterAFewTicks()
    {
        using var rig = new Rig();
        rig.Vm.CopyAddressCommand.Execute(null);

        Assert.Equal(new[] { "192.168.1.20:48123" }, rig.Clipboard.Texts);
        Assert.Equal("es:action_copied", rig.Vm.CopyAddressLabel);
        for (int i = 0; i < 15; i++) rig.Vm.Tick();
        Assert.Equal("es:action_copy", rig.Vm.CopyAddressLabel);
    }

    [Fact]
    public void CopyUsbCommandUsesTheDefaultPort()
    {
        using var rig = new Rig();
        rig.Vm.CopyUsbCommand.Execute(null);
        Assert.Equal("adb reverse tcp:48123 tcp:48123", rig.Clipboard.Texts.Single());
    }

    [Fact]
    public void ChangingTheThemeAppliesAndSavesIt()
    {
        using var rig = new Rig();
        rig.Vm.Theme = ThemeMode.Dark;

        Assert.Equal(new[] { ThemeMode.Dark }, rig.Theme.Applied);
        Assert.Equal(ThemeMode.Dark, rig.Store.Saved!.Theme);
    }

    [Fact]
    public void ChangingTheLanguageAppliesSavesTheTagAndRetranslatesTheTexts()
    {
        using var rig = new Rig();
        var changed = new List<string?>();
        rig.Vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        rig.Vm.Language = AppLanguage.German;

        Assert.Equal(AppLanguage.German, rig.Localizer.Language);
        Assert.Equal("de", rig.Store.Saved!.Language);
        Assert.Equal("de:status_idle_title", rig.Vm.StatusTitle);
        Assert.Contains(string.Empty, changed);                       // todos los enlaces se releen
        Assert.Equal("de:feature_speaker", rig.Vm.HomeFeatures[0].Title);
    }

    [Fact]
    public void ChangingOnlyTheThemeKeepsFollowingTheSystemLanguage()
    {
        // Sin idioma guardado (null) la app sigue al sistema; cambiar el tema no debe fijar el idioma.
        using var rig = new Rig(initial: new AppSettings(ThemeMode.System, null));

        rig.Vm.Theme = ThemeMode.Dark;

        Assert.Equal(ThemeMode.Dark, rig.Store.Saved!.Theme);
        Assert.Null(rig.Store.Saved.Language);

        rig.Vm.Language = AppLanguage.French; // una elección explícita sí se guarda
        Assert.Equal("fr", rig.Store.Saved!.Language);
    }

    [Fact]
    public void ClientsConnectingDoNotAdvanceTheTimerDrivenCountdowns()
    {
        using var rig = new Rig();
        rig.Vm.CopyAddressCommand.Execute(null);
        var bars = rig.Vm.LevelBars;

        for (int i = 0; i < 30; i++) rig.Transport.RaiseClient(i % 2 == 0 ? "10.0.0.5:5555" : null);

        Assert.Equal("es:action_copied", rig.Vm.CopyAddressLabel); // la cuenta atrás es del temporizador
        Assert.Equal(bars, rig.Vm.LevelBars);                      // y el medidor no se desplaza
    }

    [Fact]
    public void AFailureSavingSettingsDoesNotThrowAndTheChoiceStaysApplied()
    {
        using var rig = new Rig();
        rig.Store.SaveError = new IOException("disco lleno");

        rig.Vm.Theme = ThemeMode.Light;

        Assert.Equal(ThemeMode.Light, rig.Vm.Theme);
        Assert.Equal(new[] { ThemeMode.Light }, rig.Theme.Applied);
    }

    [Fact]
    public void HomeShowsThreeFeaturesAndOnlyTheSpeakerIsAvailable()
    {
        using var rig = new Rig();
        Assert.Equal(3, rig.Vm.HomeFeatures.Count);
        Assert.Equal(ToolCatalog.All.Count, rig.Vm.Features.Count);
        Assert.Equal(new[] { "speaker" }, rig.Vm.Features.Where(f => f.IsAvailable).Select(f => f.Entry.Id));
        Assert.Equal("es:feature_mic_soon", rig.Vm.Features.Single(f => f.Entry.Id == "mic").Description);
    }

    [Fact]
    public void TheSpeakerCardFollowsTheTransmissionState()
    {
        using var rig = new Rig();
        var speaker = rig.Vm.Features[0];
        Assert.Equal("es:feature_speaker_idle", speaker.Description);
        Assert.False(speaker.ShowLevel);

        rig.Vm.Start();
        Assert.Equal("es:feature_speaker_waiting", speaker.Description);
        Assert.True(speaker.ShowLevel);

        rig.Transport.RaiseClient("10.0.0.5:5555");
        Assert.Equal("es:feature_speaker_active", speaker.Description);
    }

    [Fact]
    public void TechnicalDetailsShowTheCountersAndTheLevelBarsHaveAFixedCount()
    {
        using var rig = new Rig();
        rig.Transport.PacketsSent = 12480;
        rig.Transport.PacketsDropped = 3;
        rig.Vm.Tick();

        Assert.Equal(MainViewModel.LevelBarCount, rig.Vm.LevelBars.Length);
        Assert.All(rig.Vm.LevelBars, h => Assert.InRange(h, 3, 22));
        Assert.Contains(rig.Vm.TechRows, r => r.Label == "es:tech_dropped" && r.Value == "3");
        Assert.Contains(rig.Vm.TechRows, r => r.Label == "es:tech_port" && r.Value == "48123");
    }

    [Fact]
    public void IsClosedByDefaultTheTechnicalPanelAndUsbPanel()
    {
        using var rig = new Rig();
        Assert.False(rig.Vm.IsDetailsOpen);
        Assert.False(rig.Vm.IsUsbOpen);
        Assert.Equal(AppPage.Home, rig.Vm.Page);
    }

    // ---- USB automático (INI-05) --------------------------------------------------------------------

    private static async Task WaitUntilAsync(Func<bool> condition, int timeoutMs = 3000)
    {
        var end = Environment.TickCount64 + timeoutMs;
        while (!condition())
        {
            if (Environment.TickCount64 > end) throw new TimeoutException("La condición no se cumplió a tiempo.");
            await Task.Delay(10);
        }
    }

    [Fact]
    public void OpeningTheUsbPanelStartsWatchingThePhoneButNeverBeforeThat()
    {
        using var rig = new Rig();
        Assert.Equal(0, rig.Bridge.Tracking);       // abrir la app no arranca adb

        rig.Vm.IsUsbOpen = true;

        Assert.Equal(1, rig.Bridge.Tracking);
    }

    [Theory]
    [InlineData(UsbDeviceKind.NoDevice, "es:usb_nodevice", true, false, false)]
    [InlineData(UsbDeviceKind.Unauthorized, "es:usb_unauthorized", true, false, false)]
    [InlineData(UsbDeviceKind.Offline, "es:usb_offline", true, false, false)]
    [InlineData(UsbDeviceKind.Unavailable, "es:usb_unavailable", false, true, false)]
    [InlineData(UsbDeviceKind.Ready, "es:usb_ready", false, false, false)]
    public void EachPhoneStateHasPlainTextAndTheRightHelp(UsbDeviceKind kind, string text, bool guide, bool manual, bool retry)
    {
        using var rig = new Rig();
        rig.Bridge.Set(new UsbDevice(kind, kind == UsbDeviceKind.Ready ? "R5CT123" : null));

        Assert.Equal(text, rig.Vm.UsbStatusText);
        Assert.Equal(guide, rig.Vm.UsbShowGuide);
        Assert.Equal(manual, rig.Vm.UsbShowManual);
        Assert.Equal(retry, rig.Vm.UsbShowRetry);
    }

    [Fact]
    public async Task StartingTheTransmissionWithAReadyPhoneLinksItWithoutAnyCommand()
    {
        using var rig = new Rig();
        rig.Bridge.Set(new UsbDevice(UsbDeviceKind.Ready, "R5CT123"));

        rig.Vm.Start();

        await WaitUntilAsync(() => rig.Vm.UsbStatus == UsbLinkStatus.Linked);
        Assert.Equal("es:usb_linked", rig.Vm.UsbStatusText);
        Assert.Equal(new[] { ("R5CT123", 48123) }, rig.Bridge.Connects);
        Assert.Equal(1, rig.Bridge.Tracking);       // iniciar la transmisión también activa la vigilancia
    }

    [Fact]
    public async Task AMissingAppOffersRetryAndAnAdbFailureOffersTheManualCommandToo()
    {
        using var rig = new Rig();
        rig.Bridge.OnConnect = () => Task.FromResult(UsbLaunchResult.AppNotInstalled);
        rig.Bridge.Set(new UsbDevice(UsbDeviceKind.Ready, "R5CT123"));
        rig.Vm.Start();

        await WaitUntilAsync(() => rig.Vm.UsbStatus == UsbLinkStatus.AppMissing);
        Assert.Equal("es:usb_app_missing", rig.Vm.UsbStatusText);
        Assert.True(rig.Vm.UsbShowRetry);
        Assert.False(rig.Vm.UsbShowManual);

        rig.Bridge.OnConnect = () => throw new IOException("boom");
        rig.Vm.UsbRetryCommand.Execute(null);

        await WaitUntilAsync(() => rig.Vm.UsbStatus == UsbLinkStatus.Failed);
        Assert.True(rig.Vm.UsbShowRetry);
        Assert.True(rig.Vm.UsbShowManual);          // si adb falla, queda el comando de siempre
        await WaitUntilAsync(() => rig.Vm.TechRows.Any(r => r.Value.Contains("boom"))); // el motivo técnico va en «Detalles técnicos»
    }

    [Fact]
    public async Task StoppingTheTransmissionStopsLinkingNewPhones()
    {
        using var rig = new Rig();
        rig.Vm.Start();
        await rig.Vm.StopAsync();

        rig.Bridge.Set(new UsbDevice(UsbDeviceKind.Ready, "R5CT123"));
        await Task.Delay(100);

        Assert.Empty(rig.Bridge.Connects);
        Assert.Equal(UsbLinkStatus.DeviceReady, rig.Vm.UsbStatus);
    }
}
