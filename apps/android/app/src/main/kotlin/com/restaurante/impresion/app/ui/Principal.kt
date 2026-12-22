package com.restaurante.impresion.app.ui

import android.app.Activity
import android.content.Context
import android.content.ContextWrapper
import android.view.WindowManager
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
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.unit.dp
import com.restaurante.impresion.EstadoConexion
import com.restaurante.impresion.PoliticaPantalla
import com.restaurante.impresion.ResultadoTrabajo
import com.restaurante.impresion.app.AppImpresion
import java.time.ZoneId
import java.time.format.DateTimeFormatter

private val FORMATO_HORA: DateTimeFormatter = DateTimeFormatter.ofPattern("HH:mm:ss").withZone(ZoneId.systemDefault())

private tailrec fun Context.buscarActividad(): Activity? = when (this) {
    is Activity -> this
    is ContextWrapper -> baseContext.buscarActividad()
    else -> null
}

/** `FLAG_KEEP_SCREEN_ON` sólo mientras esta pantalla está en composición (RF-22). */
@Composable
private fun MantenerPantallaEncendida(activar: Boolean) {
    val contexto = LocalContext.current
    DisposableEffect(activar) {
        val ventana = contexto.buscarActividad()?.window
        if (activar) ventana?.addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON)
        onDispose { ventana?.clearFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON) }
    }
}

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

/** Pantalla principal: conexión, impresora Activa, aviso, últimos resultados y trabajos «Con fallo» (RF-15, RF-19..22). */
@Composable
fun Principal(app: AppImpresion, alAbrirImpresoras: () -> Unit) {
    val estado by app.estadoApp.estado.collectAsState()
    MantenerPantallaEncendida(PoliticaPantalla.MANTENER_ENCENDIDA_EN_PRINCIPAL)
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
                estado.aviso?.let {
                    Text(it, color = MaterialTheme.colorScheme.error, style = MaterialTheme.typography.bodyLarge)
                }
            }
        }
        item {
            Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                Button(onClick = alAbrirImpresoras) { Text("Impresoras") }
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
