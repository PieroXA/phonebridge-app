namespace PhoneBridge.Domain;

/// <summary>Instantánea del micrófono del teléfono (audio que llega al PC) para mostrar en la interfaz.</summary>
public readonly record struct MicrophoneStats(
    bool IsEnabled,
    bool IsConnected,
    string? Endpoint,
    long PacketsReceived,
    long PacketsLost,
    long PacketsRejected,
    long BytesReceived,
    float PeakLevel);
