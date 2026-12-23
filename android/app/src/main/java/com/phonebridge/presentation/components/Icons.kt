package com.phonebridge.presentation.components

import androidx.compose.foundation.Canvas
import androidx.compose.foundation.layout.size
import androidx.compose.runtime.Composable
import androidx.compose.runtime.remember
import androidx.compose.ui.Modifier
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.Path
import androidx.compose.ui.graphics.StrokeCap
import androidx.compose.ui.graphics.StrokeJoin
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.graphics.drawscope.withTransform
import androidx.compose.ui.graphics.vector.PathParser
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp

/**
 * Iconos de línea (cuadrícula 24) como trazados SVG propios: sin dependencia de iconos extendidos.
 * Los arcos llevan las banderas separadas (`0 1 0`) para que cualquier intérprete los lea igual.
 */
object IconPaths {
    private const val CIRCLE = "M12 3a9 9 0 1 0 0 18 9 9 0 0 0 0-18z"
    const val HOME = "M4 11l8-7 8 7v9h-5v-6H9v6H4z"
    const val GRID = "M4 4h7v7H4zM13 4h7v7h-7zM4 13h7v7H4zM13 13h7v7h-7z"
    const val PC = "M3 5h18v11H3zM8 20h8M12 16v4"
    const val MORE = "${CIRCLE}M8 12h.01M12 12h.01M16 12h.01"
    const val USB = "M12 3v13M12 16a2.5 2.5 0 1 0 0 5 2.5 2.5 0 0 0 0-5zM12 9l4-2.5V4M12 12l-4-2.5"
    const val CHECK = "${CIRCLE}M8 12.5l2.5 2.5L16 9.5"
    const val ALERT = "M12 4l9 16H3zM12 10v4M12 17.5v.01"
    const val CLOCK = "${CIRCLE}M12 7v5l3 2"
    const val BACK = "M15 6l-6 6 6 6"
    const val DOWN = "M6 9l6 6 6-6"
    const val CHEVRON = "M9 6l6 6-6 6"
    const val SUN = "M12 4V2M12 22v-2M4 12H2M22 12h-2M5.6 5.6L4.2 4.2M19.8 19.8l-1.4-1.4M5.6 18.4l-1.4 1.4M19.8 4.2l-1.4 1.4M12 7a5 5 0 1 0 0 10 5 5 0 0 0 0-10z"
    const val MOON = "M20 14.5A8.5 8.5 0 0 1 9.5 4 8.5 8.5 0 1 0 20 14.5z"
    const val GLOBE = "${CIRCLE}M3 12h18M12 3c3 3 3 15 0 18M12 3c-3 3-3 15 0 18"
    const val HELP = "${CIRCLE}M9.5 9.5a2.5 2.5 0 1 1 4 2c-.8.6-1.5 1-1.5 2M12 17v.01"
}

/** Dibuja un trazado de línea de la cuadrícula 24 con el color y grosor dados. */
@Composable
fun PathIcon(path: String, color: Color, modifier: Modifier = Modifier, size: Dp = 24.dp, strokeWidth: Float = 1.9f) {
    val parsed = remember(path) { PathParser().parsePathString(path).toPath() }
    Canvas(modifier.size(size)) {
        val s = this.size.minDimension / 24f
        withTransform({ scale(s, s, pivot = Offset.Zero) }) {
            drawPath(parsed, color, style = Stroke(width = strokeWidth, cap = StrokeCap.Round, join = StrokeJoin.Round))
        }
    }
}

/** Una pieza del dibujo de una herramienta: su forma y cómo se rellena. */
enum class Fill { BODY, PAPER, INK, NONE }

class ArtPart(val fill: Fill, val path: String)

/** Geometría de las herramientas (cuadrícula 64): [rr] rectángulo redondeado, [ci] círculo. */
object ToolShapes {
    private fun rr(x: Number, y: Number, w: Number, h: Number, r: Number): String {
        val xi = x.toDouble(); val yi = y.toDouble(); val wi = w.toDouble(); val hi = h.toDouble(); val ri = r.toDouble()
        fun n(v: Double) = if (v % 1.0 == 0.0) v.toInt().toString() else v.toString()

        return "M${n(xi + ri)} ${n(yi)}h${n(wi - 2 * ri)}a${n(ri)} ${n(ri)} 0 0 1 ${n(ri)} ${n(ri)}v${n(hi - 2 * ri)}" +
            "a${n(ri)} ${n(ri)} 0 0 1 -${n(ri)} ${n(ri)}h-${n(wi - 2 * ri)}a${n(ri)} ${n(ri)} 0 0 1 -${n(ri)} -${n(ri)}" +
            "v-${n(hi - 2 * ri)}a${n(ri)} ${n(ri)} 0 0 1 ${n(ri)} -${n(ri)}z"
    }

