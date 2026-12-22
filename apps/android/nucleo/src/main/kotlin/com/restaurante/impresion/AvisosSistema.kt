package com.restaurante.impresion

/** Avisos de la pantalla principal sobre ajustes de Android que impiden trabajar en segundo plano (RF-05, RF-06). */
object AvisosSistema {
    const val BATERIA = "Android puede pausar la impresión: excluye la app de la optimización de batería"
    const val NOTIFICACIONES = "Sin permiso de notificaciones no verás el estado ni la alarma fuera de la app"

    fun avisos(
        excluidaDeBateria: Boolean,
        requierePermisoNotificaciones: Boolean,
        tienePermisoNotificaciones: Boolean,
    ): List<String> = buildList {
        if (!excluidaDeBateria) add(BATERIA)
        if (requierePermisoNotificaciones && !tienePermisoNotificaciones) add(NOTIFICACIONES)
    }
}
