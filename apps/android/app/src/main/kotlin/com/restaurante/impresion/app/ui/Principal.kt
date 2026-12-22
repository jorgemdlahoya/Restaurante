package com.restaurante.impresion.app.ui

import android.Manifest
import androidx.activity.ComponentActivity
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
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Button
import androidx.compose.material3.Card
import androidx.compose.material3.CardDefaults
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.unit.dp
import androidx.lifecycle.Lifecycle
import androidx.lifecycle.LifecycleEventObserver
import com.restaurante.impresion.AvisosSistema
import com.restaurante.impresion.EstadoConexion
import com.restaurante.impresion.ResultadoTrabajo
import com.restaurante.impresion.app.AppImpresion
import com.restaurante.impresion.app.ServicioImpresion
import com.restaurante.impresion.ticketsRetenidos
import java.time.ZoneId
import java.time.format.DateTimeFormatter

private val FORMATO_HORA: DateTimeFormatter = DateTimeFormatter.ofPattern("HH:mm:ss").withZone(ZoneId.systemDefault())

private fun textoConexion(c: EstadoConexion): String = when (c) {
    EstadoConexion.Conectado -> "Conectado"
    EstadoConexion.Reconectando -> "Reconectando…"
    EstadoConexion.SinConexion -> "Sin conexión"
}

private fun textoResultado(r: ResultadoTrabajo): String {
    val base = "#${r.trabajo.numeroOrden} · ${r.trabajo.estacion}"
    val estado = when {
        // Informe agotado (RF-13): se imprimió pero el servidor no lo sabe; podría reimprimirse.
        r.impreso && r.motivo != null -> "Impreso (no se pudo informar: podría reimprimirse)"
        r.impreso -> "Impreso"
        else -> "Falló" + (r.motivo?.let { ": $it" } ?: "")
    }
    return "$base — $estado · ${FORMATO_HORA.format(r.hora)}"
}

/**
 * Arranca el servicio de impresión cada vez que la pantalla principal vuelve al frente (029/RF-01), pide el permiso de
 * notificaciones al abrirla (029/RF-06) y devuelve los avisos vigentes, releídos al volver de los ajustes.
 */
@Composable
private fun avisosDeSistema(): List<String> {
    val contexto = LocalContext.current
    var excluida by remember { mutableStateOf(excluidaDeBateria(contexto)) }
    var notifica by remember { mutableStateOf(tienePermisoNotificaciones(contexto)) }
    var permisoPedido by rememberSaveable { mutableStateOf(false) }
    val solicitud = rememberLauncherForActivityResult(ActivityResultContracts.RequestPermission()) { concedido ->
        notifica = concedido
    }

    DisposableEffect(contexto) {
        val ciclo = (contexto.buscarActividad() as? ComponentActivity)?.lifecycle
        // Si la actividad ya está al frente, el observador recibe ON_RESUME al añadirlo.
        val observador = LifecycleEventObserver { _, evento ->
            if (evento == Lifecycle.Event.ON_RESUME) {
                excluida = excluidaDeBateria(contexto)
                notifica = tienePermisoNotificaciones(contexto)
                // Idempotente; además vuelve a publicar la notificación fija si se acaba de conceder el permiso.
                ServicioImpresion.iniciar(contexto)
            }
        }
        ciclo?.addObserver(observador)
        onDispose { ciclo?.removeObserver(observador) }
    }
    LaunchedEffect(Unit) {
        if (requierePermisoNotificaciones() && !notifica && !permisoPedido) {
            permisoPedido = true
            solicitud.launch(Manifest.permission.POST_NOTIFICATIONS)
        }
    }

    return AvisosSistema.avisos(excluida, requierePermisoNotificaciones(), notifica)
}

/**
 * Pantalla principal: conexión, impresora Activa con su disponibilidad, retenidos, alarma, avisos, últimos resultados y
 * trabajos «Con fallo». No fuerza la pantalla encendida (029/RF-07).
 */
