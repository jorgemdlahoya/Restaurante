package com.restaurante.impresion.app.ui

import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.safeDrawingPadding
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.Button
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalClipboardManager
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.text.AnnotatedString
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.text.input.PasswordVisualTransformation
import androidx.compose.ui.unit.dp
import com.restaurante.impresion.ResultadoVinculacion
import com.restaurante.impresion.Vinculacion
import com.restaurante.impresion.app.AppImpresion
import com.restaurante.impresion.app.ServicioImpresion
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.launch

private const val ERROR_ALMACEN =
    "No se pudo guardar la vinculación de forma segura en este teléfono. Inténtalo de nuevo o reinicia la app."

/**
 * Pantalla de vinculación (RF-01, RF-02, RF-04). El código se enmascara y nunca se guarda en el estado de
 * instancia ni se registra (Art. 1).
 */
@Composable
fun Vincular(
    app: AppImpresion,
    aviso: String?,
    errorGuardado: String?,
    alCambiarErrorGuardado: (String?) -> Unit,
) {
    var servidor by rememberSaveable { mutableStateOf("") }
    var restaurante by rememberSaveable { mutableStateOf("") }
    var sucursal by rememberSaveable { mutableStateOf("") }
    // `remember` y no `rememberSaveable`: el código es secreto y no debe ir al estado de instancia.
    var codigo by remember { mutableStateOf("") }
    var mensaje by remember { mutableStateOf<String?>(null) }
    var ocupado by remember { mutableStateOf(false) }

    val contexto = LocalContext.current
    val portapapeles = LocalClipboardManager.current
    val scope = rememberCoroutineScope()

    fun vincular() {
        if (ocupado) return
        ocupado = true
        mensaje = null
        alCambiarErrorGuardado(null)
        scope.launch {
            try {
                val datos = Vinculacion(servidor, restaurante, sucursal, codigo)
                when (val r = app.servicioVinculacion.vincular(datos)) {
                    is ResultadoVinculacion.Exito -> {
                        if (app.almacen.leer() == null) {
                            // El Keystore no pudo persistirla: no se deja una vinculación que se perdería al cerrar.
                            app.sesion.desvincular()
                            alCambiarErrorGuardado(ERROR_ALMACEN)
                        } else {
                            codigo = ""
                            // El código es de un solo uso: no se deja copiado en el portapapeles.
                            portapapeles.setText(AnnotatedString(""))
                            ServicioImpresion.iniciar(contexto)
                            // Se pide una vez al terminar de vincular (029/RF-05); si se rechaza queda el aviso.
                            if (!excluidaDeBateria(contexto)) pedirExclusionBateria(contexto)
                        }
                    }
                    is ResultadoVinculacion.Rechazada -> mensaje = r.mensaje
                }
            } catch (e: CancellationException) {
                throw e
            } catch (e: Exception) {
                mensaje = "No se pudo vincular. Inténtalo de nuevo"
            } finally {
                ocupado = false
            }
        }
    }

    Column(
        modifier = Modifier
            .fillMaxSize()
            .safeDrawingPadding()
            .verticalScroll(rememberScrollState())
            .padding(16.dp),
        verticalArrangement = Arrangement.spacedBy(12.dp),
    ) {
        Text("Vincular impresora", style = MaterialTheme.typography.headlineSmall)
        Text(
            "Escribe los datos de la sucursal y el código de vinculación que muestra el backoffice " +
                "(se muestra una sola vez).",
            style = MaterialTheme.typography.bodyMedium,
        )

        if (aviso != null) {
            Text(aviso, color = MaterialTheme.colorScheme.error, style = MaterialTheme.typography.bodyMedium)
        }

        OutlinedTextField(
            value = servidor,
            onValueChange = { servidor = it },
            label = { Text("Servidor (https://…)") },
            singleLine = true,
            keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Uri),
            modifier = Modifier.fillMaxWidth(),
        )
        OutlinedTextField(
            value = restaurante,
            onValueChange = { restaurante = it },
            label = { Text("Restaurante") },
            singleLine = true,
            modifier = Modifier.fillMaxWidth(),
        )
        OutlinedTextField(
            value = sucursal,
            onValueChange = { sucursal = it },
            label = { Text("Sucursal") },
            singleLine = true,
            modifier = Modifier.fillMaxWidth(),
        )
        OutlinedTextField(
            value = codigo,
            onValueChange = { codigo = it },
            label = { Text("Código de vinculación") },
            singleLine = true,
            visualTransformation = PasswordVisualTransformation(),
            keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Password),
            modifier = Modifier.fillMaxWidth(),
        )

        Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
            OutlinedButton(
                onClick = {
                    val texto = portapapeles.getText()?.text
                    if (texto.isNullOrBlank()) {
                        mensaje = "El portapapeles está vacío"
                    } else {
                        codigo = texto.trim()
                        mensaje = null
                    }
                },
                enabled = !ocupado,
            ) {
                Text("Pegar código")
            }
            Button(onClick = { vincular() }, enabled = !ocupado) {
                Text(if (ocupado) "Vinculando…" else "Vincular")
            }
        }

        mensaje?.let {
            Text(it, color = MaterialTheme.colorScheme.error, style = MaterialTheme.typography.bodyMedium)
        }
        errorGuardado?.let {
            Text(it, color = MaterialTheme.colorScheme.error, style = MaterialTheme.typography.bodyMedium)
        }
    }
}
