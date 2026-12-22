package com.restaurante.impresion.app

import android.app.Notification
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.app.Service
import android.content.Context
import android.content.Intent
import android.content.pm.ServiceInfo
import android.net.wifi.WifiManager
import android.os.Build
import android.os.IBinder
import android.os.PowerManager
import android.util.Log
import androidx.core.content.ContextCompat
import com.restaurante.impresion.EstadoAlarma
import com.restaurante.impresion.EstadoPantalla
import com.restaurante.impresion.TextoNotificacion
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.cancel
import kotlinx.coroutines.flow.combine
import kotlinx.coroutines.flow.distinctUntilChanged
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext

/**
 * Servicio en primer plano que mantiene el motor de impresión con la pantalla apagada o la app cerrada (RF-01):
 * notificación fija, notificación de alerta, sonido y bloqueos de CPU y wifi. Se detiene solo cuando el motor queda
 * inactivo (RF-04).
 */
class ServicioImpresion : Service() {

    /** Lo que la notificación y el sonido necesitan de cada cambio. */
    private data class Vista(val activo: Boolean, val alarma: EstadoAlarma, val estado: EstadoPantalla)

    private val scope = CoroutineScope(SupervisorJob() + Dispatchers.Main.immediate)
    private val app: AppImpresion get() = application as AppImpresion
    private val notificaciones: NotificationManager get() = getSystemService(NotificationManager::class.java)

    private var observacion: Job? = null
    private var bloqueoCpu: PowerManager.WakeLock? = null
    private var bloqueoWifi: WifiManager.WifiLock? = null
    private var ultimoArranque = 0

    /** Arranques cuyo `motor.iniciar()` aún no ha terminado: mientras haya alguno, «inactivo» no es definitivo. */
    private var arranquesPendientes = 0

    override fun onBind(intent: Intent?): IBinder? = null

    override fun onCreate() {
        super.onCreate()
        ponerEnPrimerPlano()
    }

    override fun onStartCommand(intent: Intent?, flags: Int, startId: Int): Int {
        if (!ponerEnPrimerPlano()) {
            stopSelf()
            return START_NOT_STICKY
        }
        ultimoArranque = startId
        val silenciar = intent?.action == ACCION_SILENCIAR
        arranquesPendientes++
        scope.launch {
            // Fuera del hilo principal: al arrancar, el motor puede escribir en el registro de fallos.
            withContext(app.despachador) { app.motor.iniciar() }
            arranquesPendientes--
            if (silenciar) app.motor.silenciar()
            observar()
            if (!app.motor.activo.value && arranquesPendientes == 0) terminar()
        }
        return START_STICKY
    }

    override fun onDestroy() {
        scope.cancel()
        liberar()
        super.onDestroy()
    }

