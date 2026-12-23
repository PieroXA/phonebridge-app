# Origen y modificaciones

Esta skill deriva de **clean-code-principles** v1.0.3 de Asyraf Hussin
(<https://github.com/asyrafhussin/agent-skills>, licencia MIT, ver `LICENSE`).

Se conservan de la original: la idea de reglas con prefijo y prioridad (SOLID → principios
básicos → patrones), el nombre de las reglas (`solid-srp-class`, `core-dry`…) y el formato de
auditoría `archivo:línea - [regla] descripción`.

Se modificó por completo el contenido: las reglas originales eran ejemplos TypeScript de una API
web (200 KB) y 4 de sus 7 categorías estaban sin escribir. Esta versión:

- usa ejemplos reales de C# y Kotlin de este proyecto,
- añade reglas de arquitectura Clean + Hexagonal (`arch-*`), de audio en tiempo real (`rt-*`),
  de errores y pruebas (`test-*`) y de estilo (`style-*`),
- fija cuándo NO aplicar cada patrón (anti-sobreingeniería),
- vincula las excepciones a la regla de "preguntar antes de decidir" (`docs/workflow.md`).
