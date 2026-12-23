using System.Runtime.InteropServices;
using System.Windows;

namespace PhoneBridge.Desktop.Services;

public sealed class ClipboardService : IClipboardService
{
    public void SetText(string text)
    {
        try
        {
            Clipboard.SetText(text);
        }
        catch (COMException)
        {
            // El portapapeles lo tenía abierto otro programa: no es grave, el usuario vuelve a pulsar Copiar.
        }
    }
}
