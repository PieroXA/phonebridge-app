# Flujo de trabajo y reglas de decisión

## 1. Regla de oro: preguntar antes de decidir

Se pregunta con `AskUserQuestion`, con opciones concretas, una recomendada y sus consecuencias.
No se avanza sobre una decisión pendiente. Una respuesta ambigua se resuelve con la
interpretación más conservadora **y se deja dicho**, o se vuelve a preguntar si el riesgo es alto.

### Qué cuenta como decisión (siempre se pregunta)

- Arquitectura, capas, puertos nuevos, cambios de estructura de carpetas o de nombres.
- Cambios del protocolo de red (formato, versión, campos, códec).
- Dependencias nuevas o cambio de versiones de herramientas (AGP, Gradle, Kotlin, .NET, NAudio…).
- Alcance: empezar, saltar o reordenar una fase; añadir funciones no pedidas.
- Compromisos con varias soluciones válidas (latencia vs. estabilidad, calidad vs. ancho de banda…).
- Acciones difíciles de revertir o que afectan fuera del repositorio (borrar, instalar software, publicar, tocar el sistema).
- Efectos en la máquina del usuario (reproducir sonido, abrir ventanas, abrir puertos).

### Qué NO requiere pregunta (se informa en el resumen)

- Detalles de implementación con una convención obvia (nombres locales, formato, orden de miembros).
- Correcciones de bugs que no cambian comportamiento público ni contratos.
- Pruebas adicionales, documentación, refactors internos dentro de una capa ya aprobada.

## 2. El loop

Cada iteración tiene siempre los mismos pasos:

1. **Proponer**: qué se hará, por qué y qué criterio de aceptación lo da por bueno.
2. **Preguntar** las decisiones abiertas (sección 1).
3. **Implementar** de forma incremental; no reescribir lo que basta con corregir.
4. **Verificar** con compilación, pruebas y, si aplica, ejecución real (sección 3), y **auditar el
   cambio con la skill `clean-code-principles`** (formato `archivo:línea - [regla] descripción`).
   Los hallazgos se corrigen si son locales; si exigen cambiar arquitectura/contratos, se preguntan.
5. **Informar**: qué cambió, qué quedó verificado, qué NO está verificado, qué se descubrió.
6. **Preguntar el siguiente paso.** Nunca se encadena a la siguiente fase por iniciativa propia.

### Modo autónomo (`/loop`)

El usuario eligió un loop autónomo programado. Reglas del modo autónomo:

- Solo ejecuta pasos **ya aprobados** (implementar, verificar, medir, reintentar pruebas).
- Al llegar a una decisión **se detiene y pregunta**; no la resuelve por su cuenta aunque nadie conteste.
- No cambia de fase, no cambia el alcance y no instala ni borra nada fuera del repositorio.
- Cada pasada informa en una línea: qué hizo, qué verificó y qué le falta (`noop` si no hubo cambios).
- Se detiene cuando se cumplen los criterios de aceptación de la fase en curso y pregunta cómo seguir.

## 3. Verificación

- Todo cambio de comportamiento lleva pruebas. Un bug corregido lleva una prueba que habría fallado antes.
- Las métricas de prueba se validan con un **control negativo** (demostrar que detectan el defecto original).
- Se ejecutan **las pruebas de ambos lados** tras tocar el protocolo o la lógica compartida.
- Las pruebas no deben depender de relojes ni de hardware sin tolerancias; repetir 3 veces antes de dar una prueba temporal por estable.
- Informes honestos: si algo falla, se muestra el fallo; si algo se omitió, se dice; si es una hipótesis, se llama hipótesis.
- Lo que no se puede verificar aquí (teléfono físico, Wi-Fi real, latencia percibida) se lista explícitamente como pendiente.

## 4. Fases

- Las fases están en `docs/roadmap.md`. No se empieza una sin criterios de aceptación **escritos y aprobados**.
- Una fase se cierra cuando la tabla de criterios está completa y el usuario confirma.

## 5. Higiene

- Parar todo proceso que se arranque (emulador, servidores de prueba, adb) y comprobarlo.
- No tocar procesos ajenos.
- Artefactos temporales en el directorio temporal de sesión, no en el repositorio.
- Código: identificadores en inglés; comentarios, mensajes de UI y documentación en español.
- Carpetas en minúscula y sin prefijos (`android`, `desktop`, `docs`, `src`, `tests`, `tools`).
