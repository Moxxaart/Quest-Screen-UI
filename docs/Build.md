# Build Quest Screen UI

Use the .NET 10 SDK and an SPT 5.0.0 installation with the generated `BepInEx/interop` assemblies. The project references the BepInEx, IL2CPP, Unity, and SPTushonka assemblies from that installation.

```powershell
dotnet build .\QuestScreenUI.csproj -c Release -p:SPTPath=C:/Games/SPT_5.0.0
```

The output is in `bin/Release/net10.0/`. For a release ZIP, put these files under `BepInEx/plugins/QuestScreenUI/`:

- `QuestScreenUI.dll`
- `quest-locations.json`
- `quest-keys.json`
- `locales/en.json` and `locales/ru.json`
- `LICENSE.md` from the repository root

Update both the BepInEx plugin version in `Plugin.cs` and the project version in `QuestScreenUI.csproj`. Close SPT before replacing the installed DLL.
