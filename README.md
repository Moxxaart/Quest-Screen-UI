# Quest Screen UI

Quest Screen UI adds a compact **Character → Tasks** screen with trader tabs, location and status filters, and quest actions in the expanded card.

![Quest Screen UI on SPT 5.0.0](Screenshots/Full.PNG)

**Trader contact and new quests**

![Trader contact button and quests marked New](Screenshots/Full2_contact.PNG)

## Installation

1. Download `QuestScreenUI-1.1.0-SPT-5.0.0.zip` from [Releases](https://github.com/Moxxaart/Quest-Screen-UI/releases).
2. Close the game and SPT Server. Extract the ZIP into your **SPT 5.0.0** folder and merge the `BepInEx` directory.
3. Start SPT and open **Character → Tasks**.

This release installs on the client. For SPT 4.1.6, use [version 0.1.19](https://github.com/Moxxaart/Quest-Screen-UI/releases/tag/v0.1.19).

## Using the quest screen

- Choose **All** or click a trader portrait to filter the list. The contact button on a portrait opens the trader's conversation when available.
- Use the game's search alongside the trader, location, and status filters. The location filter matches each map listed for a quest. Hover over the location cell for the full list when a quest spans multiple maps. [Location tooltip](Screenshots/LocationHint.PNG)
- Expand a quest to **Accept**, **Hand over**, or **Complete** it when the game allows the action. A marker in the row indicates when items can be handed over. [Marker](Screenshots/ItemTransfer.PNG) · [Before handover](Screenshots/ItemTransferBefore.PNG) · [After handover](Screenshots/ItemTransferAfter.PNG)
- Hover over the diamond for Collector requirements or the quest marker to see which quests it unlocks. The unlock tooltip includes trader portraits and shows progress where a group of quests is required. [Collector marker](Screenshots/CollectorQuestsMark.PNG) · [Quest unlocks](Screenshots/UnlockQuestMark.PNG)
- **Hide locked** hides locked and timed quests. **Hide completed** hides quests you have turned in. Both filters are saved between sessions.

### Quest keys

Hover over a key icon to see required keys and keycards, alternatives, and routes that skip a locked door. Red means part of the required set is missing. Yellow means you own the full set, with at least one required key in your stash. Green means you are carrying the full set. Optional keys are listed in the tooltip.

**Required quest keys**

![Tooltip with both keys needed for Your Car Needs a Service](Screenshots/Key1.PNG)

**Alternative keys for one door**

![Tooltip with two alternative keys for I Need More Power](Screenshots/Key2.PNG)

## Settings and translations

Open the BepInEx Configuration Manager and find **Quest Screen UI**. You can toggle the compact screen and each quest marker. **Show offers from Lightkeeper and the BTR Driver** is off by default. Enable it and reopen Tasks to preview their available quests. Accept and turn them in during an in-person meeting. **Refresh quest links** rebuilds the links from the local database and the quest templates received from the current server. [Settings](Screenshots/Settings.png)

English and Russian translations are loaded from JSON in `BepInEx/plugins/QuestScreenUI/locales/`. To add a language, copy `en.json`, rename it to the language code (for example, `de.json`), and translate the values. A regional file such as `pt-br.json` can override individual strings. Missing values fall back to English. Restart the client after editing the files.

### Custom quest locations

The mod reads map requirements from the game's quest data. To correct or add a quest's map list, edit `BepInEx/plugins/QuestScreenUI/quest-locations.json` and restart the client. Use the quest template ID as the key and a list of map IDs as the value. Each entry supplies the full list for that quest.

```json
{
  "67a09673972c11a3f507731d": ["Sandbox", "TarkovStreets"]
}
```

### Custom quest keys

Edit `BepInEx/plugins/QuestScreenUI/quest-keys.json` and restart the client. Each quest template ID maps to a list of requirement groups. Use one `required` group per required key, or one `alternative` group with multiple item template IDs when any of those keys works. For route instructions, use a `note` key and add its text to the locale JSON files.

## Compatibility

- Quest Screen Optimization can be used alongside Quest Screen UI. It handles quest row loading and reuse.
- The location tooltip and map filter are built into Quest Screen UI.
- Tested in solo play with Fika 3.0.0 installed.

## Build and credits

See the [build instructions](docs/Build.md). Created by Moxxaart and released under the [MIT License](LICENSE.md). I used generative AI to assist with the code and documentation.
