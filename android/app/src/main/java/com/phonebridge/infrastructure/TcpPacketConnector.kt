package com.phonebridge.infrastructure

import com.phonebridge.application.ConnectFailedException
import com.phonebridge.application.ConnectionOptions
import com.phonebridge.application.LinkException
import com.phonebridge.application.LinkSilentException
import com.phonebridge.application.PacketConnection
import com.phonebridge.application.PacketConnector
import com.phonebridge.application.StreamClosedException
import java.io.DataInputStream
import java.io.EOFException
import java.io.IOException
import java.net.InetSocketAddress
import java.net.Socket
import java.net.SocketTimeoutException

/** Adaptador de [PacketConnector] sobre un `Socket` TCP. */
class TcpPacketConnector : PacketConnector {
    override fun connect(host: String, port: Int, options: ConnectionOptions): PacketConnection {
        val socket = Socket()
        try {
            socket.tcpNoDelay = true
            socket.keepAlive = true
            socket.receiveBufferSize = options.receiveBufferBytes // antes de connect(): afecta a la ventana TCP
            socket.connect(InetSocketAddress(host, port), options.connectTimeoutMs)
            socket.soTimeout = options.readTimeoutMs
            return TcpPacketConnection(socket)
        } catch (e: IOException) {
            runCatching { socket.close() }
            throw ConnectFailedException(e.message ?: "no se pudo conectar", e)
        }
    }
}

/** Conexión TCP; traduce las excepciones de `java.net` a los errores tipados de la aplicación. */
internal class TcpPacketConnection(private val socket: Socket) : PacketConnection {
    private val input = socket.getInputStream()
    private val data = DataInputStream(input)

    override fun readFully(buffer: ByteArray, offset: Int, length: Int) {
        try {
            data.readFully(buffer, offset, length)
        } catch (e: SocketTimeoutException) {
            throw LinkSilentException(e)
        } catch (e: EOFException) {
            throw StreamClosedException(e)
        } catch (e: IOException) {
            throw LinkException(e.message ?: e.javaClass.simpleName, e)
        }
    }

    override fun write(data: ByteArray) {
        try {
            socket.getOutputStream().apply { write(data); flush() }
        } catch (e: IOException) {
            throw LinkException(e.message ?: e.javaClass.simpleName, e)
        }
    }

    override fun available(): Int = try { input.available() } catch (_: IOException) { 0 }

    override fun close() {
        try { socket.close() } catch (_: IOException) {}
    }
}
