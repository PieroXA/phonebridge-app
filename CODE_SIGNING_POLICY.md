# Política de firma de código

Free code signing provided by [SignPath.io](https://about.signpath.io/), certificate by [SignPath Foundation](https://signpath.org/).

*(Esta política describe cómo se firman los binarios de PhoneBridge una vez que SignPath Foundation apruebe el proyecto.
Hasta entonces los binarios **no están firmados**: ver [`docs/firma-de-codigo.md`](docs/firma-de-codigo.md).)*

## Qué se firma

Solo binarios de Windows **compilados desde este repositorio** por el flujo
[`build-unsigned`](.github/workflows/build-unsigned.yml) de GitHub Actions: la aplicación de escritorio y sus
dependencias de código abierto (NAudio, DirectN). Nada se firma a mano ni desde un equipo personal.
Los archivos que ya vienen firmados por su autor (`adb.exe` y sus DLL, de Google) no se vuelven a firmar.

## Roles

| Rol | Persona |
|---|---|
| Autor y revisor del código | [PieroXA](https://github.com/PieroXA) |
| Aprobador de las firmas | [PieroXA](https://github.com/PieroXA) |

El proyecto tiene un único mantenedor. Cada cambio entra por Pull Request con CI en verde, y la firma de una versión
se aprueba de forma explícita en SignPath. El mantenedor activará la autenticación en dos pasos (MFA) en GitHub y en
SignPath antes de la primera firma, como exige SignPath Foundation.

## Privacidad

PhoneBridge **no envía datos a servidores de Internet** y no incluye telemetría ni estadísticas de uso. Solo transmite
audio por TCP entre el PC y el teléfono que el usuario conecta (Wi-Fi o USB con `adb reverse`). El protocolo no cifra ni
autentica: por eso el micrófono del teléfono solo se acepta si el usuario lo activa en el PC.

## Uso

Los binarios firmados identifican el origen de PhoneBridge. No se firman programas ajenos ni versiones modificadas por
terceros.

## Contacto

Dudas o abusos: abre un [issue](https://github.com/PieroXA/phonebridge-app/issues) en este repositorio.
