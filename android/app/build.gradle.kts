plugins {
    id("com.android.application")
    id("org.jetbrains.kotlin.android")
}

android {
    namespace = "app.islamicbrowser"
    compileSdk = 34

    defaultConfig {
        applicationId = "app.islamicbrowser"
        minSdk = 24
        targetSdk = 34
        versionCode = (project.findProperty("vcode") as String?)?.toInt() ?: 1
        versionName = (project.findProperty("vname") as String?) ?: "1.0.0"
    }

    // Release key comes from CI (KS_PATH / KS_PASS / KS_ALIAS); without it the build falls back to the debug key.
    val ksPath = System.getenv("KS_PATH")
    signingConfigs {
        if (ksPath != null) create("rel") {
            storeFile = file(ksPath)
            storePassword = System.getenv("KS_PASS")
            keyAlias = System.getenv("KS_ALIAS")
            keyPassword = System.getenv("KS_PASS")
            storeType = "pkcs12"
        }
    }
    buildTypes {
        release {
            isMinifyEnabled = false
            signingConfig = if (ksPath != null) signingConfigs.getByName("rel") else signingConfigs.getByName("debug")
        }
    }
    compileOptions {
        sourceCompatibility = JavaVersion.VERSION_17
        targetCompatibility = JavaVersion.VERSION_17
    }
    kotlinOptions { jvmTarget = "17" }
    sourceSets["main"].assets.srcDir(layout.buildDirectory.dir("generated/pages"))
}

dependencies {
    implementation("androidx.webkit:webkit:1.11.0")
    implementation("androidx.core:core-ktx:1.13.1")
}

// the same HTML pages as the desktop apps are bundled into the app
val copyPages by tasks.registering(Copy::class) {
    from("../../src") { include("home.html", "settings.html", "history.html", "bookmarks.html", "logo.png", "blocklist.txt") }
    into(layout.buildDirectory.dir("generated/pages/pages"))
}
tasks.matching { it.name.startsWith("merge") && it.name.endsWith("Assets") }.configureEach { dependsOn(copyPages) }
