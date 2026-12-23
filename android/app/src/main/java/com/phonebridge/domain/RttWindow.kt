package com.phonebridge.domain

/** Ventana deslizante de las últimas [capacity] medidas de RTT (ms); calcula mediana y p95. */
class RttWindow(private val capacity: Int = 64) {
    private val samples = ArrayDeque<Int>()

    val count: Int get() = samples.size

    fun add(rttMs: Int) {
        if (samples.size == capacity) samples.removeFirst()
        samples.addLast(rttMs.coerceAtLeast(0))
    }

    /** Mediana (rango más cercano) o null si aún no hay medidas. */
    fun median(): Int? = percentile(50)

    fun p95(): Int? = percentile(95)

    private fun percentile(p: Int): Int? {
        if (samples.isEmpty()) return null
        val sorted = samples.sorted()
        val rank = (p * sorted.size + 99) / 100 // rango más cercano: ceil(p/100 · n)
        return sorted[(rank - 1).coerceIn(0, sorted.size - 1)]
    }
}
