package com.restaurante.impresion

/** Textos que comparten la notificación, la pantalla y el registro. */

const val MOTIVO_SIN_CONEXION = "Sin conexión con el servidor"

fun ticketsRetenidos(n: Int): String = if (n == 1) "1 ticket retenido" else "$n tickets retenidos"

fun ticketsConFallo(n: Int): String = if (n == 1) "1 ticket con fallo" else "$n tickets con fallo"

fun motivoImpresoraNoDisponible(retenidos: Int): String = "Impresora no disponible: ${ticketsRetenidos(retenidos)}"

fun motivoImpresoraSinPapel(retenidos: Int): String = "Impresora sin papel: ${ticketsRetenidos(retenidos)}"
