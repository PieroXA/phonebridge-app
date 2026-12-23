package com.phonebridge.presentation

import androidx.annotation.StringRes
import com.phonebridge.R
import com.phonebridge.domain.ConnectionState
import com.phonebridge.domain.LinkIssue
import com.phonebridge.domain.ReceiverStats

enum class PillKind { OFF, OK, ERR }

/** Lo que la interfaz muestra de la bocina, ya traducido a recursos de texto. Sin lógica de red. */
data class SpeakerUi(
    val pill: PillKind,
    @StringRes val pillText: Int,
    @StringRes val statusText: Int,
    @StringRes val buttonText: Int,
    /** Hay una conexión en curso (conectando, sonando o reconectando): el botón principal la detiene. */
    val active: Boolean,
)

@StringRes
fun issueText(issue: LinkIssue): Int = when (issue) {
    LinkIssue.CONNECT_FAILED -> R.string.issue_connect_failed
    LinkIssue.NO_DATA -> R.string.issue_no_data
    LinkIssue.PEER_CLOSED -> R.string.issue_peer_closed
    LinkIssue.PROTOCOL -> R.string.issue_protocol
    LinkIssue.OTHER -> R.string.issue_other
    LinkIssue.NONE -> R.string.speaker_idle
}

fun ReceiverStats.toUi(): SpeakerUi = when (state) {
    ConnectionState.IDLE -> SpeakerUi(PillKind.OFF, R.string.status_idle, R.string.speaker_idle, R.string.action_connect, active = false)
    ConnectionState.CONNECTING -> SpeakerUi(
        PillKind.OFF, R.string.status_connecting,
        if (issue == LinkIssue.NONE) R.string.speaker_connecting else issueText(issue),
        R.string.action_cancel, active = true,
    )
    ConnectionState.PLAYING -> SpeakerUi(PillKind.OK, R.string.status_playing, R.string.status_playing, R.string.action_stop, active = true)
    ConnectionState.RECONNECTING -> SpeakerUi(
        PillKind.ERR, R.string.status_reconnecting,
        if (issue == LinkIssue.NONE) R.string.speaker_reconnecting else issueText(issue),
        R.string.action_cancel, active = true,
    )
}
