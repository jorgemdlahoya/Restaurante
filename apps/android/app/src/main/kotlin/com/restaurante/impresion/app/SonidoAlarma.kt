package com.restaurante.impresion.app

import android.content.Context
import android.media.AudioAttributes
import android.media.MediaPlayer
import android.media.RingtoneManager
import android.util.Log

/** Tono de alarma en bucle, con el volumen de alarma: suena aunque el teléfono esté en silencio (RF-13). */
class SonidoAlarma(private val contexto: Context) {

    private var reproductor: MediaPlayer? = null

    /** Idempotente. Si no se puede reproducir, queda parado y el siguiente cambio de la alarma lo reintenta. */
    fun iniciar() {
        if (reproductor != null) return
        val nuevo = MediaPlayer()
        try {
            val tono = RingtoneManager.getDefaultUri(RingtoneManager.TYPE_ALARM)
                ?: RingtoneManager.getDefaultUri(RingtoneManager.TYPE_NOTIFICATION)
                ?: return nuevo.release()
            nuevo.setAudioAttributes(
                AudioAttributes.Builder()
                    .setUsage(AudioAttributes.USAGE_ALARM)
                    .setContentType(AudioAttributes.CONTENT_TYPE_SONIFICATION)
                    .build(),
            )
            nuevo.setDataSource(contexto, tono)
            nuevo.isLooping = true
            nuevo.prepare()
            nuevo.start()
            reproductor = nuevo
        } catch (e: Exception) {
            Log.w("SonidoAlarma", "no se pudo reproducir (${e.javaClass.simpleName})")
            nuevo.release()
        }
    }

    fun detener() {
        val actual = reproductor ?: return
        reproductor = null
        try {
            actual.stop()
        } catch (e: IllegalStateException) {
            Log.w("SonidoAlarma", "no se pudo detener (${e.javaClass.simpleName})")
        }
        actual.release()
    }
}
