package com.phonebridge.presentation

import com.phonebridge.R
import com.phonebridge.application.AudioReceiver
import com.phonebridge.application.ReceiverConfig
import com.phonebridge.application.SettingsStore
import com.phonebridge.domain.ConnectionState
import com.phonebridge.domain.LinkIssue
import com.phonebridge.domain.ReceiverStats
import com.phonebridge.domain.ThemeMode
import com.phonebridge.FakeConnector
import com.phonebridge.FakeSink
import com.phonebridge.presentation.shell.ToolCatalog
import com.phonebridge.presentation.shell.ToolCategory
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

class FakeSettings(
    override var host: String = "", override var port: String = "48123",
    override var volume: Float = 1f, override var themeMode: ThemeMode = ThemeMode.SYSTEM,
) : SettingsStore

class PresentationTest {
    // --- Idiomas
    @Test fun languageIsMatchedByItsPrimaryTagAndFallsBackToSpanish() {
        assertEquals(AppLanguage.PT, AppLanguage.fromTag("pt-BR"))
        assertEquals(AppLanguage.DE, AppLanguage.fromTag("de_AT"))
        assertEquals(AppLanguage.EN, AppLanguage.fromTag("EN"))
        assertEquals(AppLanguage.EN, AppLanguage.fromTag("ja"))
        assertEquals(AppLanguage.EN, AppLanguage.fromTag(null))
    }

    // --- Estado → interfaz
    @Test fun idleOffersToConnectAndIsNotActive() {
        val ui = ReceiverStats().toUi()
        assertEquals(PillKind.OFF, ui.pill)
        assertEquals(R.string.action_connect, ui.buttonText)
        assertFalse(ui.active)
    }

    @Test fun playingIsOkAndTheButtonStops() {
        val ui = ReceiverStats(ConnectionState.PLAYING).toUi()
        assertEquals(PillKind.OK, ui.pill)
        assertEquals(R.string.action_stop, ui.buttonText)
        assertTrue(ui.active)
    }

    @Test fun everyLinkIssueExplainsItselfWithItsOwnTextWhileReconnecting() {
        val texts = LinkIssue.entries.filter { it != LinkIssue.NONE }.map {
            ReceiverStats(ConnectionState.RECONNECTING, issue = it).toUi().also { ui ->
                assertEquals(PillKind.ERR, ui.pill)
                assertTrue(ui.active)
            }.statusText
        }
        assertEquals("Cada problema tiene un texto distinto", texts.size, texts.toSet().size)
        assertEquals(R.string.speaker_reconnecting, ReceiverStats(ConnectionState.RECONNECTING).toUi().statusText)
    }

    // --- Herramientas (shell extensible)
    @Test fun onlyTheSpeakerIsAvailableAndTheOthersAreComingSoon() {
        val available = ToolCatalog.all.filter { it.available }.map { it.id }
        assertEquals(listOf(ToolCatalog.SPEAKER_ID), available)
        assertTrue(ToolCatalog.all.size >= 7)
        assertEquals(ToolCatalog.all.size, ToolCatalog.all.map { it.id }.toSet().size)
    }

    @Test fun filteringByCategoryOnlyReturnsThatCategory() {
        for (cat in ToolCategory.entries) {
            val tools = ToolCatalog.filtered(cat)
            assertTrue(tools.isNotEmpty())
            assertTrue(tools.all { it.category == cat })
        }
        assertEquals(ToolCatalog.all, ToolCatalog.filtered(null))
    }

    // --- ViewModels
    private fun speakerVm(settings: SettingsStore, connector: FakeConnector): SpeakerViewModel =
        SpeakerViewModel(
            AudioReceiver(connector, { f, v -> FakeSink(f, v) }, ReceiverConfig(backoffStartMs = 20, backoffMaxMs = 20)),
            settings,
        )

