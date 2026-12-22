package com.restaurante.impresion.dobles

import com.restaurante.impresion.AlmacenPreferencias
import com.restaurante.impresion.ImpresoraEmparejada

class AlmacenPreferenciasEnMemoria(private var activa: ImpresoraEmparejada? = null) : AlmacenPreferencias {
    override fun leerActiva(): ImpresoraEmparejada? = activa
    override fun guardarActiva(i: ImpresoraEmparejada) {
        activa = i
    }
}
