package com.restaurante.impresion.app

import android.content.Context
import android.content.SharedPreferences
import android.util.Log
import androidx.security.crypto.EncryptedSharedPreferences
import androidx.security.crypto.MasterKey
import com.restaurante.impresion.AlmacenPreferencias
import com.restaurante.impresion.AlmacenVinculacion
import com.restaurante.impresion.ImpresoraEmparejada
import com.restaurante.impresion.Vinculacion

/**
 * Almacén en `EncryptedSharedPreferences` (clave maestra AES256-GCM en el Keystore).
 * El código de vinculación nunca va en claro ni en registros (Art. 1). Los fallos del Keystore no se
 * propagan al llamador: se registra sólo el tipo de la excepción y se devuelve null / se ignora.
 */
class AlmacenCifrado(contexto: Context) : AlmacenVinculacion, AlmacenPreferencias {

    private val contextoApp: Context = contexto.applicationContext

    private val prefs: SharedPreferences? by lazy {
        try {
            val clave = MasterKey.Builder(contextoApp)
                .setKeyScheme(MasterKey.KeyScheme.AES256_GCM)
                .build()
            EncryptedSharedPreferences.create(
                contextoApp,
                NOMBRE_ARCHIVO,
                clave,
                EncryptedSharedPreferences.PrefKeyEncryptionScheme.AES256_SIV,
                EncryptedSharedPreferences.PrefValueEncryptionScheme.AES256_GCM,
            )
        } catch (e: Exception) {
            registrar("no se pudo abrir el almacén cifrado", e)
            null
        }
    }

    override fun leer(): Vinculacion? = seguro("leer vinculación", null) {
        val p = prefs
        val servidor = p?.getString(K_SERVIDOR, null)
        val restaurante = p?.getString(K_RESTAURANTE, null)
        val sucursal = p?.getString(K_SUCURSAL, null)
        val codigo = p?.getString(K_CODIGO, null)
        if (servidor == null || restaurante == null || sucursal == null || codigo == null) null
        else Vinculacion(servidor, restaurante, sucursal, codigo)
    }

    override fun guardar(v: Vinculacion) {
        seguro("guardar vinculación", Unit) {
            prefs?.edit()
                ?.putString(K_SERVIDOR, v.servidor)
                ?.putString(K_RESTAURANTE, v.restaurante)
                ?.putString(K_SUCURSAL, v.sucursal)
                ?.putString(K_CODIGO, v.codigo)
                ?.apply()
        }
    }

    override fun borrar() {
        seguro("borrar vinculación", Unit) {
            prefs?.edit()
                ?.remove(K_SERVIDOR)
                ?.remove(K_RESTAURANTE)
                ?.remove(K_SUCURSAL)
                ?.remove(K_CODIGO)
                ?.apply()
        }
    }

    override fun leerActiva(): ImpresoraEmparejada? = seguro("leer impresora activa", null) {
        val p = prefs
        val nombre = p?.getString(K_ACTIVA_NOMBRE, null)
        val direccion = p?.getString(K_ACTIVA_DIRECCION, null)
        if (nombre == null || direccion == null) null else ImpresoraEmparejada(nombre, direccion)
    }

    override fun guardarActiva(i: ImpresoraEmparejada) {
        seguro("guardar impresora activa", Unit) {
            prefs?.edit()
                ?.putString(K_ACTIVA_NOMBRE, i.nombre)
                ?.putString(K_ACTIVA_DIRECCION, i.direccion)
                ?.apply()
        }
    }

    private inline fun <T> seguro(operacion: String, porDefecto: T, bloque: () -> T): T =
        try {
            bloque()
        } catch (e: Exception) {
            registrar("falló $operacion", e)
            porDefecto
        }

    /** Sólo el tipo de la excepción: nunca mensajes ni valores guardados. */
    private fun registrar(texto: String, e: Exception) {
        Log.w(ETIQUETA, "$texto (${e.javaClass.simpleName})")
    }

    private companion object {
        const val ETIQUETA = "AlmacenCifrado"
        const val NOMBRE_ARCHIVO = "impresion_segura"
        const val K_SERVIDOR = "vinc_servidor"
        const val K_RESTAURANTE = "vinc_restaurante"
        const val K_SUCURSAL = "vinc_sucursal"
        const val K_CODIGO = "vinc_codigo"
        const val K_ACTIVA_NOMBRE = "activa_nombre"
        const val K_ACTIVA_DIRECCION = "activa_direccion"
    }
}
