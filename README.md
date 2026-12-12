# Cloning Center (RimWorld 1.7)

A 5x5 building that turns DNA samples into clones automatically, using the growth vats placed next to it. No other cloning mod is needed.

## How it works
1. Take a DNA sample from a colonist (a quick surgery, any medicine works).
2. Put the sample into the Cloning Center, then choose a clone type and the number of clones.
3. The center loads embryos into idle growth vats next to it. Newborn clones go back into a vat to grow up.

You can also right-click an empty growth vat with a colonist to start a clone from a sample there.

## Features
- Order queue: view, add, reorder and remove orders, and see what every vat is doing
- 12 clone types: trooper, ARC trooper, commando, medic, engineer, technician, sniper, scout, shock trooper, pilot, officer, lieutenant (plain XML in `1.7/Defs/CloneVariants.xml`)
- Faster growth in adjacent vats, plus accelerator modules, upgrades and a go-juice boost
- Nutrition tank that feeds the adjacent vats from your stockpiles
- Four looks: clean white, Republic military, organic biotech, dark high-tech
- Mod options: trait inheritance, automatic gear, growth-moment choices, starting rank

## Requirements
RimWorld 1.7, Biotech and Harmony.

Optional: Rocket's Ranks (starting ranks), Growth Accelerator by Kathanon (also speeds up embryos).

Safe to add to an existing save. Removing it from a running save is not supported.

## Install
Copy this folder into `RimWorld/Mods`, or subscribe on the [Steam Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=3854584295).

## Building from source
`cd Source && dotnet build -c Release` (see `KaminoCloning.csproj` for the game assemblies it expects). Output goes to `1.7/Assemblies`.

Author: Rubek
