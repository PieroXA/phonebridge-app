# PhoneBridge — reglas del proyecto

Une un teléfono Android con un PC con Windows; la primera herramienta es la bocina (audio por TCP, Wi-Fi o
`adb reverse`) y el producto crecerá con más herramientas. Antes se llamaba *PC Speaker*.
Estas reglas son de cumplimiento obligatorio. El detalle está en `docs/`.

@docs/workflow.md
@docs/architecture.md
@docs/versioning.md

## Estructura de carpetas (fija)

```
android/   app Android (Kotlin, Compose, Gradle)
desktop/   app Windows (.NET 8, WPF)   → src/ tests/ tools/
docs/      reglas, arquitectura, protocolo, hoja de ruta
```

- Solo `android/`, `desktop/` y `docs/` en la raíz. Nada de nombres compuestos o con prefijo
  (`PhoneBridge.Algo`) en carpetas; los nombres de proyecto/ensamblado sí pueden llevar prefijo.
- Dentro de cada lado: `src/` (código), `tests/` (pruebas), `tools/` (herramientas de verificación).

## Cómo se programa (obligatorio)

Antes de escribir, modificar o revisar código se aplica la skill
[`clean-code-principles`](.claude/skills/clean-code-principles/SKILL.md): patrones y buenas
prácticas adaptados a C# y Kotlin, arquitectura Clean + Hexagonal, audio en tiempo real, errores y
pruebas. Se cumple junto con el principio opuesto: **no sobreingenierizar** (`core-yagni`, `core-kiss`).
Una excepción a una regla es una decisión: se pregunta (ver `docs/workflow.md`).

Antes de diseñar, modificar o revisar **pantallas o componentes de UI** (Android Compose, Windows WPF) se
aplica además la skill [`ui-ux-guidelines`](.claude/skills/ui-ux-guidelines/SKILL.md): accesibilidad,
estados, tokens de tema, interfaz amigable y un shell extensible (el producto crecerá con más funciones).

## Reglas esenciales (resumen)

1. **Siempre preguntar antes de decidir** (`AskUserQuestion`). Ver `docs/workflow.md` para qué cuenta como decisión.
2. **Loop de trabajo**: proponer → preguntar decisiones → implementar → verificar → informar → preguntar siguiente paso.
3. **Arquitectura**: Clean Architecture + puertos y adaptadores (hexagonal). La regla de dependencia no se rompe. Ver `docs/architecture.md`.
4. **Nada se da por hecho sin verificar**: compilar, probar y ejecutar antes de afirmar; separar en el informe lo verificado de lo no verificado.
5. **Una fase o iniciativa (`INI-NN`) no empieza sin criterios de aceptación escritos y aprobados** (`docs/roadmap.md`, las iniciativas (se llevan fuera de este repositorio)).
6. **El protocolo está duplicado** (`StreamProtocol.cs` y `StreamProtocol.kt`): se cambian juntos, con versión nueva y pruebas (`docs/protocol.md`).
7. **No dejar procesos ni recursos abiertos**: parar lo que se arranque (emulador, servidores, adb).
8. **Versiones y merges**: SemVer (`0.x` hasta la Fase 6), Conventional Commits, ramas + Pull Request numerado con squash, etiqueta `vX.Y.Z` + Release + `CHANGELOG.md` por versión. No se hace commit directo a `main`. Ver `docs/versioning.md`.

## Comandos de verificación

```
cd desktop && dotnet test                                   # pruebas Windows
cd android && gradlew.bat testDebugUnitTest                 # pruebas Android (PowerShell; ANDROID_HOME=%LOCALAPPDATA%\Android\Sdk)
dotnet run --project desktop/tools/probe -- selftest        # WASAPI real → TCP (suena un tono)
```

## Entorno

- Windows 11, PowerShell. **No hay Python.** Gradle y adb se ejecutan desde PowerShell.
- El PC del usuario suele reproducir otro audio: las pruebas de loopback deben tolerar audio ambiente.
- Emuladores siempre con `-no-audio` (si no, WASAPI loopback los recaptura y hay realimentación).
- Avisar antes de reproducir sonido por los altavoces del usuario.
