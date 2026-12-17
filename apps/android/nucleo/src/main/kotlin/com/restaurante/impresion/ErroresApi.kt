package com.restaurante.impresion

sealed class ErrorApi(mensaje: String?, causa: Throwable? = null) : Exception(mensaje, causa) {
    class NoAutorizado : ErrorApi("Dispositivo no autorizado")
    class NoEncontrado : ErrorApi("No encontrado")
    class Conflicto(val mensajeServidor: String) : ErrorApi(mensajeServidor)
    /** El ticket del reclamo está vacío o no es base64 válido. Sin causa ni contenido (Art. 1). */
    class TicketInvalido : ErrorApi("Ticket inválido")
    class ErrorRed(val causaRed: Throwable?) : ErrorApi("Error de red", causaRed)
}
