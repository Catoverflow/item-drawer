# Item Drawer

![Item Drawer](gallery/1-stack.gif)

A mod for Probably Stolen. A drawer holds any number of one item in the space of one. It looks like its item and shows the count.

物品抽屉：一个抽屉只占一个物品的位置，可以存放任意数量的同一种物品，显示为所存物品的样子并标出数量。

**Still in testing.** There is no guarantee that a later version will work with drawers saved by this one. Before you remove the mod, unload every drawer so that none is left in your save.

**测试中。**不保证后续版本兼容当前版本存下的抽屉。移除模组前请卸载所有抽屉，确保存档里不再留有抽屉。

## Use

- **Make**: drop an item on an identical one. Drop more on the drawer to add them, or a drawer on a drawer to merge.
- **Take out**: Alt-drag a drawer for one item, Shift-drag for half, Unload for all. Or open the drawer and drag from its window. A drawer down to its last item turns back into the item.
- **Hoppers**: drop a hopper on a drawer, or a drawer on a hopper, to link them; the same drop again unlinks. A linked drawer stays when it is empty and keeps its kind.
- **Use**: drop a drawer on a machine or container that takes its item, and as many as fit go in.
- **Sell**: a drawer sells as one item for the price of what is in it. In the display case it counts as its contents. Black market trades count it as that many items.

Only identical items share a drawer: everything the game saves for an item has to be equal (what it was bought for aside). Living things, liquid containers and items that hold other items do not go in.

![Hoppers](gallery/2-hoppers.gif)

## Settings

- **Add to drawers automatically** (off): an item that arrives in a container goes into a drawer of its kind there.
- **Make drawers automatically** (off): an item that arrives in a storage bay or the store's main area next to an identical one makes a drawer with it.
- **Send on at once** (on): a linked drawer passes arriving items straight on and keeps only what is not taken.
- **Alt and Shift on the drawer** (on): off, the two keys only work in the drawer's window.

## Removing the mod

Unload your drawers first. Without the mod, a save's drawers lose what is in them.

If a game update moves something the mod cannot work without, drawers freeze instead: they load with their contents and take or give nothing until the mod is updated.

## Install

Subscribe on the [Steam Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=3849397295) (unlisted while it is being tested), or copy the `ItemDrawer` folder into the game's `Mods` folder. Then activate the mod in the game's mod list and restart.

## Build

Needs Mono's C# compiler (`csc` or `mcs`) and the game installed.

```sh
./build.sh            # builds into dist/ItemDrawer
./build.sh install    # and copies it into the game's Mods folder
./check.sh            # puts every patch on the game's assembly, offline; run after a game update
./workshop.py --help  # Steam Workshop upload
```

The source is one file per concern; `src/Mod.cs` starts with a map of them.
