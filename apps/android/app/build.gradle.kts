plugins {
    alias(libs.plugins.android.application)
    // Sin versión: el plugin de Kotlin ya está en el classpath del raíz (kotlin.jvm, apply false) y
    // Gradle rechaza declararlo de nuevo con versión. AGP y Compose llevan la versión del catálogo
    // aquí y no en el raíz, para que `:nucleo:test` no resuelva AGP cuando no hay SDK.
    id("org.jetbrains.kotlin.android")
    alias(libs.plugins.kotlin.compose)
}

android {
    namespace = "com.restaurante.impresion.app"
    compileSdk = 35

    defaultConfig {
        applicationId = "com.restaurante.impresion"
        minSdk = 26
        targetSdk = 35
        versionCode = 1
        versionName = "1.0"
    }

    buildTypes {
        release {
            isMinifyEnabled = false
        }
    }

    compileOptions {
        sourceCompatibility = JavaVersion.VERSION_17
        targetCompatibility = JavaVersion.VERSION_17
    }

    buildFeatures {
        compose = true
    }
}

kotlin {
    jvmToolchain(17)
}

dependencies {
    implementation(project(":nucleo"))
    implementation(libs.coroutines.core)
    implementation(libs.coroutines.android)
    implementation(libs.okhttp)
    implementation(libs.security.crypto)
    implementation(platform(libs.compose.bom))
    implementation("androidx.compose.ui:ui")
    implementation("androidx.compose.material3:material3")
    implementation("androidx.activity:activity-compose:1.9.3")
}
