package com.restaurante.impresion.app

import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent

/** Al encender el teléfono, o tras actualizar la app, arranca el servicio si hay vinculación (RF-03). */
class ReceptorArranque : BroadcastReceiver() {
    override fun onReceive(context: Context, intent: Intent) {
        if (intent.action != Intent.ACTION_BOOT_COMPLETED && intent.action != Intent.ACTION_MY_PACKAGE_REPLACED) return
        val app = context.applicationContext as AppImpresion
        if (app.motor.debeArrancarAlEncender()) ServicioImpresion.iniciar(context)
    }
}