@Composable
fun Principal(app: AppImpresion, alAbrirImpresoras: () -> Unit, alAbrirRegistro: () -> Unit) {
    val estado by app.estadoApp.estado.collectAsState()
    val contexto = LocalContext.current
    val avisos = avisosDeSistema()
    var confirmarDesvincular by remember { mutableStateOf(false) }

    if (confirmarDesvincular) {
        AlertDialog(
            onDismissRequest = { confirmarDesvincular = false },
            title = { Text("¿Desvincular esta impresora?") },
            text = { Text("El código es de un solo uso: tendrás que pedir uno nuevo al administrador.") },
            confirmButton = {
                Button(onClick = {
                    confirmarDesvincular = false
                    app.sesion.desvincular()
                }) { Text("Desvincular") }
            },
            dismissButton = {
                OutlinedButton(onClick = { confirmarDesvincular = false }) { Text("Cancelar") }
            },
        )
    }

    LazyColumn(
        modifier = Modifier
            .fillMaxSize()
            .safeDrawingPadding()
            .padding(horizontal = 16.dp),
        verticalArrangement = Arrangement.spacedBy(8.dp),
    ) {
        item {
            Column(verticalArrangement = Arrangement.spacedBy(4.dp), modifier = Modifier.padding(top = 16.dp)) {
                Text("Impresión de pedidos", style = MaterialTheme.typography.headlineSmall)
                Text("Conexión: ${textoConexion(estado.conexion)}", style = MaterialTheme.typography.bodyLarge)
                Text(
                    "Impresora activa: ${estado.impresoraActiva ?: "ninguna"}",
                    style = MaterialTheme.typography.bodyLarge,
                )
                if (estado.impresoraActiva != null) {
                    Text(
                        "Disponibilidad: ${estado.disponibilidad.texto}",
                        style = MaterialTheme.typography.bodyLarge,
                    )
                }
                if (estado.retenidos > 0) {
                    Text(
                        ticketsRetenidos(estado.retenidos),
                        color = MaterialTheme.colorScheme.error,
                        style = MaterialTheme.typography.bodyLarge,
                    )
                }
                estado.aviso?.let {
                    Text(it, color = MaterialTheme.colorScheme.error, style = MaterialTheme.typography.bodyLarge)
                }
            }
        }
        if (estado.alarma.activa) {
            item {
                Card(
                    modifier = Modifier.fillMaxWidth(),
                    colors = CardDefaults.cardColors(
                        containerColor = MaterialTheme.colorScheme.errorContainer,
                        contentColor = MaterialTheme.colorScheme.onErrorContainer,
                    ),
                ) {
                    Column(modifier = Modifier.padding(12.dp), verticalArrangement = Arrangement.spacedBy(4.dp)) {
                        Text("Alarma de impresión", style = MaterialTheme.typography.titleMedium)
                        estado.alarma.motivos.forEach { Text(it, style = MaterialTheme.typography.bodyLarge) }
                        Button(onClick = { app.estadoApp.silenciar() }) { Text("Silenciar") }
                    }
                }
            }
        }
        items(avisos) { aviso ->
            Card(modifier = Modifier.fillMaxWidth()) {
                Column(modifier = Modifier.padding(12.dp), verticalArrangement = Arrangement.spacedBy(4.dp)) {
                    Text(aviso, style = MaterialTheme.typography.bodyMedium)
                    if (aviso == AvisosSistema.BATERIA) {
                        Button(onClick = { pedirExclusionBateria(contexto) }) { Text("Excluir de la optimización") }
                    }
                }
            }
        }
        item {
            Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                Button(onClick = alAbrirImpresoras) { Text("Impresoras") }
                OutlinedButton(onClick = alAbrirRegistro) { Text("Registro") }
                OutlinedButton(onClick = { confirmarDesvincular = true }) { Text("Desvincular") }
            }
        }

        item {
            Column {
                HorizontalDivider()
                Text("Con fallo", style = MaterialTheme.typography.titleMedium, modifier = Modifier.padding(top = 8.dp))
            }
        }
        if (estado.fallos.isEmpty()) {
            item { Text("Sin trabajos con fallo", style = MaterialTheme.typography.bodyMedium) }
        } else {
            item {
                Button(onClick = { app.estadoApp.reintentarTodos() }) { Text("Reintentar todos") }
            }
            items(estado.fallos, key = { it.trabajo.id }) { fila ->
                Card(modifier = Modifier.fillMaxWidth()) {
                    Row(
                        modifier = Modifier.padding(12.dp),
                        verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.spacedBy(8.dp),
                    ) {
                        Column(modifier = Modifier.weight(1f)) {
                            Text(
                                "#${fila.trabajo.numeroOrden} · ${fila.trabajo.estacion}",
                                style = MaterialTheme.typography.titleSmall,
                            )
                            Text(
                                fila.motivo ?: "Motivo no disponible",
                                style = MaterialTheme.typography.bodySmall,
                            )
                            Text(
                                "Intentos: ${fila.trabajo.intentos}",
                                style = MaterialTheme.typography.bodySmall,
                            )
                        }
                        OutlinedButton(onClick = { app.estadoApp.reintentar(fila.trabajo.id) }) {
                            Text("Reintentar")
                        }
                    }
                }
            }
        }

        item {
            Column {
                HorizontalDivider()
                Text(
                    "Últimos resultados",
                    style = MaterialTheme.typography.titleMedium,
                    modifier = Modifier.padding(top = 8.dp),
                )
            }
        }
        if (estado.resultados.isEmpty()) {
            item { Text("Aún no se ha impreso nada", style = MaterialTheme.typography.bodyMedium) }
        } else {
            items(estado.resultados) { r ->
                Text(
                    textoResultado(r),
                    color = if (r.impreso) MaterialTheme.colorScheme.onSurface else MaterialTheme.colorScheme.error,
                    style = MaterialTheme.typography.bodyMedium,
                )
            }
        }
        item { Column(modifier = Modifier.padding(bottom = 16.dp)) {} }
    }
}
