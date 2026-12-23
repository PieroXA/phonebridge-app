# Principios básicos (CRÍTICO)

## core-dry — una sola fuente de verdad

Duplicar **conocimiento** es el problema, no duplicar texto. Los valores del protocolo, los umbrales
(100 ms de inactividad, 2 s de timeout) y los formatos viven en un solo sitio.

- **Excepción documentada:** `StreamProtocol.cs` y `StreamProtocol.kt` están duplicados por ser dos
  lenguajes. Se mitiga con `docs/protocol.md` como especificación y pruebas en ambos lados.
- Magic numbers → constantes con nombre (`QueueCapacity`, `IdleThreshold`, `SocketSendBufferBytes`).
- **Cuándo no:** dos trozos parecidos que cambian por motivos distintos no se unifican (duplicación accidental).
  Regla de tres: abstrae a la tercera repetición, no a la segunda.

## core-kiss — la solución más simple que cumple las reglas

Legibilidad antes que ingenio. Un `lock` claro vence a una estructura *lock-free* que nadie entiende.
Un `Channel<T>` acotado con `DropOldest` vence a una cola manual con semáforo (era el bug del MVP).

## core-yagni — no construyas lo que aún no se necesita

- Nada de capas, puertos, parámetros ni opciones "para el futuro".
- Una función que no pidió ningún criterio de aceptación **no se añade** (pregunta antes: `docs/workflow.md`).
- Excepción razonable: lo que es muy caro de cambiar después (versión en el protocolo) sí se prevé.

## core-composition — composición antes que herencia

Se compone con puertos inyectados. La herencia solo para contratos reales (`: IDisposable`, `: ViewModel`).
`sealed` por defecto en clases concretas (C#); en Kotlin, clases `final` por defecto — ábrelas solo si hace falta.

## core-demeter — habla con tus colaboradores directos

`service.Stats.PacketsSent` está bien (valor de datos). `a.GetB().GetC().Do()` no: expón una
operación en `a`. Los tipos de datos (records) pueden exponer sus campos.

## core-fail-fast — detecta y reporta el error pronto, en la frontera

- Valida **en la frontera** (protocolo, entrada de usuario, formato de dispositivo) y falla con un error claro.
- Dentro del núcleo, confía en los invariantes: no re-valides lo ya validado.
- Cabecera de paquete inválida → se corta la conexión y se reconecta; **no** se "intenta seguir".
- Nunca devuelvas `null`/`-1` como señal de error si puedes lanzar una excepción tipada o devolver un resultado explícito.

## core-encapsulation — oculta los detalles

Campos privados; el estado mutable no se expone (`IReadOnlyList`, copias). Una propiedad de solo
lectura sobre un campo mutable compartido es una fuga. Los contadores compartidos entre hilos se
leen con `Interlocked`/`@Volatile`, no se exponen como campos públicos.
