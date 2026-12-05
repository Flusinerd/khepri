# Khepri

A BepInEx 5 plugin for the Steam game *How They Built the Pyramids*: station bots that take over the repetitive part of each job, and a guide in the browser that works out how to finish your pyramid for the best prestige score and tells you what to do next. It works as host and as co-op client.

- **[Khepri/](Khepri/)** is the plugin. Its [README](Khepri/README.md) covers the features, the guide, installing and settings.
- **[tools/](tools/)** holds offline tools for working on the guide without the game running. See its [README](tools/README.md).

## Build

With the game closed and BepInEx 5 (x64) in the game folder:

```powershell
cd Khepri
dotnet build -c Release -p:Deploy=true
```

If the game is not in the default Steam folder, add `-p:GameDir="X:\path\to\How They Built the Pyramids"`.

The repository contains no game files. The plugin and the harness reference the game's assemblies from your own installation.
