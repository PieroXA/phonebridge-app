package com.phonebridge

import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test
import java.io.File

/**
 * Hace cumplir la regla de dependencia (docs/architecture.md): un solo módulo Gradle no la protege
 * el compilador, así que se revisan los fuentes de cada capa.
 */
class DependencyRuleTest {
    private val root = File("src/main/java/com/phonebridge")

    private val platform = listOf("android.", "androidx.", "java.net.", "javax.")
    private val outerLayers = listOf("com.phonebridge.application.", "com.phonebridge.infrastructure.", "com.phonebridge.presentation.")

    /** Capa → prefijos prohibidos (Compose fuera de presentation se comprueba aparte). */
    private val rules: Map<String, List<String>> = mapOf(
        "domain" to platform + outerLayers + "kotlinx.coroutines.",
        "application" to platform + listOf("com.phonebridge.infrastructure.", "com.phonebridge.presentation."),
        "infrastructure" to listOf("com.phonebridge.presentation.", "androidx.compose."),
        "presentation" to listOf("com.phonebridge.infrastructure."),
    )

    /** Líneas de código (no comentarios) que mencionan un prefijo prohibido, como `archivo:línea`. */
    private fun violations(name: String, text: String, banned: List<String>): List<String> =
        text.lines().mapIndexedNotNull { i, line ->
            val code = line.trim()
            if (code.startsWith("//") || code.startsWith("*") || code.startsWith("/*")) return@mapIndexedNotNull null
            val hit = banned.firstOrNull { Regex("(^|[^\\w.])" + Regex.escape(it)).containsMatchIn(code) }
            hit?.let { "$name:${i + 1} usa '$it'" }
        }

    private fun layerFiles(layer: String): List<File> =
        File(root, layer).walkTopDown().filter { it.isFile && it.extension == "kt" }.toList()

    @Test fun everyLayerHasSourcesSoTheScanIsNotVacuous() {
        for (layer in rules.keys) assertTrue("Capa sin fuentes: $layer", layerFiles(layer).isNotEmpty())
        assertTrue(layerFiles("domain").size >= 2)
        assertTrue(layerFiles("application").size >= 2)
    }

    @Test fun layersOnlyDependInward() {
        val found = rules.flatMap { (layer, banned) ->
            layerFiles(layer).flatMap { violations("$layer/${it.name}", it.readText(), banned) }
        }
        assertEquals("Violaciones de la regla de dependencia:\n" + found.joinToString("\n"), emptyList<String>(), found)
    }

    @Test fun composeIsOnlyUsedInPresentation() {
        val found = root.walkTopDown().filter { it.isFile && it.extension == "kt" }
            .filter { it.relativeTo(root).path.startsWith("presentation").not() }
            .flatMap { violations(it.name, it.readText(), listOf("androidx.compose.")) }.toList()
        assertEquals(emptyList<String>(), found)
    }

    // Control negativo: el detector debe poder fallar con el defecto que busca.
    @Test fun scannerDetectsASyntheticViolationAndIgnoresComments() {
        val bad = "package x\nimport java.net.Socket\n// import android.util.Log\nval s = java.net.Socket()\n"
        val found = violations("Fake.kt", bad, rules.getValue("application"))
        assertEquals(listOf("Fake.kt:2 usa 'java.net.'", "Fake.kt:4 usa 'java.net.'"), found)
        assertTrue(violations("Ok.kt", "import java.io.IOException\nimport kotlinx.coroutines.flow.Flow\n", rules.getValue("application")).isEmpty())
    }
}
