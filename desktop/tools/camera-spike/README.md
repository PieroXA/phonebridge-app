# camera-spike — estudio de la cámara virtual (INI-03)

Herramienta de **estudio**, no forma parte del producto ni de `PhoneBridge.sln`. Responde a una pregunta:
¿puede una fuente de medios escrita en C# (.NET 8) cargarla Frame Server y mostrarse como cámara en Windows 11?
Criterios y límites: `docs/camara-viabilidad.md`.

| Carpeta | Qué es |
|---|---|
| `source/` | La fuente de medios COM (`IMFMediaSourceEx`, `IMFGetService`, `IKsControl`, `IMFMediaStream2`) y el patrón de prueba |
| `tool/` | `camera-spike.exe`: autoprueba, instalar/desinstalar, servir la cámara y verificar que otra app recibe imágenes |

```
dotnet build desktop/tools/camera-spike/tool
camera-spike selftest    # no toca el sistema
camera-spike changes     # lista los cambios exactos en el sistema
camera-spike status      # estado actual (solo lectura)
camera-spike install     # ADMINISTRADOR: copia a C:\ProgramData y registra la clase COM en HKLM
camera-spike serve 120   # crea la cámara (solo de la sesión) 120 s
camera-spike verify 30   # otra consola: lee 30 fotogramas y comprueba el patrón
camera-spike uninstall   # ADMINISTRADOR: lo deshace todo
```

`install` y `uninstall` solo se ejecutan con permiso expreso del usuario. Dependencia: `DirectN` (MIT), solo aquí.
