using PhoneBridge.Application;

namespace PhoneBridge.Tests.Application;

public class UsbLinkTests
{
    private sealed class FakeBridge : IUsbBridge
    {
        public UsbDevice Device { get; private set; } = new(UsbDeviceKind.NoDevice);
        public event Action<UsbDevice>? DeviceChanged;
        public int Tracking;
        public readonly List<(string Serial, int Port)> Connects = new();
        public Func<Task<UsbLaunchResult>> OnConnect = () => Task.FromResult(UsbLaunchResult.Launched);

        public void StartTracking() => Tracking++;
        public Task<UsbLaunchResult> ConnectAsync(string serial, int port, CancellationToken ct = default)
        {
            lock (Connects) Connects.Add((serial, port));
            return OnConnect();
        }
        public void Set(UsbDevice d) { Device = d; DeviceChanged?.Invoke(d); }
        public void Dispose() { }
    }

    private static readonly UsbDevice Phone = new(UsbDeviceKind.Ready, "R5CT123");

    private static async Task WaitUntil(Func<bool> condition, int timeoutMs = 3000)
    {
        var end = Environment.TickCount64 + timeoutMs;
        while (!condition())
        {
            if (Environment.TickCount64 > end) throw new TimeoutException("La condición no se cumplió a tiempo.");
            await Task.Delay(10);
        }
    }

    private static int ConnectCount(FakeBridge b) { lock (b.Connects) return b.Connects.Count; }

    [Fact]
    public void TheStatusFollowsTheDeviceUntilTransmissionStarts()
    {
        var bridge = new FakeBridge();
        using var link = new UsbLink(bridge, 48123);
        Assert.Equal(UsbLinkStatus.NoDevice, link.Status);

        bridge.Set(new UsbDevice(UsbDeviceKind.Unauthorized));
        Assert.Equal(UsbLinkStatus.Unauthorized, link.Status);
        bridge.Set(new UsbDevice(UsbDeviceKind.Offline));
        Assert.Equal(UsbLinkStatus.Offline, link.Status);
        bridge.Set(new UsbDevice(UsbDeviceKind.Unavailable, Detail: "sin adb"));
        Assert.Equal(UsbLinkStatus.Unavailable, link.Status);
        Assert.Equal("sin adb", link.Detail);
        bridge.Set(Phone);
        Assert.Equal(UsbLinkStatus.DeviceReady, link.Status);
        Assert.Equal(0, ConnectCount(bridge)); // sin transmisión no se abre nada en el teléfono
    }

    [Fact]
    public async Task AReadyPhoneIsConnectedAsSoAsTheServerRuns()
    {
        var bridge = new FakeBridge();
        using var link = new UsbLink(bridge, 48123);
        bridge.Set(Phone);

        link.SetTransmitting(true);

        await WaitUntil(() => link.Status == UsbLinkStatus.Linked);
        Assert.Equal(new[] { ("R5CT123", 48123) }, bridge.Connects);
    }

    [Fact]
    public async Task PluggingTheCableInWhileTransmittingConnectsWithoutAnyAction()
    {
        var bridge = new FakeBridge();
        using var link = new UsbLink(bridge, 48123);
        link.SetTransmitting(true);

        bridge.Set(Phone);

        await WaitUntil(() => link.Status == UsbLinkStatus.Linked);
    }

    [Fact]
    public async Task ReplugTheCableRepeatsTheTunnel()
    {
        var bridge = new FakeBridge();
        using var link = new UsbLink(bridge, 48123);
        link.SetTransmitting(true);
        bridge.Set(Phone);
        await WaitUntil(() => link.Status == UsbLinkStatus.Linked);

        bridge.Set(new UsbDevice(UsbDeviceKind.NoDevice));
        Assert.Equal(UsbLinkStatus.NoDevice, link.Status);
        bridge.Set(Phone);

        await WaitUntil(() => ConnectCount(bridge) == 2 && link.Status == UsbLinkStatus.Linked);
    }

    [Fact]
    public async Task AMissingAppIsReportedAndRetryConnectsOnceInstalled()
    {
        var bridge = new FakeBridge { OnConnect = () => Task.FromResult(UsbLaunchResult.AppNotInstalled) };
        using var link = new UsbLink(bridge, 48123);
        bridge.Set(Phone);
        link.SetTransmitting(true);
        await WaitUntil(() => link.Status == UsbLinkStatus.AppMissing);

        bridge.OnConnect = () => Task.FromResult(UsbLaunchResult.Launched); // el usuario instaló la app
        link.Retry();

        await WaitUntil(() => link.Status == UsbLinkStatus.Linked);
    }

    [Fact]
    public async Task AnAdbFailureIsShownAsFailedWithItsReason()
    {
        var bridge = new FakeBridge { OnConnect = () => throw new IOException("cannot bind listener") };
        using var link = new UsbLink(bridge, 48123);
        bridge.Set(Phone);
        link.SetTransmitting(true);

        await WaitUntil(() => link.Status == UsbLinkStatus.Failed);
        Assert.Equal("cannot bind listener", link.Detail);
    }

    [Fact]
    public async Task AResultFromAnOldAttemptIsDiscardedWhenTheDeviceChangedMeanwhile()
    {
        var gate = new TaskCompletionSource<UsbLaunchResult>();
        var bridge = new FakeBridge { OnConnect = () => gate.Task };
        using var link = new UsbLink(bridge, 48123);
        bridge.Set(Phone);
        link.SetTransmitting(true);
        await WaitUntil(() => link.Status == UsbLinkStatus.Connecting);

        bridge.Set(new UsbDevice(UsbDeviceKind.NoDevice)); // se desconecta mientras se conecta
        gate.SetResult(UsbLaunchResult.Launched);
        await Task.Delay(100);

        Assert.Equal(UsbLinkStatus.NoDevice, link.Status); // un resultado tardío no pisa el estado real
    }

    [Fact]
    public async Task StoppingAndRestartingTheTransmissionRepeatsTheOrder()
    {
        var bridge = new FakeBridge();
        using var link = new UsbLink(bridge, 48123);
        bridge.Set(Phone);
        link.SetTransmitting(true);
        await WaitUntil(() => link.Status == UsbLinkStatus.Linked);

        link.SetTransmitting(false);
        Assert.Equal(UsbLinkStatus.DeviceReady, link.Status);
        link.SetTransmitting(true);

        await WaitUntil(() => ConnectCount(bridge) == 2);
    }

    [Fact]
    public void StartTrackingIsForwardedToTheBridge()
    {
        var bridge = new FakeBridge();
        using var link = new UsbLink(bridge, 48123);
        link.StartTracking();
        Assert.Equal(1, bridge.Tracking);
    }
}
