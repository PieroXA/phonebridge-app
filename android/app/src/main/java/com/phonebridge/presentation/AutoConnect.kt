package com.phonebridge.presentation

/** Destino de una orden de conexión automática (la manda el PC por USB, ver INI-05). */
data class AutoConnectTarget(val host: String, val port: Int)

/**
 * La orden llega como extras de un `Intent` que **cualquier app del teléfono puede enviar** (la actividad es pública).
 * Por eso solo se acepta un destino de loopback: el túnel `adb reverse` siempre cae en `127.0.0.1`, y así ninguna
 * otra app puede hacer que PhoneBridge reproduzca audio de un servidor ajeno.
 */
object AutoConnect {
    const val EXTRA_AUTOCONNECT = "pb.autoconnect"
    const val EXTRA_HOST = "pb.host"
    const val EXTRA_PORT = "pb.port"

    private val loopbackHosts = setOf("127.0.0.1", "localhost", "::1")

    /** Devuelve el destino si la orden es válida y apunta a loopback; `null` si hay que ignorarla. */
    fun parse(autoconnect: Boolean, host: String?, port: Int): AutoConnectTarget? {
        if (!autoconnect) return null
        val h = host?.trim()?.lowercase() ?: return null
        if (h !in loopbackHosts || port !in 1..65535) return null
        return AutoConnectTarget(h, port)
    }
}