    @Test fun connectWithAnInvalidAddressReportsTheErrorAndDoesNotConnect() {
        val connector = FakeConnector()
        val vm = speakerVm(FakeSettings(), connector)
        for ((h, p) in listOf("" to "48123", "192.168.1.5" to "abc", "192.168.1.5" to "0", "192.168.1.5" to "70000")) {
            vm.setHost(h); vm.setPort(p)
            assertEquals("$h:$p", ConnectError.INVALID_ADDRESS, vm.connect())
        }
        assertEquals(0, connector.connections.size)
        assertEquals(ConnectionState.IDLE, vm.stats.value.state)
    }

    @Test fun connectWithAValidAddressSavesItAndStarts() {
        val settings = FakeSettings()
        val connector = FakeConnector()
        val vm = speakerVm(settings, connector)
        vm.setHost(" 192.168.1.5 "); vm.setPort("48123")
        assertNull(vm.connect())
        assertEquals("192.168.1.5", settings.host)
        assertEquals("48123", settings.port)
        assertEquals(ConnectionState.CONNECTING, vm.stats.value.state)
        vm.disconnect()
        assertEquals(ConnectionState.IDLE, vm.stats.value.state)
    }

    // --- Conexión automática por USB (INI-05)
    @Test fun autoConnectOnlyAcceptsLoopbackHosts() {
        assertEquals(AutoConnectTarget("127.0.0.1", 48123), AutoConnect.parse(true, "127.0.0.1", 48123))
        assertEquals(AutoConnectTarget("localhost", 1), AutoConnect.parse(true, " LocalHost ", 1))
        for (host in listOf("192.168.1.5", "10.0.0.2", "evil.example.com", "127.0.0.1.evil.com", "0.0.0.0", "", null)) {
            assertNull("$host debe ignorarse", AutoConnect.parse(true, host, 48123))
        }
    }

    @Test fun autoConnectIgnoresMissingFlagAndBadPorts() {
        assertNull(AutoConnect.parse(false, "127.0.0.1", 48123))
        for (port in listOf(0, -1, 65536)) assertNull(AutoConnect.parse(true, "127.0.0.1", port))
    }

    @Test fun autoConnectStartsTheReceiverWithoutTouchingTheSavedWifiAddress() {
        val settings = FakeSettings(host = "192.168.1.5", port = "48123")
        val connector = FakeConnector()
        val vm = speakerVm(settings, connector)

        assertTrue(vm.autoConnect(true, "127.0.0.1", 48123))

        assertEquals(ConnectionState.CONNECTING, vm.stats.value.state)
        assertEquals("192.168.1.5", settings.host)            // la IP de Wi-Fi guardada no se pisa
        assertEquals("192.168.1.5", vm.host.value)
        vm.disconnect()
    }

    @Test fun autoConnectWithAForeignHostDoesNothing() {
        val connector = FakeConnector()
        val vm = speakerVm(FakeSettings(), connector)

        assertFalse(vm.autoConnect(true, "192.168.1.99", 48123))

        assertEquals(ConnectionState.IDLE, vm.stats.value.state)
        assertEquals(0, connector.connections.size)
    }

    @Test fun autoConnectDoesNotInterruptAConnectionAlreadyRunning() {
        val connector = FakeConnector()
        val vm = speakerVm(FakeSettings(), connector)
        vm.setHost("192.168.1.5"); vm.setPort("48123")
        assertNull(vm.connect())

        assertFalse(vm.autoConnect(true, "127.0.0.1", 48123))
        vm.disconnect()
    }

    @Test fun appearanceModeIsSavedAndRestored() {
        val settings = FakeSettings(themeMode = ThemeMode.DARK)
        val vm = AppearanceViewModel(settings)
        assertEquals(ThemeMode.DARK, vm.themeMode.value)
        vm.setThemeMode(ThemeMode.LIGHT)
        assertEquals(ThemeMode.LIGHT, vm.themeMode.value)
        assertEquals(ThemeMode.LIGHT, settings.themeMode)
        assertEquals(ThemeMode.LIGHT, AppearanceViewModel(settings).themeMode.value)
    }
}
