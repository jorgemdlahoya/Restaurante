package com.restaurante.impresion.app.ui

import android.Manifest
import android.content.pm.PackageManager
import android.os.Build
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.safeDrawingPadding
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.material3.Button
import androidx.compose.material3.Card
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.unit.dp
import com.restaurante.impresion.ImpresoraEmparejada
import com.restaurante.impresion.ResultadoLista
import com.restaurante.impresion.ResultadoPrueba
import com.restaurante.impresion.app.AppImpresion
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext

private const val MENSAJE_PERMISO = "Concede el permiso de Bluetooth"
private const val MENSAJE_SIN_EMPAREJADAS =
    "No hay impresoras emparejadas. Enciende el Bluetooth y empareja la impresora en los ajustes del teléfono; " +
        "después pulsa «Actualizar»."
private const val MENSAJE_NO_GUARDADA = "No se pudo guardar la impresora elegida en este teléfono"

/** En API 31+ hace falta `BLUETOOTH_CONNECT` en tiempo de ejecución; antes basta el permiso de instalación. */
private fun necesitaPermisoEnEjecucion(): Boolean = Build.VERSION.SDK_INT >= Build.VERSION_CODES.S

/** Impresoras emparejadas, elección de la Activa e impresión de prueba (RF-07). */
@Composable
fun Impresoras(app: AppImpresion, alVolver: () -> Unit) {
    val contexto = LocalContext.current
    val scope = rememberCoroutineScope()
    val servicio = app.servicioImpresoras

    fun tienePermiso(): Boolean =
        !necesitaPermisoEnEjecucion() ||
            contexto.checkSelfPermission(Manifest.permission.BLUETOOTH_CONNECT) == PackageManager.PERMISSION_GRANTED

    var permiso by remember { mutableStateOf(tienePermiso()) }
    var permisoPedido by remember { mutableStateOf(false) }
    var lista by remember { mutableStateOf<ResultadoLista?>(null) }
    var mensaje by remember { mutableStateOf<String?>(null) }
    var resultadoPrueba by remember { mutableStateOf<ResultadoPrueba?>(null) }
    var probando by remember { mutableStateOf(false) }
    var recarga by remember { mutableStateOf(0) }

    val solicitud = rememberLauncherForActivityResult(ActivityResultContracts.RequestPermission()) { concedido ->
        permiso = concedido
        mensaje = if (concedido) null else MENSAJE_PERMISO
        recarga++
    }

    // El permiso se pide ANTES de listar las emparejadas; sin él no se consulta el adaptador.
    LaunchedEffect(Unit) {
        if (!permiso && !permisoPedido) {
            permisoPedido = true
            solicitud.launch(Manifest.permission.BLUETOOTH_CONNECT)
        }
    }
    LaunchedEffect(permiso, recarga) {
        if (permiso) {
            lista = withContext(Dispatchers.IO) { servicio.emparejadas() }
        } else {
            lista = null
        }
    }

    fun elegir(impresora: ImpresoraEmparejada) {
        servicio.elegir(impresora)
        if (servicio.activa()?.direccion != impresora.direccion) {
            // El almacén cifrado no pudo persistirla (Keystore): se avisa en lugar de fallar en silencio.
            mensaje = MENSAJE_NO_GUARDADA
            return
        }
        mensaje = null
        // El aviso «Elige una impresora» se actualiza y se procesan los pendientes con la nueva Activa.
        app.estadoApp.refrescarImpresora()
        app.procesador.solicitarCiclo()
        // Sin trabajos el ciclo no abre la impresora: se comprueba aparte para no mostrar el estado de la anterior.
        // En el scope de la app, para que salir de la pantalla no la cancele.
        app.scope.launch { app.procesador.comprobarImpresora() }
        recarga++
    }

    fun probar() {
        if (probando) return
        if (!tienePermiso()) {
            permiso = false
            mensaje = MENSAJE_PERMISO
            return
        }
        probando = true
        resultadoPrueba = null
        scope.launch {
            try {
                resultadoPrueba = servicio.imprimirPrueba()
            } catch (e: CancellationException) {
                throw e
            } catch (e: Exception) {
                resultadoPrueba = ResultadoPrueba.Fallo("Enciende la impresora y el Bluetooth")
            } finally {
                probando = false
            }
        }
    }

    LazyColumn(
        modifier = Modifier
            .fillMaxSize()
            .safeDrawingPadding()
            .padding(horizontal = 16.dp),
        verticalArrangement = Arrangement.spacedBy(8.dp),
    ) {
        item {
            Column(verticalArrangement = Arrangement.spacedBy(8.dp), modifier = Modifier.padding(top = 16.dp)) {
                Text("Impresoras", style = MaterialTheme.typography.headlineSmall)
                OutlinedButton(onClick = alVolver) { Text("Volver") }
            }
        }

        if (!permiso) {
            item {
                Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
                    Text(MENSAJE_PERMISO, color = MaterialTheme.colorScheme.error)
                    Button(onClick = { solicitud.launch(Manifest.permission.BLUETOOTH_CONNECT) }) {
                        Text("Conceder permiso")
                    }
                }
            }
        } else {
            when (val l = lista) {
                null -> item { Text("Buscando impresoras…") }
                is ResultadoLista.NoDisponible -> item {
                    Text(l.mensaje, color = MaterialTheme.colorScheme.error)
                }
                is ResultadoLista.Lista -> {
                    if (l.impresoras.isEmpty()) {
                        item { Text(MENSAJE_SIN_EMPAREJADAS) }
                    }
                    items(l.impresoras, key = { it.direccion }) { impresora ->
                        val esActiva = l.activa?.direccion == impresora.direccion
                        Card(modifier = Modifier.fillMaxWidth()) {
                            Row(
                                modifier = Modifier.padding(12.dp),
                                verticalAlignment = Alignment.CenterVertically,
                                horizontalArrangement = Arrangement.spacedBy(8.dp),
                            ) {
                                Column(modifier = Modifier.weight(1f)) {
                                    Text(impresora.nombre, style = MaterialTheme.typography.titleMedium)
                                    Text(impresora.direccion, style = MaterialTheme.typography.bodySmall)
                                    if (esActiva) {
                                        Text(
                                            "Activa",
                                            color = MaterialTheme.colorScheme.primary,
                                            style = MaterialTheme.typography.labelLarge,
                                        )
                                    }
                                }
                                if (!esActiva) {
                                    Button(onClick = { elegir(impresora) }) { Text("Elegir") }
                                }
                            }
                        }
                    }
                }
            }
            item {
                OutlinedButton(onClick = { recarga++ }) { Text("Actualizar") }
            }
        }

        item {
            Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
                Button(onClick = { probar() }, enabled = !probando) {
                    Text(if (probando) "Imprimiendo…" else "Imprimir prueba")
                }
                when (val r = resultadoPrueba) {
                    null -> {}
                    is ResultadoPrueba.Impreso -> Text("Prueba enviada a la impresora")
                    is ResultadoPrueba.Fallo -> Text(r.mensaje, color = MaterialTheme.colorScheme.error)
                }
            }
        }

        mensaje?.let { texto ->
            item { Text(texto, color = MaterialTheme.colorScheme.error) }
        }
    }
}
