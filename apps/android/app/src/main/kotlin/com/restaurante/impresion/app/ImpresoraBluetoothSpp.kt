package com.restaurante.impresion.app

import android.annotation.SuppressLint
import android.bluetooth.BluetoothAdapter
import android.bluetooth.BluetoothDevice
import android.bluetooth.BluetoothManager
import android.content.Context
import android.util.Log
import com.restaurante.impresion.AlmacenPreferencias
import com.restaurante.impresion.ErrorImpresora
import com.restaurante.impresion.ImpresoraEmparejada
import com.restaurante.impresion.ImpresoraPuerto
import java.io.IOException
import java.util.UUID
import kotlin.coroutines.cancellation.CancellationException
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.delay
import kotlinx.coroutines.withContext

/**
 * Impresora Bluetooth clásica por SPP/RFCOMM. Todo fallo sale como [ErrorImpresora].
 * No se registran bytes del ticket ni datos sensibles (Art. 1).
 */
class ImpresoraBluetoothSpp(
    contexto: Context,
    private val preferencias: AlmacenPreferencias,
) : ImpresoraPuerto {

    private val adaptador: BluetoothAdapter? =
        (contexto.applicationContext.getSystemService(Context.BLUETOOTH_SERVICE) as? BluetoothManager)?.adapter

    override suspend fun imprimir(bytes: ByteArray) {
        val activa = preferencias.leerActiva() ?: throw ErrorImpresora.NoEmparejada()
        try {
            withContext(Dispatchers.IO) { enviar(activa.direccion, bytes) }
        } catch (e: ErrorImpresora) {
            throw e
        } catch (e: CancellationException) {
            throw e
        } catch (e: SecurityException) {
            throw ErrorImpresora.PermisoDenegado()
        } catch (e: IOException) {
            Log.w(ETIQUETA, "fallo de E/S (${e.javaClass.simpleName})")
            throw ErrorImpresora.ErrorEnvio()
        } catch (e: Exception) {
            Log.w(ETIQUETA, "fallo inesperado (${e.javaClass.simpleName})")
            throw ErrorImpresora.ErrorEnvio()
        }
    }

    @SuppressLint("MissingPermission")
    private suspend fun enviar(direccion: String, bytes: ByteArray) {
        val bt = adaptador
        if (bt == null || !bt.isEnabled) throw ErrorImpresora.NoConectada()
        val dispositivo: BluetoothDevice = try {
            bt.getRemoteDevice(direccion)
        } catch (e: IllegalArgumentException) {
            throw ErrorImpresora.NoEmparejada()
        }
        if (bt.bondedDevices.none { it.address.equals(direccion, ignoreCase = true) }) {
            throw ErrorImpresora.NoEmparejada()
        }
        try {
            // En API 31+ exige BLUETOOTH_SCAN, que no pedimos: se ignora y se sigue (no es fatal).
            bt.cancelDiscovery()
        } catch (e: SecurityException) {
            // Sin datos sensibles que registrar.
        }
        dispositivo.createRfcommSocketToServiceRecord(UUID_SPP).use { socket ->
            try {
                socket.connect()
            } catch (e: IOException) {
                // Impresora apagada o fuera de alcance.
                throw ErrorImpresora.NoConectada()
            }
            val salida = socket.outputStream
            salida.write(bytes)
            salida.flush()
            // Algunas impresoras SPP truncan el ticket si se cierra el socket al instante.
            delay(PAUSA_ANTES_DE_CERRAR_MS)
        }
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
        const val ETIQUETA = "ImpresoraBluetoothSpp"
        const val PAUSA_ANTES_DE_CERRAR_MS = 200L
        val UUID_SPP: UUID = UUID.fromString("00001101-0000-1000-8000-00805F9B34FB")
    }
}
