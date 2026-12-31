package com.areimel.quest3hud.link.actions

/** `placeName` is "Name, Region, Country" without empty parts. */
data class Place(val placeName: String, val latitude: Double, val longitude: Double) {
    override fun toString() = "Place"
}

interface PlaceSearch {
    suspend fun search(query: String): List<Place>
}
