package com.phonebridge.domain

import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test
import java.util.Random

class LatencyTargetTest {
    private val policy = LatencyPolicy(initialMs = 40, minMs = 20, maxMs = 120, marginMs = 20,
        raiseStepMs = 20, decayStepMs = 5, decayAfterPackets = 100)

    @Test fun startsAtTheInitialTarget() = assertEquals(40, LatencyTarget(policy).targetMs)

    @Test fun underrunsRaiseTheTargetUpToTheMaximum() {
        val t = LatencyTarget(policy)
        t.onUnderrun(); assertEquals(60, t.targetMs)
        repeat(10) { t.onUnderrun() }
        assertEquals(120, t.targetMs)
    }

    @Test fun calmPacketsLowerTheTargetDownToTheMinimum() {
        val t = LatencyTarget(policy)
        repeat(100) { t.onPacket() }
        assertEquals(35, t.targetMs)
        repeat(100 * 20) { t.onPacket() }
        assertEquals(20, t.targetMs)
    }

    @Test fun anUnderrunRestartsTheCalmCountdown() {
        val t = LatencyTarget(policy)
        repeat(99) { t.onPacket() }
        t.onUnderrun()                       // 60
        repeat(99) { t.onPacket() }
        assertEquals("sin bajar: la cuenta se reinició", 60, t.targetMs)
        t.onPacket()
        assertEquals(55, t.targetMs)
    }

    @Test fun skipsOnlyAboveTargetPlusMarginAndStopsAtTheTarget() {
        val t = LatencyTarget(policy) // objetivo 40, margen 20
        assertFalse(t.shouldSkip(60))   // justo en el límite: se reproduce
        assertTrue(t.shouldSkip(61))    // supera objetivo + margen: empieza a descartar
        assertTrue(t.shouldSkip(50))    // histéresis: sigue descartando hasta el objetivo
        assertFalse(t.shouldSkip(40))   // llegó al objetivo
        assertFalse(t.shouldSkip(55))   // dentro del margen: no vuelve a descartar
    }

    @Test fun rejectsInconsistentPolicies() {
        listOf({ LatencyPolicy(initialMs = 10, minMs = 20) }, { LatencyPolicy(initialMs = 300, maxMs = 120) })
            .forEach { make ->
                try { make(); throw AssertionError("debía rechazarse") } catch (_: IllegalArgumentException) {}
            }
    }

    @Test fun aNewConnectionKeepsWhatWasLearnedButForgetsTheCurrentSkip() {
        val t = LatencyTarget(policy)
        t.onUnderrun()                       // objetivo 60
        assertTrue(t.shouldSkip(100))        // empieza a descartar
        t.onNewConnection()
        assertEquals(60, t.targetMs)
        assertFalse("el descarte no se arrastra a la conexión nueva", t.shouldSkip(70))
    }

    // ── Simulación: la latencia no se acumula (criterio 6 de la Fase 2b) ──────────────────────

    private class Outcome(
        val maxBufferedMs: Int, val underruns: Int, val stalls: Int, val finalTarget: Int,
        val skipped: Int, val settledAtTick: Int, val finalBufferedMs: Int,
    )

    /**
     * Reproductor simulado en pasos de 10 ms que sigue el mismo orden de decisiones que `AudioReceiver.playLoop`:
     * (1) ¿hubo underrun? → sube el objetivo y queda pendiente el colchón; (2) ¿descartar este paquete?
     * (3) si se reproduce: cuenta como calma y, si había colchón pendiente, se escribe solo lo que falta.
     * El underrun lo detecta el receptor al **siguiente paquete**, no en el momento del corte.
     * Cada ~2000–4000 pasos la red se detiene 50–200 ms y entrega de golpe todo lo retenido (bache de Wi-Fi).
     * [adaptive] = false desactiva solo el descarte (el receptor original). [startBufferedMs] = lo ya
     * acumulado al empezar (en el emulador se midieron 165–210 ms con flujo 1:1).
     */
    private fun simulate(adaptive: Boolean, stalls: Boolean, startBufferedMs: Int = 40, ticks: Int = 60_000): Outcome {
        val target = LatencyTarget(policy)
        val rnd = Random(7)
        var buffered = startBufferedMs
        var maxBuffered = 0; var underruns = 0; var skipped = 0; var stallCount = 0; var settledAt = -1
        var held = 0; var stallLeft = 0; var nextStall = 2_000 + rnd.nextInt(2_000)
        var starved = false; var cushionPending = false
        for (tick in 0 until ticks) {
            if (stalls && stallLeft == 0 && tick == nextStall) {
                stallLeft = 5 + rnd.nextInt(16); stallCount++; nextStall = tick + 2_000 + rnd.nextInt(2_000)
            }
            var arrivals = 1
            if (stallLeft > 0) { held++; arrivals = 0; stallLeft--; if (stallLeft == 0) { arrivals = held; held = 0 } }

            var waiting = arrivals
            repeat(arrivals) {
                waiting--
                if (starved) { underruns++; target.onUnderrun(); cushionPending = true; starved = false }
                if (adaptive && target.shouldSkip(buffered + waiting * 10)) {
                    skipped++
                } else {
                    buffered += 10
                    target.onPacket()
                    if (cushionPending) { cushionPending = false; buffered += maxOf(0, target.targetMs - (buffered + waiting * 10)) }
                }
                // Latencia real = audio ya aceptado para sonar. Lo que aún espera en el socket es audio viejo
                // que el descarte tira (o que, si se acepta, pasa a contar aquí en cuanto se escribe).
                maxBuffered = maxOf(maxBuffered, buffered)
            }
            if (settledAt < 0 && buffered <= policy.initialMs + policy.marginMs) settledAt = tick
            if (buffered >= 10) buffered -= 10 else starved = true // el reproductor consume 10 ms
        }
        return Outcome(maxBuffered, underruns, stallCount, target.targetMs, skipped, settledAt, buffered)
    }

