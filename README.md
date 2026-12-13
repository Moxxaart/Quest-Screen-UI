# Quest Screen UI

Quest Screen UI turns the **Character → Tasks** screen into a compact list with scrollable trader tabs. You can browse the whole list of quests from all traders or view only the quests from a specific trader. You can search by name, description, requirements, and objectives, and filter by location and status.

And there's more...

From an expanded quest, you can accept the quest, hand over items, or turn it in if that action is available at the trader. That saves you the extra clicks of looking up a quest on the Character tab, going to the trader, and opening their Tasks tab before you can accept it, turn it in, or hand over items. You can now do it all in one place, right where it's most convenient.

The mod also adds markers to quest rows. One tooltip shows whether the quest is required for Collector. A separate marker shows which quests completing it unlocks.

![Quest screen overview](Screenshots/Full.PNG)

## Installation

1. Download `QuestScreenUI-0.1.19-SPT-4.1.6.zip` from the repository's **Releases** tab.
2. Close the client and SPT Server. Extract the ZIP into your **SPT 4.1.6** folder, merging `BepInEx` and `SPT_Runtime`.
3. Start SPT Server and the game, then open **Character → Tasks** from the main menu.

For solo play, extract the full archive into your SPT folder. For co-op, each player installs `BepInEx`, and the owner of the shared server also installs `SPT_Runtime` on the server. The server component is only needed for the full list of quest links.

The bundle includes a BepInEx interface plugin and an optional SPT server mod for the full quest graph. Without the server component, the interface uses the quests available to the client.

## Use

- Select a trader's PNG portrait or the **All** tab. Current and operational tasks have separate lists.
- By default, search looks at quest names. Use the gear button to include descriptions or objectives and requirements. **×** clears the search and resets these options. They also reset when you reopen Tasks. Search works with the **Location** and **Status** filters. Click a column header to sort the list.
- Hover over the new note icon in a quest row to see a list of linked quests with their traders' portraits. The diamond marks quests required for Collector. With the server component installed, the markers also include future and modded quests from the server's quest database.
- **Hide locked** hides locked quests. **Hide completed** hides quests you've already turned in. Quests that are ready to turn in are available through the **Status** filter. Both checkboxes are saved between launches.
- Expand a quest to use **Accept**, **Hand over**, or **Complete**. **Hand over** appears when the game finds eligible items. The game handles item selection and removal, Found in Raid requirements, and partial handovers. This works the same way as the corresponding buttons in each trader's Tasks menu.
- The standard **Quest Items** and **Notes** tabs are available on the right.

[Quest list for a selected trader](Screenshots/TraderTabFilter.PNG) · [Expanded quest with the Hand over button](Screenshots/HandOver.PNG) · [Linked quest marker](Screenshots/UnlockQuestMark.PNG) · [Collector marker](Screenshots/CollectorQuestsMark.PNG)

## Settings and language

Press **F12** and find **Quest Screen UI**. In BetterBepInEx, **Show descriptions under settings** controls whether explanations appear beneath the setting name or on hover. While the game is closed, you can edit the settings in `BepInEx/config/com.moxxaart.questscreenui.cfg`. [Screenshot of the F12 menu](Screenshots/Settings.png)

| Setting | Default | Effect |
| --- | --- | --- |
| `General → Enabled` | On | Enables the compact interface the next time you open Tasks. |
| `General → ShowInPersonQuestOffers` | Off | Shows new quests from Lightkeeper and the BTR Driver after you reopen the screen. Their cards are read-only. |
| `Filters → HideLocked` | Off | Saves the state of the **Hide locked** checkbox. |
| `Filters → HideCompleted` | Off | Saves the state of the **Hide completed** checkbox. |
| `Quest markers → ShowUnlockMarkers` | On | Shows which quests depend on the selected quest. |
| `Quest markers → ShowCollectorMarkers` | On | Marks quests required for Collector. |

Quest links load the first time you open Tasks. If you've changed your server-side quest mods and restarted the server, click **Refresh quest links** in the **Quest markers** section.

The English and Russian translations follow the game's language. To add a language, copy `en.json` from `BepInEx/plugins/QuestScreenUI/locales/`, name it using that language's code, such as `de.json`, and translate the values. A regional file such as `pt-br.json` can override individual strings. Missing strings fall back to English. Restart the client after editing the files.

## Compatibility

- Supports the **VisitAPI 1.3.7** STORY layout. The filters stay beneath the tab bar, and Active Tasks and Operational Tasks switch correctly.
- Supports **Task List Locations**. Hover over a truncated location label to see the full list. The Location filter matches any map listed for the quest.
- Fully compatible with my **Quest Screen Optimization** mod, which I recommend. Quest Screen UI handles the interface and filters, while Quest Screen Optimization loads quest rows as you scroll.
- If you have Hj's Task Search installed, turn off **F12 → TaskSearch → 1. General → Enabled** and reopen **Character → Tasks**. You can leave **Enable in Trader View** on to keep search at traders. [Hj's Task Search](https://github.com/hjal-dev/Task-Search)
- The compact interface works in **Character → Tasks** outside raids. The standard quest screens at traders are available as usual.

I tested the mod in solo play with Fika 2.4.6 installed. I haven't tested it with another player yet.

## Build and credits

The instructions list the required game assemblies and the release archive layout. [Build instructions](docs/Build.md)

Created by Moxxaart. The mod is released under the MIT License. I used generative AI to help with the code and documentation. [License](LICENSE.md)

Feel free to build on this mod or reuse parts of it under the MIT License. You don’t need to ask me first. Please keep the applicable copyright and license notices. If you publish what you make, I’d appreciate a credit and a link back to this repository.