    /** `false` si Android no lo permite (p. ej. recreación en segundo plano). */
    private fun ponerEnPrimerPlano(): Boolean = try {
        crearCanales()
        val notificacion = notificacionEstado(app.estadoApp.estado.value)
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) {
            startForeground(ID_ESTADO, notificacion, ServiceInfo.FOREGROUND_SERVICE_TYPE_CONNECTED_DEVICE)
        } else {
            startForeground(ID_ESTADO, notificacion)
        }
        true
    } catch (e: Exception) {
        Log.w(ETIQUETA, "no se pudo pasar a primer plano (${e.javaClass.simpleName})")
        false
    }

    private fun observar() {
        if (observacion != null) return
        observacion = scope.launch {
            combine(app.motor.activo, app.motor.alarma, app.estadoApp.estado) { activo, alarma, estado ->
                Vista(activo, alarma, estado)
            }.distinctUntilChanged().collect { vista ->
                if (vista.activo) {
                    mostrar(vista)
                } else if (arranquesPendientes == 0) {
                    terminar()
                }
            }
        }
    }

    private fun mostrar(vista: Vista) {
        bloquear()
        notificaciones.notify(ID_ESTADO, notificacionEstado(vista.estado))
        if (vista.alarma.activa) {
            notificaciones.notify(ID_ALARMA, notificacionAlarma(vista.alarma.motivos))
        } else {
            notificaciones.cancel(ID_ALARMA)
        }
        if (vista.alarma.sonando) app.sonidoAlarma.iniciar() else app.sonidoAlarma.detener()
    }

    private fun terminar() {
        liberar()
        stopForeground(STOP_FOREGROUND_REMOVE)
        // Si ya hay otro arranque en camino, el servicio sigue y lo atiende.
        stopSelf(ultimoArranque)
    }

    private fun liberar() {
        app.sonidoAlarma.detener()
        notificaciones.cancel(ID_ALARMA)
        bloqueoCpu?.takeIf { it.isHeld }?.release()
        bloqueoCpu = null
        bloqueoWifi?.takeIf { it.isHeld }?.release()
        bloqueoWifi = null
    }

    @Suppress("DEPRECATION") // FULL_LOW_LATENCY sólo actúa con la pantalla encendida.
    private fun bloquear() {
        if (bloqueoCpu == null) {
            bloqueoCpu = getSystemService(PowerManager::class.java)
                .newWakeLock(PowerManager.PARTIAL_WAKE_LOCK, "Impresion:servicio")
                .apply {
                    setReferenceCounted(false)
                    acquire()
                }
        }
        if (bloqueoWifi == null) {
            bloqueoWifi = applicationContext.getSystemService(WifiManager::class.java)
                .createWifiLock(WifiManager.WIFI_MODE_FULL_HIGH_PERF, "Impresion:wifi")
                .apply {
                    setReferenceCounted(false)
                    acquire()
                }
        }
    }

    private fun crearCanales() {
        val estado = NotificationChannel(CANAL_ESTADO, "Estado", NotificationManager.IMPORTANCE_LOW)
        val alarma = NotificationChannel(CANAL_ALARMA, "Alarma", NotificationManager.IMPORTANCE_HIGH).apply {
            // El sonido lo pone SonidoAlarma, que se puede silenciar.
            setSound(null, null)
            enableVibration(true)
        }
        notificaciones.createNotificationChannels(listOf(estado, alarma))
    }

    private fun notificacionEstado(estado: EstadoPantalla): Notification {
        val texto = TextoNotificacion.de(
            estado.conexion,
            estado.impresoraActiva,
            estado.disponibilidad,
            estado.retenidos,
        )
        return Notification.Builder(this, CANAL_ESTADO)
            .setSmallIcon(android.R.drawable.stat_sys_data_bluetooth)
            .setContentTitle(texto.titulo)
            .setContentText(texto.texto)
            .setContentIntent(abrirApp())
            .setOngoing(true)
            .setOnlyAlertOnce(true)
            .build()
    }

    private fun notificacionAlarma(motivos: List<String>): Notification {
        val texto = motivos.joinToString("\n")
        val silenciar = PendingIntent.getService(
            this,
            0,
            Intent(this, ServicioImpresion::class.java).setAction(ACCION_SILENCIAR),
            PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT,
        )
        return Notification.Builder(this, CANAL_ALARMA)
            .setSmallIcon(android.R.drawable.stat_notify_error)
            .setContentTitle("Alarma de impresión")
            .setContentText(texto)
            .setStyle(Notification.BigTextStyle().bigText(texto))
            .setContentIntent(abrirApp())
            .setCategory(Notification.CATEGORY_ALARM)
            .setOngoing(true)
            .setOnlyAlertOnce(true)
            .addAction(Notification.Action.Builder(null, "Silenciar", silenciar).build())
            .build()
    }

    private fun abrirApp(): PendingIntent = PendingIntent.getActivity(
        this,
        0,
        Intent(this, MainActivity::class.java).addFlags(Intent.FLAG_ACTIVITY_SINGLE_TOP),
        PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT,
    )

    companion object {
        const val ACCION_SILENCIAR = "com.restaurante.impresion.SILENCIAR"

        private const val ETIQUETA = "ServicioImpresion"
        private const val CANAL_ESTADO = "estado"
        private const val CANAL_ALARMA = "alarma"
        private const val ID_ESTADO = 1
        private const val ID_ALARMA = 2

        fun iniciar(contexto: Context) {
            try {
                ContextCompat.startForegroundService(contexto, Intent(contexto, ServicioImpresion::class.java))
            } catch (e: IllegalStateException) {
                // Android 12+ puede negar el arranque desde segundo plano.
                Log.w(ETIQUETA, "no se pudo iniciar (${e.javaClass.simpleName})")
            }
        }
    }
}
