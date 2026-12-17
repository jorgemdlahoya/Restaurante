package com.restaurante.impresion

import okhttp3.HttpUrl.Companion.toHttpUrlOrNull

sealed class ResultadoVinculacion {
    data object Exito : ResultadoVinculacion()
    data class Rechazada(val mensaje: String) : ResultadoVinculacion()
}

/** Valida los datos de vinculación contra el servidor y sólo guarda si responde 200. */
class ServicioVinculacion(
    private val api: (Vinculacion) -> ClienteImpresionApi,
    private val almacen: AlmacenVinculacion,
) {
    suspend fun vincular(datos: Vinculacion): ResultadoVinculacion {
        val candidato = Vinculacion(
            servidor = datos.servidor.trim().trimEnd('/'),
            restaurante = datos.restaurante.trim(),
            sucursal = datos.sucursal.trim(),
            codigo = datos.codigo.trim(),
        )
        if (candidato.servidor.isEmpty() || candidato.restaurante.isEmpty() ||
            candidato.sucursal.isEmpty() || candidato.codigo.isEmpty()
        ) {
            return ResultadoVinculacion.Rechazada("Completa todos los campos")
        }
        if (candidato.codigo.any { it.code !in 0x21..0x7E }) {
            return ResultadoVinculacion.Rechazada("Código no válido")
        }
        val url = candidato.servidor.toHttpUrlOrNull()
        if (url == null || (url.scheme != "http" && url.scheme != "https")) {
            return ResultadoVinculacion.Rechazada("La dirección del servidor no es válida")
        }
        return try {
            api(candidato).listarTrabajos()
            almacen.guardar(candidato)
            ResultadoVinculacion.Exito
        } catch (e: ErrorApi.NoAutorizado) {
            ResultadoVinculacion.Rechazada("Código no válido")
        } catch (e: ErrorApi.NoEncontrado) {
            ResultadoVinculacion.Rechazada("Sucursal no encontrada")
        } catch (e: ErrorApi.ErrorRed) {
            ResultadoVinculacion.Rechazada("Sin conexión con el servidor")
        } catch (e: ErrorApi.Conflicto) {
            ResultadoVinculacion.Rechazada("El servidor rechazó la vinculación")
        }
    }
}
