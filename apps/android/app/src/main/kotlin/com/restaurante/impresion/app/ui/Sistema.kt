package com.restaurante.impresion.app.ui

import android.Manifest
import android.annotation.SuppressLint
import android.app.Activity
import android.content.ActivityNotFoundException
import android.content.Context
import android.content.ContextWrapper
import android.content.Intent
import android.content.pm.PackageManager
import android.net.Uri
import android.os.Build
import android.os.PowerManager
import android.provider.Settings
import android.util.Log

/** Ajustes de Android de los que depende el trabajo en segundo plano (RF-05, RF-06). */

internal tailrec fun Context.buscarActividad(): Activity? = when (this) {
    is Activity -> this
    is ContextWrapper -> baseContext.buscarActividad()
    else -> null
}

internal fun excluidaDeBateria(contexto: Context): Boolean =
    contexto.getSystemService(PowerManager::class.java).isIgnoringBatteryOptimizations(contexto.packageName)

/** La app no se publica en una tienda: pedir la exclusión directamente es lo que exige RF-05. */
@SuppressLint("BatteryLife")
internal fun pedirExclusionBateria(contexto: Context) {
    val solicitud = Intent(
        Settings.ACTION_REQUEST_IGNORE_BATTERY_OPTIMIZATIONS,
        Uri.parse("package:${contexto.packageName}"),
    )
    try {
        contexto.startActivity(solicitud)
    } catch (e: ActivityNotFoundException) {
        // Algunos fabricantes no traen esta pantalla: el aviso sigue visible.
        Log.w("Impresion", "no se pudo abrir la exclusión de batería (${e.javaClass.simpleName})")
    }
}

/** Antes de Android 13 las notificaciones no necesitan permiso en tiempo de ejecución. */
internal fun requierePermisoNotificaciones(): Boolean = Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU

internal fun tienePermisoNotificaciones(contexto: Context): Boolean =
    !requierePermisoNotificaciones() ||
        contexto.checkSelfPermission(Manifest.permission.POST_NOTIFICATIONS) == PackageManager.PERMISSION_GRANTED
