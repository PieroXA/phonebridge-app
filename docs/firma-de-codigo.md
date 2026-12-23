# Firma de código

**Estado: sin firmar.** Smart App Control (Windows 11) solo deja ejecutar binarios firmados con un certificado de una CA
del Programa de Raíces de Confianza de Microsoft o que su nube reconozca. La cámara virtual (INI-07) la carga el servicio
*Frame Server*, que aplica la misma regla, así que **sin firma no hay cámara virtual**
([`camara-viabilidad.md`](camara-viabilidad.md)).

## Ruta elegida

**SignPath Foundation** (gratis para código abierto): el repositorio es público y tiene licencia MIT. El certificado queda
a nombre de SignPath Foundation. Las condiciones salen de fuentes de terceros: **confirmarlas en
[about.signpath.io/product/open-source](https://about.signpath.io/product/open-source) al solicitar**.

Azure Artifact Signing se descartó: Microsoft lo limita a individuos de EE. UU. y Canadá, y México no está entre los países
de organizaciones ([guía](https://learn.microsoft.com/en-us/azure/artifact-signing/quickstart)). Un certificado autofirmado no
sirve. Alternativa de pago si SignPath rechaza el proyecto: certificado OV individual de una CA (p. ej. Certum, 115–209 USD
al año según revendedores; **sin confirmar** que acepte México ni que sirva para Smart App Control).

## Qué hay que firmar

Medido con `dotnet publish -c Release -r win-x64` y `Get-AuthenticodeSignature` (2026-12-23):

| Artefacto | Binarios sin firmar |
|---|---|
| `unsigned-desktop` | `PhoneBridge.Desktop.exe`, `PhoneBridge.Desktop.dll`, `PhoneBridge.Domain.dll`, `PhoneBridge.Application.dll`, `PhoneBridge.Infrastructure.dll` y las de **NAudio** (`NAudio.dll`, `.Core`, `.Asio`, `.Midi`, `.Wasapi`, `.WinForms`, `.WinMM`) |
| `unsigned-camera-source` | `PhoneBridge.CameraSpike.Source.comhost.dll`, `PhoneBridge.CameraSpike.Source.dll`, `DirectN.dll` |
| Ya firmados por Google (no se tocan) | `adb.exe`, `AdbWinApi.dll`, `AdbWinUsbApi.dll` |

**Las DLL de terceros (NAudio, DirectN) tampoco vienen firmadas**, y Smart App Control exige firmar *todos* los binarios
que se cargan. Pregunta abierta para SignPath: ¿firman DLL de código abierto de terceros incluidas en el artefacto? Si no:
compilarlas desde sus fuentes (ambas MIT) dentro del flujo, o quitarlas.

## Pasos

| # | Paso | Quién | Estado |
|---|---|---|---|
| 1 | Licencia MIT y repositorio público | hecho | ✅ |
| 2 | Política de firma pública ([`CODE_SIGNING_POLICY.md`](../CODE_SIGNING_POLICY.md)) | hecho | ✅ |
| 3 | Flujo que publica los binarios sin firmar ([`build-unsigned.yml`](../.github/workflows/build-unsigned.yml)) | hecho | ✅ (ejecutado en Actions el 2026-12-23: artefactos `unsigned-desktop` y `unsigned-camera-source`) |
| 4 | Activar MFA en GitHub y en SignPath | usuario | pendiente |
| 5 | Solicitar el proyecto en SignPath Foundation (espera de 1–2 semanas según un informe) | usuario | pendiente |
| 6 | Instalar la app de SignPath en el repo y añadir al flujo la acción `signpath/github-action-submit-signing-request` con los identificadores (secretos del repo) | Claude, con los datos de SignPath | pendiente |
| 7 | Repetir la prueba de INI-03 con los binarios firmados (`camera-spike install`/`verify`): **necesita permiso expreso** (UAC, `HKLM`) | usuario + Claude | pendiente |

## Lo que sigue sin saberse

- Si Frame Server carga un componente .NET (comhost) ya firmado: solo la prueba del paso 7 lo responde.
- Si una firma válida pasa Smart App Control al instante: la reputación puede tardar en acumularse.
