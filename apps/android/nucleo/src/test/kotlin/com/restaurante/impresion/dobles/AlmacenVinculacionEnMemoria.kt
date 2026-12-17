package com.restaurante.impresion.dobles

import com.restaurante.impresion.AlmacenVinculacion
import com.restaurante.impresion.Vinculacion

class AlmacenVinculacionEnMemoria(private var actual: Vinculacion? = null) : AlmacenVinculacion {
    override fun leer(): Vinculacion? = actual
    override fun guardar(v: Vinculacion) {
        actual = v
    }

    override fun borrar() {
        actual = null
    }
}
