package com.phonebridge.presentation

import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test
import java.io.File

/**
 * Las 5 traducciones deben tener exactamente las mismas claves y los mismos marcadores (%1$d…) que el
 * idioma base: una clave que falta se vería en español (o con un marcador roto) en otro idioma.
 */
class StringsTest {
    private val res = File("src/main/res")

    // `values` (sin etiqueta) es el inglés por defecto; el español tiene su propia carpeta `values-es`.
    private val languages = listOf("values" to "en", "values-es" to "es", "values-pt" to "pt", "values-fr" to "fr", "values-de" to "de")

    /** nombre → texto de cada `<string>`. */
    private fun parse(xml: String): Map<String, String> =
        Regex("""<string name="([^"]+)"[^>]*>(.*?)</string>""", RegexOption.DOT_MATCHES_ALL)
            .findAll(xml).associate { it.groupValues[1] to it.groupValues[2] }

    private fun placeholders(text: String): List<String> =
        Regex("""%\d\$[a-z]""").findAll(text).map { it.value }.sorted().toList()

    /** Problemas de [other] respecto a [base]: claves que faltan, sobran o con marcadores distintos. */
    private fun problems(base: Map<String, String>, other: Map<String, String>): List<String> =
        (base.keys - other.keys).map { "falta '$it'" } +
            (other.keys - base.keys).map { "sobra '$it'" } +
            base.keys.intersect(other.keys).filter { placeholders(base.getValue(it)) != placeholders(other.getValue(it)) }
                .map { "marcadores distintos en '$it'" } +
            other.filterValues { it.isBlank() }.keys.map { "vacía '$it'" }

    private fun load(dir: String) = parse(File(res, "$dir/strings.xml").readText())

    @Test fun everyLanguageHasTheSameKeysAndPlaceholdersAsTheBase() {
        val base = load("values") // inglés por defecto
        assertTrue("El idioma base debe tener textos", base.size > 30)
        for ((dir, code) in languages.drop(1)) {
            assertEquals("Traducción '$code' incompleta o distinta", emptyList<String>(), problems(base, load(dir)))
        }
    }

    @Test fun translationsAreReallyTranslatedNotCopiedFromTheBase() {
        val base = load("values") // inglés por defecto
        // Algunas claves son iguales en varios idiomas a propósito (nombres propios, «Audio», «Morse»…).
        val sameOnPurpose = setOf("app_name", "cat_audio", "cat_control", "tool_morse", "theme_system", "tech_none", "value_ms", "value_rtt", "volume_value", "port_label", "cat_image")
        // El portugués se omite: comparte muchas palabras reales con el español («Conectar», «Teclado»…).
        for ((dir, code) in languages.filter { it.second in setOf("es", "fr", "de") }) {
            val other = load(dir)
            val copied = base.filter { (k, v) -> k !in sameOnPurpose && other[k] == v }.keys
            assertTrue("'$code' deja sin traducir: $copied", copied.size <= 3)
        }
    }

    // Control negativo: el detector debe poder fallar con el defecto que busca.
    @Test fun detectorFindsMissingExtraAndBrokenPlaceholders() {
        val base = parse("""<string name="a">uno</string><string name="b">%1${'$'}d ms</string><string name="c">tres</string>""")
        val bad = parse("""<string name="a">one</string><string name="b">%1${'$'}s ms</string><string name="z">x</string>""")
        val found = problems(base, bad)
        assertTrue(found.toString(), "falta 'c'" in found && "sobra 'z'" in found && "marcadores distintos en 'b'" in found)
    }

    @Test fun everyOfferedLanguageHasItsResourceFolderAndLocaleEntry() {
        val config = File(res, "xml/locales_config.xml").readText()
        for (l in AppLanguage.entries) {
            assertTrue("Falta carpeta de ${l.tag}", File(res, if (l == AppLanguage.EN) "values" else "values-${l.tag}").isDirectory)
            assertTrue("locales_config sin ${l.tag}", config.contains("android:name=\"${l.tag}\""))
        }
    }
}
