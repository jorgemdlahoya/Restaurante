package com.restaurante.impresion.app

import android.util.Log
import com.restaurante.impresion.AlmacenEventos
import com.restaurante.impresion.EventoFallo
import java.io.File
import java.io.FileOutputStream
import java.nio.file.Files
import java.nio.file.StandardCopyOption
import kotlinx.serialization.builtins.ListSerializer
import kotlinx.serialization.json.Json

/**
 * Registro de fallos en un archivo JSON privado de la app (RF-18). E/S bloqueante: quien escribe no debe estar en el
 * hilo principal. Se escribe en un temporal y se renombra, para no dejar nunca el archivo a medias.
 */
class AlmacenEventosArchivo(private val archivo: File) : AlmacenEventos {

    private val json = Json { ignoreUnknownKeys = true }
    private val serializador = ListSerializer(EventoFallo.serializer())

    override fun leer(): List<EventoFallo> = try {
        if (archivo.exists()) json.decodeFromString(serializador, archivo.readText()) else emptyList()
    } catch (e: Exception) {
        Log.w("AlmacenEventosArchivo", "registro ilegible (${e.javaClass.simpleName})")
        emptyList()
    }

    override fun guardar(eventos: List<EventoFallo>) {
        val temporal = File(archivo.parentFile, "${archivo.name}.tmp")
        FileOutputStream(temporal).use { salida ->
            salida.write(json.encodeToString(serializador, eventos).toByteArray())
            salida.fd.sync()
        }
        Files.move(temporal.toPath(), archivo.toPath(), StandardCopyOption.ATOMIC_MOVE)
    }
}
