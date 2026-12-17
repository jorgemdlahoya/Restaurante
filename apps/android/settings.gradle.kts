pluginManagement {
    repositories {
        gradlePluginPortal()
        google()
        mavenCentral()
    }
}

dependencyResolutionManagement {
    repositories {
        google()
        mavenCentral()
    }
}

rootProject.name = "impresion-android"

include(":nucleo")

// El módulo `app` (Android) necesita el SDK de Android para configurarse. Se incluye sólo si el SDK
// está disponible (ANDROID_HOME / ANDROID_SDK_ROOT o `sdk.dir` en local.properties); así
// `./gradlew :nucleo:test` sigue funcionando en entornos sin SDK (contenedor del arnés).
val sdkDisponible: Boolean = run {
    val deEntorno = listOf("ANDROID_HOME", "ANDROID_SDK_ROOT")
        .mapNotNull { System.getenv(it) }
        .any { it.isNotBlank() && file(it).isDirectory }
    val local = file("local.properties")
    val deLocal = local.isFile && local.readLines().any { it.trim().startsWith("sdk.dir=") }
    deEntorno || deLocal
}
if (sdkDisponible) include(":app")
