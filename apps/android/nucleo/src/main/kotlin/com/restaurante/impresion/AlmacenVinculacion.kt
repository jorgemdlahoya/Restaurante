package com.restaurante.impresion

interface AlmacenVinculacion {
    fun leer(): Vinculacion?
    fun guardar(v: Vinculacion)
    fun borrar()
}