    private fun ci(x: Number, y: Number, r: Number): String {
        fun n(v: Double) = if (v % 1.0 == 0.0) v.toInt().toString() else v.toString()
        val xd = x.toDouble(); val yd = y.toDouble(); val rd = r.toDouble()
        return "M${n(xd - rd)} ${n(yd)}a${n(rd)} ${n(rd)} 0 1 0 ${n(2 * rd)} 0a${n(rd)} ${n(rd)} 0 1 0 -${n(2 * rd)} 0z"
    }

    val speaker = listOf(
        ArtPart(Fill.BODY, rr(8, 6, 48, 52, 10)), ArtPart(Fill.PAPER, ci(32, 38, 15)),
        ArtPart(Fill.INK, ci(32, 38, 6)), ArtPart(Fill.PAPER, ci(32, 17, 4.5)),
    )
    val mic = listOf(
        ArtPart(Fill.NONE, "M15 30a17 17 0 0 0 34 0"), ArtPart(Fill.NONE, "M32 47v9M22 58h20"),
        ArtPart(Fill.BODY, rr(22, 4, 20, 34, 10)), ArtPart(Fill.NONE, "M27 14h10M27 20h10M27 26h10"),
    )
    val camera = listOf(
        ArtPart(Fill.BODY, rr(6, 18, 52, 38, 8)), ArtPart(Fill.BODY, rr(20, 10, 18, 10, 3)),
        ArtPart(Fill.PAPER, ci(32, 37, 13)), ArtPart(Fill.INK, ci(32, 37, 6)), ArtPart(Fill.PAPER, ci(50, 26, 2.5)),
    )
    val screen = listOf(
        ArtPart(Fill.BODY, rr(5, 8, 54, 38, 6)), ArtPart(Fill.PAPER, rr(10, 13, 44, 28, 3)),
        ArtPart(Fill.INK, "M28 18v16l4-3.5 3 7 3.5-1.5-3-6.5 5-.5z"), ArtPart(Fill.NONE, "M32 46v8M20 56h24"),
    )
    val keyboard = listOf(
        ArtPart(Fill.BODY, rr(3, 16, 58, 34, 7)),
        ArtPart(
            Fill.PAPER,
            listOf(8, 17, 26, 35, 44).joinToString("") { rr(it, 21, 8, 7, 2) } +
                listOf(11, 20, 29, 38, 47).joinToString("") { rr(it, 30, 8, 7, 2) } + rr(17, 39, 30, 7, 2),
        ),
    )
    val morse = listOf(
        ArtPart(Fill.BODY, rr(6, 46, 52, 10, 3)), ArtPart(Fill.INK, rr(25, 36, 7, 10, 1)),
        ArtPart(Fill.BODY, "M10 36l38-12 3 8-38 12z"), ArtPart(Fill.PAPER, ci(50, 22, 7)),
    )
    val remote = listOf(
        ArtPart(Fill.BODY, rr(4, 18, 56, 32, 15)), ArtPart(Fill.NONE, "M17 28v14M10 35h14"),
        ArtPart(Fill.PAPER, ci(43, 31, 4)), ArtPart(Fill.PAPER, ci(51, 38, 4)),
    )
}

private val Ink = Color(0xFF1B1B1B)

/** Dibujo de una herramienta (cuadrícula 64): cuerpo blanco, detalles del color vivo y tinta oscura. */
@Composable
fun ToolArt(parts: List<ArtPart>, vivid: Color, modifier: Modifier = Modifier, size: Dp = 64.dp, strokeWidth: Float = 2.4f) {
    val parsed = remember(parts) { parts.map { PathParser().parsePathString(it.path).toPath() } }
    Canvas(modifier.size(size)) {
        val s = this.size.minDimension / 64f
        withTransform({ scale(s, s, pivot = Offset.Zero) }) {
            parts.forEachIndexed { i, part ->
                val p: Path = parsed[i]
                when (part.fill) {
                    Fill.BODY -> drawPath(p, Color.White)
                    Fill.PAPER -> drawPath(p, vivid)
                    Fill.INK -> drawPath(p, Ink)
                    Fill.NONE -> Unit
                }
                drawPath(p, Ink, style = Stroke(width = strokeWidth, cap = StrokeCap.Round, join = StrokeJoin.Round))
            }
        }
    }
}
