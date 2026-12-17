package com.restaurante.impresion

sealed class ErrorApi(mensaje: String?, causa: Throwable? = null) : Exception(mensaje, causa) {
    class NoAutorizado : ErrorApi("Dispositivo no autorizado")
    class NoEncontrado : ErrorApi("No encontrado")
    class Conflicto(val mensajeServidor: String) : ErrorApi(mensajeServidor)
    class ErrorRed(val causaRed: Throwable?) : ErrorApi("Error de red", causaRed)
}
