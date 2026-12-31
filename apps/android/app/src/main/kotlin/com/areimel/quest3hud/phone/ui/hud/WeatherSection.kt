package com.areimel.quest3hud.phone.ui.hud

import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.text.KeyboardActions
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.material3.Button
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.text.input.ImeAction
import androidx.compose.ui.unit.dp
import com.areimel.quest3hud.link.contract.Contract
import com.areimel.quest3hud.link.docs.Text as DocText
import com.areimel.quest3hud.phone.R
import com.areimel.quest3hud.phone.ui.ChoiceRow
import com.areimel.quest3hud.phone.ui.Hint
import com.areimel.quest3hud.phone.ui.SectionTitle

/** The search runs only on a button press, so nothing is sent while typing. */
@Composable
fun WeatherSection(model: HudModel, search: PlaceSearchState, holder: HudHolder) {
    var query by rememberSaveable { mutableStateOf("") }
    val canSearch = query.isNotBlank() && !search.searching

    SectionTitle(stringResource(R.string.hud_weather))
    Text(stringResource(R.string.hud_unit))
    ChoiceRow(Contract.temperatureUnits, model.unit, { it }) { holder.setUnit(it) }

    val place = model.placeName
    if (place == null) {
        Text(stringResource(R.string.hud_no_place))
    } else {
        Text(stringResource(R.string.hud_place, place))
        TextButton(onClick = { holder.clearPlace() }) { Text(stringResource(R.string.hud_place_clear)) }
    }
    OutlinedTextField(
        value = query,
        onValueChange = { query = DocText.truncate(it, Contract.PLACE_NAME_MAX_LENGTH) },
        label = { Text(stringResource(R.string.hud_place_field)) },
        singleLine = true,
        keyboardOptions = KeyboardOptions(imeAction = ImeAction.Search),
        keyboardActions = KeyboardActions(onSearch = { if (canSearch) holder.searchPlaces(query) }),
        modifier = Modifier.fillMaxWidth(),
    )
    Button(onClick = { holder.searchPlaces(query) }, enabled = canSearch) { Text(stringResource(R.string.hud_search)) }
    if (search.searching) Hint(stringResource(R.string.hud_searching))
    search.resultsFor(query)?.let { results ->
        if (results.isEmpty()) Hint(stringResource(R.string.hud_no_results))
        for (result in results) {
            Box(
                Modifier.fillMaxWidth().heightIn(min = 48.dp).clickable(role = Role.Button) { holder.choose(result) },
                contentAlignment = Alignment.CenterStart,
            ) { Text(result.placeName) }
        }
    }
    Hint(stringResource(R.string.hud_location_note))
}
