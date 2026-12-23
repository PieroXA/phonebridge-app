# Versiones, commits y merges

Decidido por el usuario el 2026-12-12. Es de cumplimiento obligatorio junto con `docs/workflow.md`.

## 1. Versionado semántico (SemVer) — `MAYOR.MENOR.PARCHE`

| Sube | Cuándo | Ejemplo |
|---|---|---|
| **PARCHE** `0.2.0 → 0.2.1` | Corrección de errores sin cambiar el comportamiento público ni los contratos | arreglar un cálculo, una carrera, un texto |
| **MENOR** `0.2.1 → 0.3.0` | Función nueva compatible hacia atrás | una herramienta nueva, un ajuste nuevo, una subfase cerrada |
| **MAYOR** `0.x → 1.0.0`, `1.x → 2.0.0` | Cambio incompatible | protocolo de red que un cliente anterior no entiende, formato de ajustes que se pierde |

- **Mientras sea `0.x`** el producto está «en desarrollo»: un MENOR puede incluir cambios incompatibles
  (se anotan en el CHANGELOG). **`1.0.0` llega con la Fase 6** (versión estable); no antes.
- La versión del **producto** y la versión del **protocolo de red** (`StreamProtocol`, hoy v2) son
  **independientes**. Cambiar el protocolo se anota en el CHANGELOG y, si un cliente anterior deja de
  funcionar, es un cambio incompatible (MAYOR; en `0.x`, un MENOR marcado `!`).
- Una sola fuente de verdad: el archivo `VERSION` (raíz del repo). Al publicar, la etiqueta `vX.Y.Z`,
  `VERSION` y la entrada del `CHANGELOG.md` deben coincidir.
  *Pendiente (aún no hecho):* que `android/app/build.gradle.kts` (`versionName`) y los `.csproj` (`Version`) lean
  `VERSION`; hoy se actualizan a mano al subir versión.

## 2. Mensajes de commit — Conventional Commits

```
<tipo>(<ámbito>)<!>: <resumen en español, en imperativo, sin punto final>
```

| Tipo | Uso | Efecto en la versión |
|---|---|---|
| `feat` | función nueva | MENOR |
| `fix` | corrección de un error | PARCHE |
| `perf` | mejora de rendimiento/latencia sin cambiar el contrato | PARCHE |
| `docs`, `test`, `chore`, `refactor`, `build`, `ci` | sin cambio de comportamiento | no sube por sí solo |
| `<tipo>!` o pie `BREAKING CHANGE:` | cambio incompatible | MAYOR (en `0.x`: MENOR + nota) |

Ámbitos: `android`, `desktop`, `protocol`, `docs`, `repo`. Ejemplos:
`feat(android): búfer del AudioTrack sigue al objetivo de latencia`,
`fix(desktop): no contar el pong en las estadísticas`,
`feat(protocol)!: versión 3 con trama de control nueva`.

Los commits no llevan línea `Co-Authored-By` ni «Generated with»: el usuario no quiere a Claude como coautor (decidido el 2026-12-12).

## 3. Ramas y merges numerados

- `main` siempre compila y pasa las pruebas. **No se hacen commits directos a `main`.**
- Cada cambio vive en una rama con el mismo vocabulario que los commits: `feat/<tema>`, `fix/<tema>`,
  `docs/<tema>`, `chore/<tema>`.
- Se abre un **Pull Request**: GitHub le da el número (`#1`, `#2`…), que es **el número del merge**.
  Se fusiona con **squash** y el título del PR sigue Conventional Commits; el mensaje de squash termina en
  `(#N)`.
- El PR enlaza qué se verificó y qué **no** (regla 4 de `CLAUDE.md`).
- El PR cita su iniciativa en el cuerpo (`Iniciativa: INI-NN`; ver `docs/iniciativas/` (las iniciativas se llevan fuera de este repositorio)).
- Un cambio que sube versión se hace en un PR que actualiza `VERSION` y `CHANGELOG.md`.

## 4. Hitos: etiquetas, Releases y CHANGELOG

- Cada versión publicada lleva: etiqueta de git `vX.Y.Z` (sobre el commit de `main` tras el merge),
  una **Release** de GitHub con las notas, y una entrada en `CHANGELOG.md` (formato *Keep a Changelog*:
  Añadido / Cambiado / Corregido / Conocido).
- El CHANGELOG nombra lo **no verificado** y los **problemas conocidos** de esa versión.
- El historial anterior al 2026-12-12 vivía fuera de git (Fases 1 y 1.5): se resume en el CHANGELOG
  como `0.1.0` **sin etiqueta**, porque no existe un commit que represente ese estado.

## 5. Correspondencia con las fases (orientativa, no vinculante)

| Versión | Hito |
|---|---|
| `0.1.0` | Fases 1 y 1.5 (MVP estable + arquitectura Clean/Hexagonal) |
| `0.2.0` | Fase 2: instrumento de latencia (2a) y búfer adaptativo (2b, en verificación) |
| `0.3.0` | INI-02: interfaz nueva (Android y Windows) y renombrado a PhoneBridge |
| `0.4.0`… | Fases 3, 4 y 5 y INI-05 (una subida MENOR por fase cerrada) |
| `1.0.0` | Fase 6: versión estable |
