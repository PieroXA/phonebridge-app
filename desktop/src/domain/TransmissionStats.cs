namespace PhoneBridge.Domain;

/// <summary>Instantánea de la transmisión para mostrar en la interfaz.</summary>
public readonly record struct TransmissionStats(
    bool IsRunning,
    bool HasClient,
    string? ClientEndpoint,
    long PacketsSent,
    long BytesSent,
    long PacketsDropped,
    float PeakLevel);
