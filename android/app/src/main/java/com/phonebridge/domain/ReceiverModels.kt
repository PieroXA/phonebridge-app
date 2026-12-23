package com.phonebridge.domain

enum class ConnectionState { IDLE, CONNECTING, PLAYING, RECONNECTING }

/**
 * Por qué el enlace no está bien. Es un valor tipado (no un texto) para que la interfaz lo explique
 * en el idioma del usuario sin analizar cadenas.
 */
enum class LinkIssue { NONE, CONNECT_FAILED, NO_DATA, PEER_CLOSED, PROTOCOL, OTHER }

/** Aspecto elegido por el usuario: [SYSTEM] sigue al sistema; las otras dos lo fuerzan. */
enum class ThemeMode { SYSTEM, LIGHT, DARK }

/** Instantánea del receptor para mostrar en la interfaz. Solo datos: sin lógica ni plataforma. */
data class ReceiverStats(
    val state: ConnectionState = ConnectionState.IDLE,
    /** Último problema del enlace ([LinkIssue.NONE] si todo va bien). */
    val issue: LinkIssue = LinkIssue.NONE,
    /** Detalle técnico sin traducir (texto de la excepción) para diagnóstico; no se muestra como mensaje principal. */
    val detail: String? = null,
    val packetsReceived: Long = 0,
    /** Paquetes que el PC generó pero no llegaron (huecos de secuencia: descartados por el emisor/red). */
    val packetsLost: Long = 0,
    /** Paquetes descartados aquí a propósito para recuperar latencia tras un atasco de red. */
    val packetsSkipped: Long = 0,
    val underruns: Int = 0,
    /** Veces que se volvió a reproducir tras haber reproducido antes (no cuenta intentos fallidos). */
    val reconnects: Int = 0,
    val format: AudioStreamFormat? = null,
    /** RTT de red (mediana y p95 de las últimas medidas); null con servidores v1 o antes de la primera medida. */
    val rttMedianMs: Int? = null,
    val rttP95Ms: Int? = null,
    /** Audio ya recibido y aún sin sonar: búfer del AudioTrack + bytes pendientes en la conexión. */
    val bufferedMs: Int = 0,
    /** Objetivo actual del búfer adaptativo (sube con los cortes, baja con la calma). */
    val targetMs: Int = 0,
) {
    /**
     * Latencia estimada extremo a extremo: mitad del RTT (incluye la cola del servidor) + búfer local.
     * No incluye el búfer de captura de WASAPI en Windows (no se mide). Null si no hay RTT.
     */
    val estimatedLatencyMs: Int? get() = rttMedianMs?.let { it / 2 + bufferedMs }
}
