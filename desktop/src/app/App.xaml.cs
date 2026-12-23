using System.Globalization;
using System.Windows;
using PhoneBridge.Application;
using PhoneBridge.Domain;
using PhoneBridge.Desktop.Localization;
using PhoneBridge.Desktop.Services;
using PhoneBridge.Desktop.ViewModels;
using PhoneBridge.Infrastructure;

namespace PhoneBridge.Desktop;

/// <summary>Raíz de composición: aquí se eligen los adaptadores y se conectan a los puertos.</summary>
public partial class App : System.Windows.Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Ranuras de tema e idioma: se rellenan antes de crear la ventana para que no haya parpadeo.
        var themeSlot = new ResourceDictionary();
        var stringsSlot = new ResourceDictionary();
        Resources.MergedDictionaries.Insert(0, themeSlot);
        Resources.MergedDictionaries.Insert(1, stringsSlot);

        var store = new JsonSettingsStore(JsonSettingsStore.DefaultPath());
        var settings = store.Load();

        var localizer = new Localizer(stringsSlot);
        localizer.SetLanguage(settings.Language is null
            ? AppLanguageExtensions.FromTag(CultureInfo.CurrentUICulture.Name)
            : AppLanguageExtensions.FromTag(settings.Language));
        var theme = new ThemeService(themeSlot);
        theme.Apply(settings.Theme);

        var pipeline = new TransmissionPipeline(
            captureFactory: () => new WasapiCaptureSource(),
            converterFactory: new WdlPcmConverterFactory());
        var service = new TransmissionService(pipeline, new TcpPacketServer());
        var usb = new UsbLink(new AdbUsbBridge(AdbUsbBridge.DefaultAdbPath()), StreamProtocol.DefaultPort);

        var viewModel = new MainViewModel(
            service, new LocalNetworkInfo(), store, localizer, theme, new ClipboardService(), usb,
            settings, action => Dispatcher.BeginInvoke(action));

        var window = new MainWindow(viewModel);
        window.Closed += (_, _) =>
        {
            viewModel.Dispose();
            usb.Dispose(); // detiene el servidor adb solo si lo arrancó PhoneBridge
            service.Dispose();
            theme.Dispose();
        };
        window.Show();

        if (Environment.GetCommandLineArgs().Contains("--autostart"))
            viewModel.Start();
    }
}
