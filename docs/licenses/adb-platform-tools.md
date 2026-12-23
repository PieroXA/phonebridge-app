# adb (Android SDK Platform-Tools) incluido en la app de Windows

PhoneBridge incluye el cliente/servidor `adb` de Google para abrir el túnel USB (`adb reverse`) sin que el usuario
escriba comandos (INI-05). Es un binario de terceros: **no se modifica**.

| Dato | Valor |
|---|---|
| Origen | `https://dl.google.com/android/repository/platform-tools-latest-windows.zip` (descargado el 2026-12-12) |
| Versión | Platform-Tools `37.0.3` (`adb version`: 1.0.41, 37.0.3-16887417) |
| SHA-1 del zip | `7fea85bc18d0480bc81d3603952d666f49496e5a` (coincide con el de `repository2-3.xml` de Google para `platform-tools_r37.0.3-win.zip`) |
| SHA-256 del zip | `89d108360a3bf2924d3bea837239edaccc22fd6ff5befd3787c4348a9fe4f09d` |
| Firma | los tres archivos tienen firma Authenticode válida de `Google LLC` |
| Licencia | Apache License 2.0; avisos de terceros en `desktop/third_party/adb/NOTICE.txt` |
| Dónde vive | `desktop/third_party/adb/` (se copia junto al ejecutable, carpeta `adb`) |

## Archivos (SHA-256)

| Archivo | SHA-256 |
|---|---|
| `adb.exe` | `BAE5CE98846B19CAA74A34900850CAA8B21D01976932B2AD83BAEB5DE5651AEE` |
| `AdbWinApi.dll` | `ED20ABFB8B423029A2278D3947C1A1235774AFD1B0E0E08405591E6F1D237A49` |
| `AdbWinUsbApi.dll` | `AC658211AC7991CE581F4F2EFFF86358ABDCA8EB1BC0F38D7686CBF4215F7C1F` |

Una prueba (`AdbBinaryTests`) comprueba estos hashes: si alguien cambia un archivo sin actualizar este documento,
falla.

## Actualizar

Descargar el zip de Google en una carpeta aislada, verificar el SHA-1 contra `repository2-3.xml`, comprobar la firma
(`Get-AuthenticodeSignature`), copiar los 3 archivos y `NOTICE.txt`, y actualizar esta tabla y la prueba.
