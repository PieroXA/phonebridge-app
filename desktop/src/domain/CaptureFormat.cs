namespace PhoneBridge.Domain;

/// <summary>
/// Formato del audio capturado tal como lo entrega el dispositivo, sin tipos de ninguna
/// biblioteca (así el núcleo no depende de NAudio). Los bytes son little-endian entrelazados.
/// </summary>
public readonly record struct CaptureFormat(int SampleRate, int Channels, int BitsPerSample, bool IsFloat);
