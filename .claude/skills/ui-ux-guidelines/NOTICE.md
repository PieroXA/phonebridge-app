# Origen y modificaciones

Esta skill deriva de **ui-ux-pro-max**
(<https://github.com/nextlevelbuilder/ui-ux-pro-max-skill>, commit `24355cf`, licencia MIT,
Copyright (c) 2024 Next Level Builder; ver `LICENSE`). Adaptación del 2026-12-11.

## Qué se tomó

- La idea de **categorías por prioridad** (accesibilidad → interacción → … → movimiento) y el
  formato de auditoría `archivo:línea - [regla] descripción`.
- Reglas de `references/quick-reference.md` y `references/pro-rules.md` reescritas y recortadas:
  contraste 4,5:1, objetivos táctiles de 48 dp, escala de espaciado 4/8, tokens semánticos de color
  y tipografía, estados (pulsado, desactivado, error, cargando), modo oscuro, movimiento reducido,
  una acción primaria por pantalla, divulgación progresiva, estados vacíos y errores con salida.
- Reglas de `data/stacks/jetpack-compose.csv` y `data/stacks/wpf.csv` seleccionadas y reescritas
  con ejemplos de este proyecto: composables sin estado, estado de UI explícito, `contentDescription`,
  `AutomationProperties`, navegación por teclado, DPI por monitor, alto contraste, recursos de estilo.

## Qué se dejó fuera y por qué

| Excluido | Motivo |
|---|---|
| Scripts de búsqueda (`scripts/`), CLI y generador de sistemas de diseño | No hay Python; no se ejecuta código ajeno |
| Datos CSV, estilos, paletas, tipografías, iconos, GSAP | Contenido web o de marca; la identidad visual es decisión del usuario |
| Reglas web (meta viewport, CSS, `aria-*`, CLS, imágenes WebP, SEO, *landing*) | El proyecto no es web |
| Gráficos y mapas | No hay datos que graficar todavía |
| Hilt / inyección de dependencias, módulos por función, `PersistentList` | Contradicen `docs/architecture.md` (sin contenedor de DI, un solo módulo) o son dependencias nuevas |
| Tema Fluent (`ThemeMode`) | Requiere .NET 9+; el proyecto usa .NET 8 |
| CommunityToolkit.Mvvm, mensajería, Generic Host | Dependencias nuevas: solo se mencionan como "requiere preguntar" |
| Reglas de iOS/HIG | El proyecto no tiene app iOS |

## Cambios de fondo

- Todo el contenido está en español y adaptado a Clean + Hexagonal (la UI vive en `presentation`).
- Se añadió `rules/friendly-ui.md` (estado en español llano, shell extensible para funciones futuras:
  micrófono, cámara…), que no existe en la fuente.
- Las excepciones se vinculan a la regla "preguntar antes de decidir" (`docs/workflow.md`).
- Del texto original no se copió ninguna instrucción dirigida al agente para ejecutar comandos,
  enviar datos o cambiar configuración.
