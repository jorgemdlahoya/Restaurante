package com.restaurante.impresion.app.ui

import androidx.activity.compose.BackHandler
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import com.restaurante.impresion.app.AppImpresion

/**
 * Navegación mínima: sin vinculación sólo existe «Vincular»; con ella, «Principal», «Impresoras» y «Registro».
 * Cuando la sesión emite `Revincular` (401), la vinculación ya se borró y se vuelve a «Vincular» con el aviso.
 */
@Composable
fun Navegacion(app: AppImpresion) {
    val vinculacion by app.sesion.actual.collectAsState()
    val vinculado = vinculacion != null
    var enImpresoras by rememberSaveable { mutableStateOf(false) }
    var enRegistro by rememberSaveable { mutableStateOf(false) }
    var avisoRevincular by rememberSaveable { mutableStateOf<String?>(null) }
    var errorGuardado by rememberSaveable { mutableStateOf<String?>(null) }

    // El canal de eventos es conflado: si el aviso se emitió antes de colectar, se recibe al empezar.
    // Un Revincular obsoleto (ya hay una vinculación nueva) se ignora.
    LaunchedEffect(Unit) {
        app.sesion.eventos.collect { evento ->
            if (app.sesion.actual.value == null) avisoRevincular = evento.texto
        }
    }
    LaunchedEffect(vinculado) {
        if (vinculado) {
            avisoRevincular = null
        } else {
            enImpresoras = false
            enRegistro = false
        }
    }

    BackHandler(enabled = vinculado && (enImpresoras || enRegistro)) {
        enImpresoras = false
        enRegistro = false
    }

    when {
        !vinculado -> Vincular(
            app = app,
            aviso = avisoRevincular,
            errorGuardado = errorGuardado,
            alCambiarErrorGuardado = { errorGuardado = it },
        )
        enImpresoras -> Impresoras(app = app, alVolver = { enImpresoras = false })
        enRegistro -> Registro(app = app, alVolver = { enRegistro = false })
        else -> Principal(
            app = app,
            alAbrirImpresoras = { enImpresoras = true },
            alAbrirRegistro = { enRegistro = true },
        )
    }
}
