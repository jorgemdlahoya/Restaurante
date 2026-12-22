package com.restaurante.impresion.app

import android.app.Application
import android.util.Log
import com.restaurante.impresion.ClienteImpresionApi
import com.restaurante.impresion.ClienteTiempoReal
import com.restaurante.impresion.ConexionHubSignalR
import com.restaurante.impresion.EstadoApp
import com.restaurante.impresion.Espera
import com.restaurante.impresion.MotorImpresion
import com.restaurante.impresion.ProcesadorCola
import com.restaurante.impresion.Registro
import com.restaurante.impresion.RegistroFallos
import com.restaurante.impresion.RegistroSeguro
import com.restaurante.impresion.ServicioImpresoras
import com.restaurante.impresion.ServicioVinculacion
import com.restaurante.impresion.SesionVinculacion
import java.io.File
import java.time.Clock
import kotlinx.coroutines.CoroutineDispatcher
import kotlinx.coroutines.CoroutineExceptionHandler
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.ExperimentalCoroutinesApi
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.delay
import okhttp3.OkHttpClient

/** Registro hacia logcat. El código de vinculación se oculta con [RegistroSeguro] (Art. 1); nunca se pasa la causa. */
private class RegistroAndroid : Registro {
    override fun info(mensaje: String) {
        Log.i(ETIQUETA, mensaje)
    }

    override fun error(mensaje: String, causa: Throwable?) {
        // La causa se descarta a propósito: su mensaje podría contener la URL o datos sensibles.
        Log.w(ETIQUETA, mensaje)
    }

    private companion object {
        const val ETIQUETA = "Impresion"
    }
}

/**
 * Aplicación: construye el grafo de objetos una sola vez y mantiene vivo el `scope` que usan el motor, el procesador
 * de la cola y el estado de la pantalla principal. El motor lo arranca [ServicioImpresion].
 * Las pantallas lo consultan mediante `(application as AppImpresion)`.
 */
class AppImpresion : Application() {

    /** Un solo hilo a la vez: el orden de parada del motor depende de ello. La E/S bloqueante va a `IO`. */
    @OptIn(ExperimentalCoroutinesApi::class)
    val despachador: CoroutineDispatcher = Dispatchers.Default.limitedParallelism(1)

    /** Vive tanto como el proceso de la app. */
    val scope: CoroutineScope = CoroutineScope(
        SupervisorJob() + despachador +
            CoroutineExceptionHandler { _, e ->
                // Red de seguridad: sólo el nombre de la clase, nunca el mensaje (Art. 1).
                Log.w("Impresion", "Excepción no controlada: ${e::class.simpleName}")
            },
    )

    lateinit var almacen: AlmacenCifrado
        private set
    lateinit var sesion: SesionVinculacion
        private set
    lateinit var servicioVinculacion: ServicioVinculacion
        private set
    lateinit var servicioImpresoras: ServicioImpresoras
        private set
    lateinit var procesador: ProcesadorCola
        private set
    lateinit var estadoApp: EstadoApp
        private set
    lateinit var registroFallos: RegistroFallos
        private set
    lateinit var motor: MotorImpresion
        private set
    lateinit var sonidoAlarma: SonidoAlarma
        private set

    override fun onCreate() {
        super.onCreate()
        val almacenCifrado = AlmacenCifrado(this)
        val sesionVinculacion = SesionVinculacion(almacenCifrado)
        val http = OkHttpClient()
        val registro = RegistroSeguro(RegistroAndroid()) { listOfNotNull(sesionVinculacion.actual.value?.codigo) }
        val espera = Espera { milisegundos -> delay(milisegundos) }
        val impresora = ImpresoraBluetoothSpp(this, almacenCifrado)

        val procesadorCola = ProcesadorCola(
            api = ClienteImpresionApi(sesionVinculacion, http),
            impresora = impresora,
            registro = registro,
            espera = espera,
            preferencias = almacenCifrado,
            scope = scope,
        )
        val cliente = ClienteTiempoReal(
            conexion = ConexionHubSignalR { sesionVinculacion.actual.value },
            espera = espera,
            registro = registro,
            sesion = sesionVinculacion,
        )
        val impresoras = ServicioImpresoras(impresora, almacenCifrado) { bloque -> procesadorCola.enTurno(bloque) }

        almacen = almacenCifrado
        sesion = sesionVinculacion
        servicioImpresoras = impresoras
        procesador = procesadorCola
        servicioVinculacion = ServicioVinculacion({ s -> ClienteImpresionApi(s, http) }, sesionVinculacion)
        registroFallos = RegistroFallos(
            AlmacenEventosArchivo(File(filesDir, "registro-fallos.json")),
            Clock.systemUTC(),
            registro,
        )
        motor = MotorImpresion(sesionVinculacion, cliente, procesadorCola, registroFallos, scope)
        sonidoAlarma = SonidoAlarma(this)
        estadoApp = EstadoApp(procesadorCola, cliente, impresoras, scope, registro, motor.alarma, motor::silenciar)
    }
}
