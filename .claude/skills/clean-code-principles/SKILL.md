---
name: clean-code-principles
description: Reglas de diseño y buenas prácticas de PhoneBridge (C# y Kotlin): SOLID, DRY/KISS/YAGNI, patrones de diseño permitidos, Clean Architecture + Hexagonal, audio en tiempo real, errores y pruebas. Úsala SIEMPRE antes de escribir, modificar, refactorizar o revisar código del proyecto, y al auditar calidad o arquitectura. Triggers - "revisar código", "refactorizar", "patrones", "buenas prácticas", "SOLID", "clean code", "auditar".
license: MIT
metadata:
  author: Adaptada de Asyraf Hussin (MIT) para PhoneBridge
  version: "2.0.0"
---

# Principios de código limpio — PhoneBridge

Lenguajes: **C# (.NET 8)** en `desktop/` y **Kotlin** en `android/`. Arquitectura: Clean + Hexagonal
(`docs/architecture.md`). Estas reglas se aplican **antes de escribir** código y se verifican al
revisarlo. Hay dos fuerzas que se equilibran: aplicar patrones y buenas prácticas, y **no
sobreingenierizar** (`core-yagni-*`, `core-kiss-*`). Ante la duda, gana lo más simple que cumpla las
reglas de arquitectura.

## Cuándo aplicar

- Al diseñar o añadir una clase, interfaz, puerto o caso de uso.
- Al modificar o refactorizar código existente.
- Al revisar un cambio (paso *Verificar* del loop, `docs/workflow.md`).
- Al auditar la calidad de una capa o de todo el proyecto.

## Reglas por prioridad

Cada regla está en `rules/<archivo>.md` con ejemplos y su "cuándo NO aplicarla".

| Prioridad | Categoría | Impacto | Archivo | Reglas |
|---|---|---|---|---|
| 1 | Arquitectura (Clean + Hexagonal) | CRÍTICO | `arch.md` | `arch-dependency-rule`, `arch-ports-adapters`, `arch-composition-root`, `arch-no-leaky-types`, `arch-layer-tests` |
| 2 | SOLID | CRÍTICO | `solid.md` | `solid-srp-class`, `solid-srp-function`, `solid-ocp`, `solid-lsp`, `solid-isp`, `solid-dip` |
| 3 | Principios básicos | CRÍTICO | `core.md` | `core-dry`, `core-kiss`, `core-yagni`, `core-composition`, `core-demeter`, `core-fail-fast`, `core-encapsulation` |
| 4 | Audio y concurrencia | ALTO | `rt.md` | `rt-hot-path`, `rt-bounded-queues`, `rt-cancellation`, `rt-resources`, `rt-timeouts`, `rt-locks`, `rt-time` |
| 5 | Patrones de diseño | ALTO | `patterns.md` | `pattern-adapter`, `pattern-factory`, `pattern-facade-usecase`, `pattern-observer`, `pattern-state`, `pattern-strategy`, `pattern-anti` |
| 6 | Errores y pruebas | ALTO | `test.md` | `test-fakes`, `test-negative-control`, `test-deterministic`, `test-per-layer`, `err-typed`, `err-no-swallow` |
| 7 | Estilo | MEDIO | `style.md` | `style-naming`, `style-functions`, `style-comments`, `style-csharp`, `style-kotlin` |

## Antes de escribir código (lista corta)

1. ¿En qué **capa** va? ¿Qué puede importar esa capa? (`arch-dependency-rule`)
2. ¿Toca el mundo exterior (red, audio, disco, reloj, UI)? Entonces es un **puerto** + **adaptador**.
3. ¿Hay ya algo parecido? Reutilizar antes que duplicar (`core-dry`), pero **sin abstraer por adelantado** (`core-yagni`).
4. ¿Corre en el hilo de captura/reproducción? Aplica `rt-*`.
5. ¿Cómo se prueba **sin hardware**? Si no se puede, falta un puerto (`test-fakes`).

## Formato de auditoría

```
archivo:línea - [regla] descripción del problema
```

Ejemplos de este proyecto:

```
desktop/src/app/MainWindow.xaml.cs:40 - [arch-layer-tests] Lógica de presentación en code-behind sin ViewModel (diferido a Fase 5)
android/.../AudioReceiver.kt:112 - [arch-dependency-rule] application importa java.net.Socket
desktop/src/application/TransmissionPipeline.cs:150 - [rt-locks] Evento PacketReady invocado con el lock tomado
```

Cada hallazgo indica severidad (crítico/alto/medio) y propuesta de corrección. Un hallazgo que
exija **cambiar la arquitectura, un contrato o el protocolo** no se corrige solo: se **pregunta**
(`docs/workflow.md`, sección 1).

## Excepciones

Se puede incumplir una regla solo si (a) hay una razón concreta (rendimiento medido, límite de la
plataforma) y (b) queda un comentario `// DESVIACIÓN <regla>: motivo` en el código y una línea en
`docs/architecture.md` si afecta a las capas. Una excepción nueva es una **decisión**: se pregunta.

## Origen

Derivada de *clean-code-principles* (MIT) de Asyraf Hussin; ver `NOTICE.md` y `LICENSE`.
Bibliografía de base: *Clean Code* (Martin), *Design Patterns* (GoF), *Refactoring* (Fowler),
*Clean Architecture* (Martin), *Hexagonal Architecture* (Cockburn).
