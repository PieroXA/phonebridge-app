package com.phonebridge.domain

import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Test

class RttWindowTest {
    @Test fun emptyWindowHasNoStatistics() {
        val w = RttWindow()
        assertNull(w.median())
        assertNull(w.p95())
    }

    @Test fun medianAndP95UseNearestRank() {
        val w = RttWindow(capacity = 100)
        for (v in 1..100) w.add(v)
        assertEquals(50, w.median())
        assertEquals(95, w.p95())
    }

    @Test fun p95CatchesOutliersThatTheMedianHides() {
        val w = RttWindow()
        repeat(90) { w.add(10) }
        repeat(10) { w.add(200) }
        assertEquals(10, w.median())
        assertEquals(200, w.p95())
    }

    @Test fun onlyTheLastCapacitySamplesCount() {
        val w = RttWindow(capacity = 4)
        listOf(1000, 1000, 5, 6, 7, 8).forEach(w::add)
        assertEquals(4, w.count)
        assertEquals(6, w.median()) // 5,6,7,8 → rango 2 = 6; las medidas viejas se olvidaron
    }
}
