using PhoneBridge.Application;
using PhoneBridge.Infrastructure;

namespace PhoneBridge.Tests.Infrastructure;

public class AdbUsbBridgeTests
{
    private const string Missing = @"C:\no-existe\adb.exe";

    private static async Task WaitUntil(Func<bool> condition, int timeoutMs = 5000)
    {
        var end = Environment.TickCount64 + timeoutMs;
        while (!condition())
        {
            if (Environment.TickCount64 > end) throw new TimeoutException("La condición no se cumplió a tiempo.");
            await Task.Delay(20);
        }
    }

    [Fact]
    public async Task TrackingReportsEachDeviceStateAsItChanges()
    {
        using var adb = new FakeAdbServer();
        using var bridge = new AdbUsbBridge(Missing, adb.Port);
        bridge.StartTracking();

        await WaitUntil(() => bridge.Device.Kind == UsbDeviceKind.NoDevice);   // servidor sin dispositivos
        adb.SetDevices("R5CT123\tunauthorized\n");
        await WaitUntil(() => bridge.Device.Kind == UsbDeviceKind.Unauthorized);
        adb.SetDevices("R5CT123\toffline\n");
        await WaitUntil(() => bridge.Device.Kind == UsbDeviceKind.Offline);
        adb.SetDevices("R5CT123\tdevice\n");
        await WaitUntil(() => bridge.Device.Kind == UsbDeviceKind.Ready);
        Assert.Equal("R5CT123", bridge.Device.Serial);
        adb.SetDevices("");
        await WaitUntil(() => bridge.Device.Kind == UsbDeviceKind.NoDevice);
    }

    [Fact]
    public async Task AReadyDeviceBeatsAnUnauthorizedOne()
    {
        using var adb = new FakeAdbServer();
        using var bridge = new AdbUsbBridge(Missing, adb.Port);
        adb.SetDevices("AAA\tunauthorized\nBBB\tdevice\n");
        bridge.StartTracking();
        await WaitUntil(() => bridge.Device.Kind == UsbDeviceKind.Ready);
        Assert.Equal("BBB", bridge.Device.Serial);
    }

    [Fact]
    public async Task ConnectOpensTheReverseTunnelThenLaunchesThePhoneAppWithTheAutoConnectOrder()
    {
        using var adb = new FakeAdbServer();
        using var bridge = new AdbUsbBridge(Missing, adb.Port);

        var result = await bridge.ConnectAsync("R5CT123", 48123);

        Assert.Equal(UsbLaunchResult.Launched, result);
        Assert.Contains("host:transport:R5CT123", adb.Requests);
        Assert.Contains("reverse:forward:tcp:48123;tcp:48123", adb.Requests);
        Assert.Contains(
            "shell:am start -n com.phonebridge/.presentation.MainActivity --ez pb.autoconnect true --es pb.host 127.0.0.1 --ei pb.port 48123",
            adb.Requests);
    }

    [Fact]
    public async Task AMissingPhoneAppIsReportedNotTreatedAsAFailure()
    {
        using var adb = new FakeAdbServer
        {
            ShellOutput = "Starting: Intent { cmp=com.phonebridge/.presentation.MainActivity }\nError type 3\nError: Activity class {com.phonebridge/com.phonebridge.presentation.MainActivity} does not exist.\n",
        };
        using var bridge = new AdbUsbBridge(Missing, adb.Port);

        Assert.Equal(UsbLaunchResult.AppNotInstalled, await bridge.ConnectAsync("R5CT123", 48123));
    }

    [Fact]
    public async Task AFailedReverseSurfacesAdbsReasonAsAnIOException()
    {
        using var adb = new FakeAdbServer { ReverseFailure = "more than one device/emulator" };
        using var bridge = new AdbUsbBridge(Missing, adb.Port);

        var ex = await Assert.ThrowsAsync<IOException>(() => bridge.ConnectAsync("R5CT123", 48123));
        Assert.Contains("more than one device", ex.Message);
    }

    [Fact]
    public async Task TrackingRecoversWhenTheAdbServerDropsTheConnection()
    {
        using var adb = new FakeAdbServer();
        using var bridge = new AdbUsbBridge(Missing, adb.Port);
        bridge.StartTracking();
        adb.SetDevices("R5CT123\tdevice\n");
        await WaitUntil(() => bridge.Device.Kind == UsbDeviceKind.Ready);

        adb.DropTrackers();                          // el servidor adb se reinició
        adb.SetDevices("OTRO999\tdevice\n");

        await WaitUntil(() => bridge.Device.Serial == "OTRO999", timeoutMs: 8000);
    }

    [Fact]
    public async Task WithNoAdbServerAndNoBinaryTheStateIsUnavailableWithTheReason()
    {
        using var probe = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        probe.Start();
        int freePort = ((System.Net.IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();                                // nadie escucha en ese puerto

        using var bridge = new AdbUsbBridge(Missing, freePort);
        bridge.StartTracking();

        await WaitUntil(() => bridge.Device.Kind == UsbDeviceKind.Unavailable);
        Assert.Contains("adb", bridge.Device.Detail, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void TheDeviceListIsParsedByPriority()
    {
        Assert.Equal(UsbDeviceKind.NoDevice, AdbUsbBridge.ParseDevices("").Kind);
        Assert.Equal(UsbDeviceKind.Offline, AdbUsbBridge.ParseDevices("A\toffline\n").Kind);
        Assert.Equal(UsbDeviceKind.Unauthorized, AdbUsbBridge.ParseDevices("A\toffline\nB\tunauthorized\n").Kind);
        Assert.Equal("C", AdbUsbBridge.ParseDevices("A\toffline\nB\tunauthorized\nC\tdevice\n").Serial);
    }
}
