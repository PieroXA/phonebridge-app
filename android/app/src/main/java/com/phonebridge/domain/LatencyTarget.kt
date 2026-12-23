package com.phonebridge.domain

/**
 * Política del búfer adaptativo (todo en ms de audio).
 *
 * [initialMs] es el colchón inicial; sube [raiseStepMs] tras cada underrun hasta [maxMs] y baja
 * [decayStepMs] tras [decayAfterPackets] paquetes seguidos sin cortes, hasta [minMs].
 * Se descarta audio entrante cuando lo acumulado supera el objetivo + [marginMs].
 */
data class LatencyPolicy(
    val initialMs: Int = 40,
    val minMs: Int = 20,
    val maxMs: Int = 120,
    val marginMs: Int = 20,
    val raiseStepMs: Int = 20,
    val decayStepMs: Int = 5,
    /** Se cuenta en paquetes de audio entregados (hoy 10 ms cada uno: 1000 paquetes = 10 s sin cortes). */
    val decayAfterPackets: Int = 1000,
) {
    init {
        require(minMs >= 0 && minMs <= initialMs && initialMs <= maxMs) { "se exige 0 ≤ min ≤ inicial ≤ max" }
        require(marginMs >= 0 && raiseStepMs >= 0 && decayStepMs >= 0 && decayAfterPackets > 0)
    }
}

/**
 * Estado del búfer adaptativo. Decide por **paquete** (no por reloj), así es determinista y se prueba
 * sin esperar. Una instancia por sesión de reproducción; **no es thread-safe**: solo la usa el hilo del receptor.
 */
class LatencyTarget(private val policy: LatencyPolicy = LatencyPolicy()) {
    var targetMs: Int = policy.initialMs
        private set

    private var calmPackets = 0
    private var skipping = false

    /** Empieza una conexión nueva: se conserva lo aprendido (objetivo) pero se olvida el descarte en curso. */
    fun onNewConnection() {
        skipping = false
        calmPackets = 0
    }

    /** El reproductor se quedó sin datos: se necesita más colchón. */
    fun onUnderrun() {
        targetMs = minOf(policy.maxMs, targetMs + policy.raiseStepMs)
        calmPackets = 0
    }

    /** Se reprodujo un paquete sin cortes (los descartados no cuentan): tras suficientes seguidos, se intenta bajar. */
    fun onPacket() {
        if (++calmPackets >= policy.decayAfterPackets) {
            targetMs = maxOf(policy.minMs, targetMs - policy.decayStepMs)
            calmPackets = 0
        }
    }

    /**
     * ¿Hay que descartar este paquete? [bufferedMs] = audio recibido que aún no ha sonado.
     * Con histéresis: empieza al superar objetivo + margen y para al volver al objetivo,
     * para no alternar entre reproducir y saltar cada paquete.
     */
    fun shouldSkip(bufferedMs: Int): Boolean {
        if (bufferedMs > targetMs + policy.marginMs) skipping = true
        else if (bufferedMs <= targetMs) skipping = false
        return skipping
    }
}
