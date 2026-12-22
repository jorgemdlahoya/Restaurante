package com.restaurante.impresion

/** Preferencias del dispositivo: la impresora Activa elegida (RF-15). */
interface AlmacenPreferencias {
    fun leerActiva(): ImpresoraEmparejada?
    fun guardarActiva(i: ImpresoraEmparejada)
}
