# OC Swapper

switch your whole character look to another OC in one click. your mods, outfit, body and moodles change together, then
your character redraws.

![icon](Data/icon.png)

## how to get it

it's built from source. you need the .NET 10 SDK and XIVLauncher with Dalamud.

1. `cd OCSwapper` then `dotnet build -c Release`
2. in game, type `/xlsettings`, open **experimental**, and add `OCSwapper/bin/Release/OCSwapper.dll` under **dev plugin locations**
3. type `/xlplugins`, open **dev tools** and turn **OCSwapper** on

## how to use

1. type `/ocs` to open the editor
2. make an OC and pick what it should use. leave anything on "(don't change)" to keep it as it is
3. open your Character window and pick the OC from the dropdown

other ways to switch:

- `/ocs <name>` in chat or in a macro
- `/ocs gui` moves the dropdown into its own small panel next to the Character window

## what it works with

use whichever of these you have:

| plugin | what changes |
|---|---|
| Penumbra | your mod collection |
| Glamourer | your automation set (outfit) |
| Customize+ | your body profile |
| Moodles | a moodle or preset |

the little letters next to the dropdown show what's connected. green is connected, red isn't.

## if a Glamourer update breaks it

Glamourer doesn't offer a normal way for other plugins to switch automation sets, so OC Swapper reaches into it
directly (`AutoDesignManager.SetState`). a Glamourer update can break that, and the plugin will tell you when it does.
last checked with Glamourer 1.7.1.3. the other three use their normal plugin connections.

## credits and licence

- game-style windows: [KamiToolKit](https://github.com/MidoriKami/KamiToolKit) (AGPL-3.0)
- finding other plugins follows ECommons' `DalamudReflector` (MIT)

AGPL-3.0-or-later.
