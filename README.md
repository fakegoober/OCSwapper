# OC Swapper

switch your whole character look to another OC in one click.

![icon](Data/icon.png)

## what it does

- changes your mods (Penumbra), outfit (Glamourer), body (Customize+) and moodles (Moodles) together
- works with whichever of those you have
- adds a dropdown with your OCs to the Character window
- can pick a preset per OC for your Penumbra mods

## install

1. type `/xlsettings` in game, open **Experimental** and add this link under **Custom Plugin Repositories**:

```
https://raw.githubusercontent.com/fakegoober/dalamud-plugins/main/repo.json
```

2. click **+**, then save
3. type `/xlplugins`, search for **OC Swapper** and install it

you need at least one of the four plugins above.

## use

1. type `/ocs`, make an OC and pick what it should use. "(don't change)" keeps something as it is
2. pick the OC from the dropdown in your Character window, or type `/ocs <name>`, also in a macro

`/ocs gui` moves the dropdown into its own small panel.

## good to know

- the letters next to the dropdown show what's connected. green is connected, red isn't.
- for mod presets, save one with the same name on several mods in Penumbra and pick that name under **Preset**. it's
  temporary, your collection isn't changed.
- a Glamourer update can break switching outfits, the plugin tells you when it does. last checked with 1.7.1.3.

## license

AGPL-3.0-or-later. the game-style windows use [KamiToolKit](https://github.com/MidoriKami/KamiToolKit) (AGPL-3.0), finding
other plugins follows ECommons' `DalamudReflector` (MIT). build with `dotnet build -c Release`.
