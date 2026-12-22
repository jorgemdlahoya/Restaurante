package com.restaurante.impresion.app.ui

import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.safeDrawingPadding
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.remember
import androidx.compose.ui.Modifier
import androidx.compose.ui.unit.dp
import com.restaurante.impresion.app.AppImpresion
import com.restaurante.impresion.textoParaPantalla
import java.time.Instant
import java.time.ZoneId
import java.time.format.DateTimeFormatter

/** Registro local de fallos, del más reciente al más antiguo, con fecha y hora del teléfono (RF-19). */
@Composable
fun Registro(app: AppImpresion, alVolver: () -> Unit) {
    val eventos by app.registroFallos.eventos.collectAsState()
    val formato = remember { DateTimeFormatter.ofPattern("dd/MM HH:mm:ss").withZone(ZoneId.systemDefault()) }

    // Un instante ilegible (archivo editado o dañado) se muestra tal cual en lugar de cerrar la app.
    fun fecha(instante: String): String =
        runCatching { formato.format(Instant.parse(instante)) }.getOrDefault(instante)

    LazyColumn(
        modifier = Modifier
            .fillMaxSize()
            .safeDrawingPadding()
            .padding(horizontal = 16.dp),
        verticalArrangement = Arrangement.spacedBy(8.dp),
    ) {
        item {
            Column(verticalArrangement = Arrangement.spacedBy(8.dp), modifier = Modifier.padding(top = 16.dp)) {
                Text("Registro", style = MaterialTheme.typography.headlineSmall)
                OutlinedButton(onClick = alVolver) { Text("Volver") }
            }
        }
        if (eventos.isEmpty()) {
            item { Text("Sin fallos registrados", style = MaterialTheme.typography.bodyMedium) }
        } else {
            items(eventos) { evento ->
                Column(verticalArrangement = Arrangement.spacedBy(2.dp)) {
                    Text(fecha(evento.instante), style = MaterialTheme.typography.labelMedium)
                    Text(evento.textoParaPantalla(), style = MaterialTheme.typography.bodyMedium)
                    HorizontalDivider()
                }
            }
        }
        item { Column(modifier = Modifier.padding(bottom = 16.dp)) {} }
    }
}
