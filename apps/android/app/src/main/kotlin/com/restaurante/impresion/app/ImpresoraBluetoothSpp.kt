package com.restaurante.impresion.app

import android.annotation.SuppressLint
import android.bluetooth.BluetoothAdapter
import android.bluetooth.BluetoothDevice
import android.bluetooth.BluetoothManager
import android.bluetooth.BluetoothSocket
import android.content.Context
import android.util.Log
import com.restaurante.impresion.AlmacenPreferencias
import com.restaurante.impresion.ConexionImpresora
import com.restaurante.impresion.ErrorImpresora
import com.restaurante.impresion.EstadoPapel
import com.restaurante.impresion.ImpresoraEmparejada
import com.restaurante.impresion.ImpresoraPuerto
import java.io.IOException
import java.util.UUID
import kotlin.coroutines.cancellation.CancellationException
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.delay
import kotlinx.coroutines.withContext

private const val ETIQUETA = "ImpresoraBluetoothSpp"

/**
 * Impresora Bluetooth clásica por SPP/RFCOMM. Todo fallo sale como [ErrorImpresora].
 * La E/S bloqueante corre en `Dispatchers.IO`. No se registran bytes del ticket ni datos sensibles (Art. 1).
 */
class ImpresoraBluetoothSpp(
    contexto: Context,
    private val preferencias: AlmacenPreferencias,
) : ImpresoraPuerto {

    private val adaptador: BluetoothAdapter? =
        (contexto.applicationContext.getSystemService(Context.BLUETOOTH_SERVICE) as? BluetoothManager)?.adapter

    override suspend fun abrir(): ConexionImpresora {
        // Fuera del `withContext`: si se cancela durante la conexión, el resultado se descarta y hay que cerrarlo.
        var socket: BluetoothSocket? = null
        try {
            withContext(Dispatchers.IO) { conectar { socket = it } }
            return ConexionSpp(checkNotNull(socket))
        } catch (e: Throwable) {
            socket?.cerrarSinError()
            throw when (e) {
                is CancellationException, is ErrorImpresora, is Error -> e
                is SecurityException -> ErrorImpresora.PermisoDenegado()
                else -> {
                    Log.w(ETIQUETA, "no se pudo abrir (${e.javaClass.simpleName})")
                    ErrorImpresora.NoConectada()
                }
            }
        }
    }

    /** Abre, envía y cierra fuera del hilo principal: la prueba de impresión llega desde la interfaz. */
    override suspend fun imprimir(bytes: ByteArray) {
        withContext(Dispatchers.IO) { abrir().use { it.enviar(bytes) } }
    }

    @SuppressLint("MissingPermission")
    private fun conectar(alCrear: (BluetoothSocket) -> Unit) {
        val activa = preferencias.leerActiva() ?: throw ErrorImpresora.NoEmparejada()
        val bt = adaptador ?: throw ErrorImpresora.NoConectada()
        if (!bt.isEnabled) throw ErrorImpresora.BluetoothApagado()
        val dispositivo: BluetoothDevice = try {
            bt.getRemoteDevice(activa.direccion)
        } catch (e: IllegalArgumentException) {
            throw ErrorImpresora.NoEmparejada()
        }
        if (bt.bondedDevices.none { it.address.equals(activa.direccion, ignoreCase = true) }) {
            throw ErrorImpresora.NoEmparejada()
        }
        try {
            // En API 31+ exige BLUETOOTH_SCAN, que no pedimos: se ignora y se sigue (no es fatal).
            bt.cancelDiscovery()
        } catch (e: SecurityException) {
            // Sin datos sensibles que registrar.
        }
        val socket = dispositivo.createRfcommSocketToServiceRecord(UUID_SPP)
        alCrear(socket)
        // Una IOException aquí (impresora apagada o fuera de alcance) sale como NoConectada.
        socket.connect()
    }

    @SuppressLint("MissingPermission")
    override fun listarEmparejadas(): List<ImpresoraEmparejada> =
        try {
            val bt = adaptador
            if (bt == null || !bt.isEnabled) emptyList()
            else bt.bondedDevices.map { ImpresoraEmparejada(it.name ?: it.address, it.address) }
        } catch (e: SecurityException) {
            emptyList()
        } catch (e: Exception) {
            Log.w(ETIQUETA, "no se pudo listar (${e.javaClass.simpleName})")
            emptyList()
        }

    private companion object {
        val UUID_SPP: UUID = UUID.fromString("00001101-0000-1000-8000-00805F9B34FB")
    }
}

