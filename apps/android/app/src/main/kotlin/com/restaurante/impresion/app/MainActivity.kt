package com.restaurante.impresion.app

import android.os.Bundle
import androidx.activity.ComponentActivity
import androidx.activity.compose.setContent
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Surface
import com.restaurante.impresion.app.ui.Navegacion

class MainActivity : ComponentActivity() {
    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        val app = application as AppImpresion
        setContent {
            MaterialTheme {
                Surface {
                    Navegacion(app)
                }
            }
        }
    }
}