    private val bound = 120 + 20 + 10 // objetivo máximo + margen + un paquete

    @Test fun withoutStallsTheTargetSettlesAtTheMinimumAndNeverCuts() {
        val o = simulate(adaptive = true, stalls = false)
        assertEquals(0, o.underruns)
        assertEquals(20, o.finalTarget)
        assertTrue("máximo ${o.maxBufferedMs}", o.maxBufferedMs <= 40 + 10)
    }

    @Test fun overTenMinutesWithNetworkStallsLatencyDoesNotAccumulate() {
        val o = simulate(adaptive = true, stalls = true)
        assertTrue("máximo ${o.maxBufferedMs} ms", o.maxBufferedMs <= bound)
        assertTrue("hubo ${o.stalls} baches y ${o.underruns} cortes", o.underruns <= o.stalls + 1) // como mucho 1 corte por bache
        assertTrue("sin descartes no se demuestra nada", o.skipped > 0)
    }

    @Test fun negativeControl_theOriginalReceiverAccumulatesLatencyAfterBursts() {
        val o = simulate(adaptive = false, stalls = true)
        assertTrue("sin descarte debió acumular; máximo=${o.maxBufferedMs}", o.maxBufferedMs > bound)
    }

    @Test fun emulatorRegression_aBufferAlreadyFullAt1to1FlowDrainsToTheTarget() {
        // Lo medido en el emulador: ≈205 ms acumulados y el flujo entra al mismo ritmo que se consume.
        val o = simulate(adaptive = true, stalls = false, startBufferedMs = 205)
        assertTrue("tardó ${o.settledAtTick} pasos", o.settledAtTick in 0..30)
        assertTrue("final=${o.finalBufferedMs}", o.finalBufferedMs <= 40 + 20)
    }

    @Test fun negativeControl_withoutSkippingAFullBufferNeverDrains() {
        val o = simulate(adaptive = false, stalls = false, startBufferedMs = 205)
        assertEquals("nunca baja del límite", -1, o.settledAtTick)
        assertTrue("final=${o.finalBufferedMs}", o.finalBufferedMs >= 195)
    }

    // ── El AudioTrack no suena hasta llenar su búfer (hallazgo del soak en el emulador) ─────────

    private class TrackRun(val playedTicks: Int, val maxBufferedMs: Int, val skipped: Int, val underruns: Int)

    /**
     * Pasos de 10 ms, flujo 1:1. El reproductor simulado solo consume cuando su búfer (de [sizeMs] ms)
     * se ha llenado; si se vacía, vuelve a llenar antes de sonar. [followTarget]: el tamaño sigue al objetivo
     * (el receptor real); si no, queda fijo en [sizeMs] (el AudioTrack tal como sale de fábrica).
     */
    private fun simulateTrack(followTarget: Boolean, sizeMs: Int, ticks: Int = 6_000): TrackRun {
        val t = LatencyTarget(policy)
        var size = if (followTarget) t.targetMs else sizeMs
        var buffered = t.targetMs // colchón inicial
        var started = buffered >= size
        var played = 0; var maxBuffered = 0; var skipped = 0; var underruns = 0
        repeat(ticks) {
            if (t.shouldSkip(buffered)) skipped++ else { buffered += 10; t.onPacket() }
            if (followTarget) size = t.targetMs
            maxBuffered = maxOf(maxBuffered, buffered)
            if (!started && buffered >= size) started = true
            if (started) {
                played++
                if (buffered >= 10) buffered -= 10 else { buffered = 0; started = false; underruns++; t.onUnderrun() }
            }
        }
        return TrackRun(played, maxBuffered, skipped, underruns)
    }

    @Test fun trackBufferFollowingTheTargetStartsAndKeepsLatencyLow() {
        val r = simulateTrack(followTarget = true, sizeMs = 0)
        assertTrue("sonó solo ${r.playedTicks} de 6000 pasos", r.playedTicks >= 5_900)
        assertTrue("máximo ${r.maxBufferedMs} ms", r.maxBufferedMs <= 40 + 20 + 10)
        assertEquals(0, r.underruns)
    }

    @Test fun negativeControl_aFixedLargeTrackBufferNeverStartsBecauseTheSkippingKeepsItBelowFull() {
        // Reproduce el soak: AudioTrack de 200 ms de fábrica + descarte a objetivo + margen (60 ms).
        val r = simulateTrack(followTarget = false, sizeMs = 200)
        assertEquals("nunca llega a sonar", 0, r.playedTicks)
        assertTrue("descartó casi todo: ${r.skipped}", r.skipped > 5_000)
    }
}