/** Conexión RFCOMM ya abierta. */
private class ConexionSpp(private val socket: BluetoothSocket) : ConexionImpresora {

    /** Hay un ticket enviado y conviene esperar antes de cerrar. */
    @Volatile private var pendienteDeSalir = false

    override suspend fun consultarPapel(): EstadoPapel {
        withContext(Dispatchers.IO) {
            traducirFallos {
                descartarRespuestasAtrasadas()
                socket.outputStream.write(EstadoPapel.CONSULTA)
                socket.outputStream.flush()
            }
        }
        return withContext(Dispatchers.IO) { EstadoPapel.desdeRespuesta(leerByte()) }
    }

    override suspend fun enviar(bytes: ByteArray) {
        withContext(Dispatchers.IO) {
            traducirFallos {
                socket.outputStream.write(bytes)
                socket.outputStream.flush()
                pendienteDeSalir = true
            }
        }
    }

    override fun close() {
        if (pendienteDeSalir) {
            pendienteDeSalir = false
            // Algunas impresoras SPP truncan el ticket si se cierra el socket al instante.
            try {
                Thread.sleep(PAUSA_ANTES_DE_CERRAR_MS)
            } catch (e: InterruptedException) {
                Thread.currentThread().interrupt()
            }
        }
        socket.cerrarSinError()
    }

    /** `null` si no llega nada en el plazo, o si no se puede leer: el papel queda como desconocido. */
    private suspend fun leerByte(): Byte? = try {
        val limite = System.nanoTime() + ESPERA_RESPUESTA_NS
        val entrada = socket.inputStream
        var respuesta: Byte? = null
        while (respuesta == null && System.nanoTime() < limite) {
            if (entrada.available() > 0) {
                respuesta = entrada.read().takeIf { it >= 0 }?.toByte()
            } else {
                delay(PAUSA_SONDEO_MS)
            }
        }
        respuesta
    } catch (e: IOException) {
        Log.w(ETIQUETA, "sin respuesta del papel (${e.javaClass.simpleName})")
        null
    }

    /** Una respuesta que llegó tarde a la consulta anterior no debe contestar a esta. */
    private fun descartarRespuestasAtrasadas() {
        try {
            val entrada = socket.inputStream
            while (entrada.available() > 0) {
                if (entrada.read() < 0) break
            }
        } catch (e: IOException) {
            // Si la conexión está rota, lo dirá la escritura.
        }
    }

    private inline fun traducirFallos(bloque: () -> Unit) {
        try {
            bloque()
        } catch (e: CancellationException) {
            throw e
        } catch (e: SecurityException) {
            throw ErrorImpresora.PermisoDenegado()
        } catch (e: Exception) {
            Log.w(ETIQUETA, "fallo de envío (${e.javaClass.simpleName})")
            throw ErrorImpresora.ErrorEnvio()
        }
    }

    private companion object {
        const val PAUSA_ANTES_DE_CERRAR_MS = 200L
        const val PAUSA_SONDEO_MS = 20L
        const val ESPERA_RESPUESTA_NS = 1_000_000_000L
    }
}

private fun BluetoothSocket.cerrarSinError() {
    try {
        close()
    } catch (e: IOException) {
        Log.w(ETIQUETA, "cierre fallido (${e.javaClass.simpleName})")
    }
}
