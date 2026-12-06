# Build Quest Screen UI

Use the .NET 10 SDK and a local **SPT 4.1.6** installation. The plugin targets `netstandard2.1` and takes its EFT, Unity, Harmony, and BepInEx references from that installation.

From the repository root in PowerShell, set the path to your SPT folder and build the plugin.

```powershell
$sptInstall = 'D:\Games\SPT'
dotnet build .\QuestScreenUI.csproj -c Release "-p:SPTPath=$sptInstall"
dotnet build .\Server\QuestScreenUI.Server.csproj -c Release "-p:SPTPath=$sptInstall"
```

The client output is `bin/Release/netstandard2.1/QuestScreenUI.dll` and the server output is `Server/bin/Release/net10.0/QuestScreenUI.Server.dll`. The client embeds icons and translation JSON files. The release ZIP also ships editable copies of the translations.

## Package a release

1. Match the versions in both project files, the `BepInPlugin` attribute in `Plugin.cs`, and the archive filename. The server metadata reads its version from the assembly. Use `com.moxxaart.questscreenui` for the client plugin, the server metadata, and the Forge card.
2. Create a ZIP named `QuestScreenUI-<version>-SPT-4.1.6.zip`. Put `BepInEx` and `SPT_Runtime` at the root of the archive.
3. Verify that both DLLs match the Release builds and that the license and both locale files are included. Attach the ZIP to the GitHub release.

```text
BepInEx/
  plugins/
    QuestScreenUI/
      QuestScreenUI.dll
      LICENSE.md
      locales/
        en.json
        ru.json
SPT_Runtime/
  user/
    mods/
      QuestScreenUI/
        QuestScreenUI.Server.dll
        LICENSE.md
```

The repository contains the plugin source, project file, license, documentation, and translations. Release binaries are distributed as ZIP assets. The build resolves all game assemblies from the supplied SPT folder.
