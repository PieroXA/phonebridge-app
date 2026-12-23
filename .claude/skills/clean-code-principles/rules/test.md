# Errores y pruebas (ALTO)

## test-fakes — fakes escritos a mano antes que mocks

Los puertos son pequeños: un fake explícito (`FakeCapture`, `FakeSink`, `FakeTransport`) es más claro
que una librería de mocks y documenta el contrato. El fake **respeta el contrato** del puerto
(`solid-lsp`): un fake de `Publish` que bloquea esconde bugs de latencia.

## test-negative-control — demuestra que la prueba puede fallar

Una métrica nueva se valida contra el defecto que debía detectar. Ejemplo real: la prueba de
continuidad del resampleo (THD+N < 1 %) incluye el método original que reinicia la fase en cada
bloque y comprueba que **sí falla** (> 3 %). Un test que nunca puede fallar no prueba nada.

## test-deterministic — sin dependencias de reloj, red o hardware no controladas

- Tiempo real solo con tolerancias explícitas y justificadas; repetir 3 veces antes de dar por estable.
- Puertos de red en pruebas: puerto efímero (`Start(0)`), nunca uno fijo.
- Una prueba que falla "a veces" es un bug en la prueba o en el código: se investiga, no se reintenta.
- Antes de culpar al código, comprobar que la **prueba** mide lo que cree (caso real: `Task.Delay(10)` ≈ 15,6 ms).

## test-per-layer — qué se prueba dónde

| Capa | Qué | Cómo |
|---|---|---|
| domain | protocolo, empaquetado, invariantes | puro, sin fakes |
| application | pipeline, receptor, reconexión, silencio sintético, política de latencia | fakes de puertos |
| infrastructure | conversión real, servidor TCP, `AudioTrack` | recurso real acotado |
| tools/probe | audio real de punta a punta | manual/automatizada, tolera audio ambiente |

Un bug corregido añade una prueba que habría fallado antes.

## err-typed — errores con tipo y mensaje accionable

- Los errores de protocolo/red tienen tipo propio (`ProtocolException`, `ConnectFailed`, `LinkSilent`) para que la
  aplicación decida (reconectar vs. avisar) sin analizar texto.
- Mensajes para el usuario en español, concretos y accionables: "El puerto 48123 ya está en uso
  (¿otra instancia de PhoneBridge?)", no "Error de socket".

## err-no-swallow — no se traga ningún error

Prohibido `catch {}` y `catch (_: Exception) {}` sin motivo. Se permite **solo** en limpieza
(`Dispose`, `release`, `Close`) o contra una excepción **concreta y esperada**, con un comentario de
por qué. Todo lo demás se registra, se propaga o se convierte en estado visible.
