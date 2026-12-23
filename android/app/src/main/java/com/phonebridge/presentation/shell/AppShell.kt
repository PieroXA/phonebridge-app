package com.phonebridge.presentation.shell

import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.WindowInsets
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.navigationBars
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.statusBars
import androidx.compose.foundation.layout.windowInsetsPadding
import androidx.compose.foundation.selection.selectable
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Scaffold
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.unit.dp
import androidx.navigation.NavGraph.Companion.findStartDestination
import androidx.navigation.NavHostController
import androidx.navigation.compose.NavHost
import androidx.navigation.compose.composable
import androidx.navigation.compose.currentBackStackEntryAsState
import androidx.navigation.compose.rememberNavController
import com.phonebridge.R
import com.phonebridge.domain.ConnectionState
import com.phonebridge.presentation.AppLanguage
import com.phonebridge.presentation.AppearanceViewModel
import com.phonebridge.presentation.ConnectError
import com.phonebridge.presentation.LanguageController
import com.phonebridge.presentation.SpeakerViewModel
import com.phonebridge.presentation.components.FitText
import com.phonebridge.presentation.components.IconPaths
import com.phonebridge.presentation.components.PathIcon
import com.phonebridge.presentation.screens.DevicesScreen
import com.phonebridge.presentation.screens.HomeScreen
import com.phonebridge.presentation.screens.MoreSheet
import com.phonebridge.presentation.screens.SpeakerDetailScreen
import com.phonebridge.presentation.screens.ToolsScreen
import com.phonebridge.presentation.theme.Accent
import com.phonebridge.presentation.theme.Pb
import com.phonebridge.presentation.toUi

/** Un destino de la barra inferior: ruta, icono y texto. «Más» no es una ruta: abre una hoja. */
private class NavItem(val route: String?, val icon: String, val label: Int)

private val navItems = listOf(
    NavItem(Routes.HOME, IconPaths.HOME, R.string.nav_home),
    NavItem(Routes.TOOLS, IconPaths.GRID, R.string.nav_tools),
    NavItem(Routes.DEVICES, IconPaths.PC, R.string.nav_devices),
    NavItem(null, IconPaths.MORE, R.string.nav_more),
)

/**
 * Contenedor de la app: cabecera, navegación y hoja «Más». Las herramientas salen de [ToolCatalog]; este
 * contenedor no cambia al añadir una (`shell-add-feature`).
 */
@Composable
fun AppShell(speaker: SpeakerViewModel, appearance: AppearanceViewModel) {
    val nav = rememberNavController()
    val backStack by nav.currentBackStackEntryAsState()
    val route = backStack?.destination?.route ?: Routes.HOME

    val stats by speaker.stats.collectAsState()
    val volume by speaker.volume.collectAsState()
    val host by speaker.host.collectAsState()
    val port by speaker.port.collectAsState()
    val themeMode by appearance.themeMode.collectAsState()
    val ui = stats.toUi()

    var moreOpen by rememberSaveable { mutableStateOf(false) }
    var error by remember { mutableStateOf<ConnectError?>(null) }
    // El aviso de dirección inválida se quita en cuanto hay una conexión en curso.
    LaunchedEffect(stats.state) { if (stats.state != ConnectionState.IDLE) error = null }

    val onPrimary: () -> Unit = {
        if (ui.active) {
            speaker.disconnect()
        } else {
            error = speaker.connect()
            if (error != null && route != Routes.DEVICES) nav.navigateTab(Routes.DEVICES)
        }
    }
    val onOpenTool: (ToolEntry) -> Unit = { tool -> tool.route?.let { nav.navigate(it) { launchSingleTop = true } } }

    Scaffold(
        containerColor = Pb.colors.bg,
        bottomBar = {
            if (route != Routes.SPEAKER) {
                BottomBar(selectedRoute = route, moreOpen = moreOpen, onTab = { nav.navigateTab(it) }, onMore = { moreOpen = true })
            }
        },
    ) { padding ->
        NavHost(nav, startDestination = Routes.HOME, modifier = Modifier.fillMaxSize().padding(padding)) {
            composable(Routes.HOME) {
                HomeScreen(ui, error, onPrimary, onOpenTool, Modifier.windowInsetsPadding(WindowInsets.statusBars))
            }
            composable(Routes.TOOLS) {
                ToolsScreen(ui, error, onOpenTool, Modifier.windowInsetsPadding(WindowInsets.statusBars))
            }
            composable(Routes.DEVICES) {
                DevicesScreen(
                    ui, error, host, port, speaker::setHost, speaker::setPort, onPrimary,
                    Modifier.windowInsetsPadding(WindowInsets.statusBars),
                )
            }
            composable(Routes.SPEAKER) {
                SpeakerDetailScreen(
                    ui, stats, error, volume, speaker::setVolume, onPrimary, onBack = { nav.popBackStack() },
                    Modifier.windowInsetsPadding(WindowInsets.statusBars).windowInsetsPadding(WindowInsets.navigationBars),
                )
            }
        }
    }

    if (moreOpen) {
        var language by remember { mutableStateOf(LanguageController.current()) }
        MoreSheet(
            host = host, themeMode = themeMode, language = language,
            onTheme = appearance::setThemeMode,
            onLanguage = { l: AppLanguage -> language = l; LanguageController.set(l) },
            onOpenDevices = { moreOpen = false; nav.navigateTab(Routes.DEVICES) },
            onOpenTools = { moreOpen = false; nav.navigateTab(Routes.TOOLS) },
            onDismiss = { moreOpen = false },
        )
    }
}

/** Cambia de pestaña sin apilar pantallas repetidas y recordando el estado de cada una. */
private fun NavHostController.navigateTab(route: String) {
    navigate(route) {
        popUpTo(graph.findStartDestination().id) { saveState = true }
        launchSingleTop = true
        restoreState = true
    }
}

@Composable
private fun BottomBar(selectedRoute: String, moreOpen: Boolean, onTab: (String) -> Unit, onMore: () -> Unit) {
    val c = Pb.colors
    Column(Modifier.fillMaxWidth().background(c.bg)) {
        Box(Modifier.fillMaxWidth().height(1.dp).background(c.border))
        Row(Modifier.fillMaxWidth().windowInsetsPadding(WindowInsets.navigationBars).padding(horizontal = 6.dp)) {
            navItems.forEach { item ->
                val selected = if (item.route == null) moreOpen else item.route == selectedRoute
                Column(
                    Modifier
                        .weight(1f)
                        .heightIn(min = 64.dp)
                        .selectable(selected = selected, role = Role.Tab, onClick = { if (item.route == null) onMore() else onTab(item.route) }),
                    horizontalAlignment = Alignment.CenterHorizontally,
                ) {
                    Box(Modifier.fillMaxWidth().height(3.dp).background(if (selected) Accent else Color.Transparent))
                    Column(
                        Modifier.padding(vertical = 9.dp),
                        horizontalAlignment = Alignment.CenterHorizontally,
                        verticalArrangement = Arrangement.spacedBy(4.dp),
                    ) {
                        PathIcon(item.icon, if (selected) c.text else c.sub, size = 26.dp)
                        FitText(stringResource(item.label), if (selected) c.text else c.sub, MaterialTheme.typography.labelSmall)
                    }
                }
            }
        }
    }
}
