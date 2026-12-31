import org.jetbrains.kotlin.gradle.dsl.JvmTarget

plugins {
    alias(libs.plugins.kotlin.jvm)
    application
}

// No toolchain: any JDK 17+ builds it. -Xjdk-release stops calls to newer JDK methods, which crash on Android.
java {
    sourceCompatibility = JavaVersion.VERSION_17
    targetCompatibility = JavaVersion.VERSION_17
}

kotlin {
    compilerOptions {
        jvmTarget.set(JvmTarget.JVM_17)
        freeCompilerArgs.add("-Xjdk-release=17")
    }
}

application {
    mainClass.set("com.areimel.quest3hud.link.server.MainKt")
}

tasks.named<JavaExec>("run") {
    standardInput = System.`in`
}

// The shipped profiles are read from the VR app, so there is no second copy in git.
tasks.processResources {
    from("../../vr/Assets/Hud/Resources/hud/profiles") {
        include("*.json")
        into("shipped")
    }
}

tasks.test {
    val schema = rootDir.resolve("../../packages/schema").canonicalFile
    systemProperty("schemaDir", schema.path)
    inputs.file(schema.resolve("hud-contract.json")).withPathSensitivity(PathSensitivity.RELATIVE)
    inputs.dir(schema.resolve("vectors")).withPathSensitivity(PathSensitivity.RELATIVE)
}

dependencies {
    api(libs.kotlinx.coroutines.core)
    api(libs.kotlinx.serialization.json)
    implementation(libs.ktor.server.cio)
    implementation(libs.ktor.server.websockets)
    runtimeOnly(libs.slf4j.nop)

    testImplementation(libs.junit)
    testImplementation(libs.kotlinx.coroutines.test)
    testImplementation(libs.ktor.client.cio)
    testImplementation(libs.ktor.client.websockets)
}
