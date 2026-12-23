---
name: ui-ux-guidelines
description: Guías de interfaz y experiencia de usuario de PhoneBridge (Android Compose/Material 3 y Windows WPF .NET 8) - accesibilidad, tamaños táctiles, estados, tokens de color y tipografía, modo oscuro, movimiento, y una interfaz amigable y extensible que crecerá con nuevas funciones. Úsala SIEMPRE antes de diseñar, modificar o revisar cualquier pantalla o componente de UI de la app Android o de la app Windows. Triggers - "pantalla", "interfaz", "UI", "UX", "diseño", "Compose", "XAML", "accesibilidad", "tema", "modo oscuro", "auditar UI".
license: MIT
metadata:
  author: Adaptada de nextlevelbuilder/ui-ux-pro-max-skill (MIT) para PhoneBridge
  version: "1.0.0"
---

# Guías de UI/UX — PhoneBridge

Aplican a `android/` (Kotlin, Compose, Material 3) y `desktop/` (.NET 8, WPF). Se usan **antes de
diseñar** una pantalla o componente y se verifican al revisarla (paso *Verificar* del loop,
`docs/workflow.md`). Conviven con `clean-code-principles` (la UI vive en `presentation`, sin lógica
de negocio) y con el principio de **no sobreingenierizar**: no se añade un sistema de diseño más
grande que lo que las pantallas reales necesitan.

## Cuándo aplicar

- Al crear o cambiar una pantalla, diálogo o componente visual.
- Al elegir colores, tipografía, espaciado, iconos o animaciones.
- Al revisar accesibilidad, estados (cargando, error, vacío) o modo oscuro.
- Al añadir una función nueva al producto (ver "Producto que crece").

No aplica a lógica de audio, protocolo ni red, salvo que cambie lo que el usuario ve o toca.

## Producto que crece: la UI es un contenedor extensible

Hoy el producto es una **bocina** (teléfono → PC). Más adelante vendrán otras funciones (micrófono,
cámara, etc.). Por eso las pantallas se construyen como un **contenedor (shell)** al que se le
añaden funciones **sin rehacer la pantalla de inicio**: cada función es una tarjeta/módulo con su
propio estado y su propia pantalla de detalle. La regla y los patrones están en
`rules/friendly-ui.md` (`shell-*`). No se construye hoy infraestructura para funciones que no
existen (`core-yagni`): se deja la **estructura** lista, no el código de las funciones futuras.

## Reglas por prioridad

Cada regla está en `rules/<archivo>.md` con un Do/Don't. `compose.md` = Android, `wpf.md` = Windows,
`friendly-ui.md` = ambos lados.

| Prioridad | Categoría | Impacto | Archivo | Reglas |
|---|---|---|---|---|
| 1 | Accesibilidad | CRÍTICO | `compose.md`, `wpf.md` | `a11y-contrast`, `a11y-labels`, `a11y-not-color-only`, `a11y-text-scale`, `a11y-keyboard` (WPF), `a11y-high-contrast` (WPF) |
| 2 | Interacción y tamaños | CRÍTICO | `compose.md`, `wpf.md` | `touch-target`, `touch-spacing`, `state-feedback`, `state-disabled`, `state-loading` |
| 3 | Comunicación con el usuario | ALTO | `friendly-ui.md` | `fb-status-plain`, `fb-error-next-step`, `fb-empty-state`, `fb-confirm-destructive`, `fb-disclosure-stats` |
| 4 | Estructura extensible | ALTO | `friendly-ui.md` | `shell-home`, `shell-feature-card`, `shell-one-primary`, `shell-add-feature`, `shell-nav-limit` |
| 5 | Layout y adaptación | ALTO | `compose.md`, `wpf.md` | `layout-scale`, `layout-adaptive`, `layout-no-fixed-size`, `layout-insets` (Android), `dpi-aware` (WPF) |
| 6 | Tipografía y color | MEDIO | `compose.md`, `wpf.md` | `type-roles`, `color-tokens`, `color-dark`, `icon-vector` |
| 7 | Movimiento | MEDIO | `compose.md`, `wpf.md` | `motion-purpose`, `motion-reduced`, `motion-nonblocking` |
| 8 | Estructura de la UI | MEDIO | `compose.md`, `wpf.md` | `ui-stateless` / `ui-mvvm`, `ui-state-model`, `ui-text-es`, `ui-preview` (Android) |

## Antes de diseñar una pantalla (lista corta)

1. ¿Qué **una cosa** debe poder hacer el usuario aquí? Esa es la acción primaria (`shell-one-primary`).
2. ¿Qué estados tiene? Normal, cargando, error, vacío, desactivado. Se diseñan **todos** (`state-*`, `fb-*`).
3. ¿Qué texto ve el usuario? En español, claro, sin jerga de red (`fb-status-plain`, `ui-text-es`).
4. ¿Colores, tamaños y espaciado salen de **tokens** del tema, no de valores sueltos? (`color-tokens`, `layout-scale`)
5. ¿Se puede usar con lector de pantalla, teclado (Windows) y texto grande? (`a11y-*`)
6. ¿Se ve bien en claro y oscuro, en pantalla pequeña y con escala de DPI/fuente alta?
7. ¿Esto es una función nueva? Entonces es una **tarjeta del shell**, no un cambio del inicio (`shell-add-feature`).
8. ¿Hace falta una dependencia nueva (navegación, iconos, toolkit MVVM)? **Se pregunta** (`docs/workflow.md`).

## Formato de auditoría

```
archivo:línea - [regla] descripción del problema
```

Ejemplo real de este proyecto:

```
desktop/src/app/MainWindow.xaml:6 - [color-tokens] Background/Foreground con hex literal; mover a ResourceDictionary (medio)
```

Cada hallazgo indica severidad (crítico/alto/medio) y propuesta de corrección. Un hallazgo que
exija cambiar la arquitectura, el protocolo o añadir una dependencia no se corrige solo: se
**pregunta**.

## Excepciones

Incumplir una regla solo se permite con (a) una razón concreta (límite de la plataforma, medición)
y (b) un comentario `// DESVIACIÓN <regla>: motivo` junto al código. **Una desviación es una
decisión: se pregunta al usuario** (`AskUserQuestion`, ver `docs/workflow.md`), con opciones y
consecuencias. Elegir identidad visual (paleta, tipografía de marca, estilo) también es decisión.

## Seguridad y alcance

Esta skill solo orienta el diseño. No ejecuta comandos, no instala paquetes y no modifica el
sistema. Las reglas con dependencias nuevas están marcadas **"requiere preguntar: dependencia nueva"**.

## Origen

Adaptada de *ui-ux-pro-max* (MIT) de nextlevelbuilder; ver `NOTICE.md` y `LICENSE`.
