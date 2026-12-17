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

// El módulo `app` (Android) se añade en una tarea posterior; aquí sólo el núcleo JVM.
include(":nucleo")
