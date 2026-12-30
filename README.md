# Item Drawer

![Item Drawer](gallery/1-stack.gif)

A mod for Probably Stolen, inspired by Minecraft's Storage Drawers. A drawer holds any amount of one item in the space of one (with no limit by default), cutting down late-game save lag. It looks like its item, shows the count and works with hoppers.

物品抽屉：灵感来自 MC 的抽屉模组。一个抽屉只占一个物品的位置，可以存放任意数量的同一种物品（默认无上限），大幅减轻后期存档卡顿。抽屉会显示所存物品的外观并标出数量，同时支持料斗。

Using this mod in the early game may take away the enjoyment of managing space, but it may also bring you the pleasure of automation.

前期使用本模组可能会失去空间管理的乐趣，但可以增加自动化的乐趣。

**Still in beta, feedback is welcome!** Please unload all drawers before removing the mod.

**本模组仍在测试，欢迎反馈！**移除模组前请卸载所有抽屉。

## Use

- **Make**: drag an item onto an identical one. Drag more onto the drawer to add them, or drawers together to merge.
- **Take out**: Alt-drag a drawer for one item, Shift-drag to split it in half. Right-click and choose Unload to take everything out and remove the drawer, unless it is connected to a hopper. Or double-click the drawer and drag from its window. A drawer stays a drawer down to its last item and goes when it is empty.
- **Hoppers**: drag a drawer onto a hopper intake or outlet, or the hopper onto the drawer, to connect them; the same drag again disconnects. A connected drawer is never removed automatically: empty, it stays and keeps its kind. With a stack limit set, a drawer that has reached it carries the tag `ITEM_DRAWER_FULL_DRAWER`: a hopper whose filter reads tags ([Hopper Tag Filter](https://steamcommunity.com/sharedfiles/filedetails/?id=3843352210)) can send on full drawers and leave the others to fill.
- **Use**: drag a drawer onto a machine or container that takes its item, or into its open window, and items go in until it is full. This works with other mods' machines too.
- **Use as the item**: drag a drawer onto something its item can be used on (scrap metal on a toolbox), or pick Equip or Use in its right-click menu and click the target. Each use takes one item from the drawer.
- **Fill**: drag an item onto a drawer of empty containers that take it (berries onto wine bottles, a pitcher onto empty bottles): one container comes out next to the drawer with the item in it, as much of it as fits. A drawer dragged onto it with Alt or Shift puts in one of its items or half of them; a click on it with the item equipped puts in one. Nothing goes into a container while it is in a drawer.
- **Fridge**: a drawer goes in a fridge when the fridge takes its item; liquid in stored containers is cooled, drinks are chilled and ice cream kept frozen, as for items lying loose.
- **Sell**: a drawer sells as one item for the combined value of its contents. In a display case its value counts everything inside. Black market trades count it as that many items.

Only strictly identical items share a drawer: quality, durability, tags and everything else the game saves for an item have to match (what it was bought for aside). 3D prints that differ only in the materials their print used, injectors (Immunivax) that differ only in their serial number, berries that differ only in their picture, and fish meat that differs only in the fish it came from, share a drawer too, and each comes out with its own; counterfeit, expired and recalled injectors still differ from genuine ones. Fractions, such as a product's purity or a bottle's temperature, count as equal within 0.005. Pins aside: the automatic settings leave pinned items alone, and pinned items merged by hand lose the pin. Tags that another mod only derives from what is compared anyway are ignored too (the grade Wine Berry Quality Badges writes on an inspected berry); they are listed in one place, `Identity.ignored`. Living creatures do not go in. Bottles and other items that hold things go in only while they are empty, and only those the game lets into a container (no crates, backpacks or machines). With the experimental setting, a few go in with what is in them (see Settings).

A drawer has no stack limit unless you set one (see Settings): the mod is built first of all for performance. Development is focused on performance and on compatibility with other mods.

![Hoppers](gallery/2-hoppers.gif)

## Settings

- **Add to drawers automatically** (off): an item that arrives in a container goes into a drawer of its kind there.
- **Make drawers automatically** (off): an item that arrives in a storage bay or the store's main area next to an identical one makes a drawer with it. Can be disabled for a specific item by right-clicking its drawer.
- Intake hoppers come after drawers: an item joins a drawer of its kind if there is one; otherwise, in a container with a connected intake hopper that would send it on, it is not made into a drawer and stays loose until the hopper moves it. A drawer of that item made there by hand takes them in, and the hopper then no longer sends them on.
- **Split drawers by dragging** (on): hold a key and drag a drawer to take out one item or half. **Key: take one** (Alt) and **Key: take half** (Shift) can be Alt, Shift, Ctrl or one of nine letters. With **Game options**, the first choice, the key gets a line of its own in the game's options, under the key bindings, and can be any key, also one the game uses; both then work. Items in the drawer's window, which a double-click opens, keep the game's own Alt and Shift.
- **Variety customers buy whole drawers** (off): when off, Variety customers only buy drawers holding a single item.
- **Experimental: Stack filled containers** (off): containers go in drawers with what is in them, liquid or items, when the contents are the same: water bottles, pitchers, bottles of chemicals, tablet containers, seed packets, and any other container the game lets into a container itself, other mods' included. Not one that holds another container with something in it. Each one taken out holds the same; one whose contents change while it is in the drawer comes out on its own; what the liquid in a stored bottle does by itself (the game's reactions) is not such a change and counts for every bottle in the drawer. What is inside is not counted by requests and trades.
- **Stack limit** (no limit): 8 to 1024 items, or none. A full drawer takes no more; merging moves what fits and the rest stays in its own drawer. Drawers already over the limit are left as they are.
- **Frame** (Corners): what is drawn around a drawer's item. 3D frame is a glass box seen head-on, Flat frame a thin frame, Corners a mark in each corner, None nothing. Its colours follow the background.
- **Background** (Light): a backdrop behind the item in a colour taken from the item: Light, Dark, Inverted (the opposite hue) or None.
- **Item ghost** (on): copies of the item show behind it. Off, the item is drawn as it is.

All three appearance options can be mixed and matched freely in Settings — for example, `Corners + Light + Ghost` (default), `3D frame + Inverted` for a vivid glass-box look, `Flat frame + Dark` for a subtle dark border, or `None + None + Normal` to show only the item and its count.

![Appearance options](gallery/5-looks.png)

## Known issues

- In very rare cases drawers of identical items are not merged automatically. They can still be merged by hand.

## For mod authors

A mod that looks for items (to stock a counter, to feed a machine) finds a drawer where it expected the item. A drawer is an item with the id `item_drawer`, and it answers three calls through the game's own channel between mods. No reference to this mod's DLL is needed, and the lookups give `null` when the mod is not running.

```csharp
var stored   = ModHelper.Lookup<Func<GameItem, GameItem>>("item_drawer", "stored");
var withdraw = ModHelper.Lookup<Func<GameItem, int, (GameItem item, bool stays)>>("item_drawer", "withdraw");
var deposit  = ModHelper.Lookup<Func<GameItem, GameItem, bool>>("item_drawer", "deposit");

GameItem inside = stored?.Invoke(item);       // what the drawer holds, or null
if (inside != null && Wanted(inside))
{
    int have = inside.unitCount;              // how many
    var (some, stays) = withdraw(item, 3);    // up to 3 of them, or null
    if (some != null && GraphUtils.TryAcceptAll(target, some) > 0) deposit(item, some);   // no room: back in
    if (!stays) item = null;                  // the drawer is gone in the next frame
}
```

- `stored(drawer)` gives the item the drawer holds; its `unitCount` is the amount. `null` for anything that is not a drawer and for an empty one. It is the real item: read it, do not move or change it.
- `withdraw(drawer, amount)` takes up to `amount` out and gives them as one ordinary item that lies nowhere yet, with `unitCount` set to what came out. Placing it is your part; `deposit` puts back what you cannot place. The item is `null` if nothing came out (not a drawer, empty, not the player's).
- `stays` tells whether the drawer is still there in the next frame, if nothing else changes it. An empty drawer disappears, unless it is connected to a hopper; so does the drawer of the last item left by Unload, which takes its place. When `stays` is `false`, do not keep the drawer.
- `deposit(drawer, item)` (since 0.9.26) puts all of `item` into the drawer and gives `true`, or changes nothing and gives `false`: not a drawer, another kind of item, not enough room for all of it, or locked. `item` may lie somewhere or nowhere yet. After `true` do not use `item` any more: it may have become part of the drawer's stack.

### Tags your mod writes on items

Two items share a drawer only when they are the same in every tag. A tag your mod writes on items (who sold it, a cached value, a charge) makes otherwise equal items different, unless you say what the tag means (since 0.11.0):

```csharp
static void Declare()
{
    var tag = ModHelper.Lookup<Func<string, string, string, bool>>("item_drawer", "tag");
    if (tag == null) return;                       // Item Drawer is not there, or not loaded yet
    tag("my_mod_id", "MY_SELLER_TAG", "allow");
    tag("my_mod_id", "MY_CACHE_TAG", "ignore");
}

// When your mod loads:
Declare();                                                               // Item Drawer loaded before you
ModHelper.OnMessage("my_mod_id", "item_drawer:ready", (_, __) => Declare());   // or after you
```

| Rule | In a drawer |
|---|---|
| `allow` | Items may differ in this tag. Each keeps its own value and has it back when it leaves the drawer. For what matters only once the item is out again. |
| `ignore` | The value does not matter and is not kept: an item that leaves has the value of the one the drawer keeps. For values that can be worked out again. |
| `merge_average` | The items share one value: the mean of what each brought. For what your code reads while the item lies in the drawer (a temperature). |
| `merge_lowest`, `merge_highest` | The same, with the lowest or the highest. |
| `reject` | An item with this tag switched on does not go into a drawer, and the player is told your mod's name. For items your mod knows one by one (by their unique id, in a list of its own). |

- A rule covers every value a tag holds (number, text, flag). The `merge_` rules work on its numbers.
- A rule says what one item has: the drawer keeps one real item, whose tags are those of a single item, and a count. For a total, multiply by `unitCount` of what `stored` gives. A mean of whole numbers is rounded; where every unit counts exactly, use `allow`.
- An item your own mod adds goes by your rules first. For other items, where two mods declare different rules for one tag, the stricter holds (`reject`, then `allow`, the `merge_` rules, `ignore`).
- A tag without a rule is a difference, as before. The call returns `false` for a rule name it does not know, and the log says so.
- Items in a drawer have no unique id of their own: the drawer keeps one real item and a count. If your mod remembers items by id, `reject` is the rule.

The API is still being tested: feedback is welcome, and it may change. After a change the old key or signature keeps working for two weeks, with a deprecation warning in the log, before it is removed. Any other storage mod can offer the same delegates under its own id.

## Removing the mod

Unload your drawers first. Without the mod, a save's drawers lose what is in them.

If a game update moves something the mod cannot work without, drawers freeze instead: they load with their contents and take or give nothing until the mod is updated.

## Install

Subscribe on the [Steam Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=3849397295), or copy the `ItemDrawer` folder into the game's `Mods` folder. Then activate the mod in the game's mod list and restart.

## Build

Needs Mono's `csc` (not `mcs`, which stops at C# 7.2) and the game installed.

```sh
./build.sh            # builds into dist/ItemDrawer
./build.sh install    # and copies it into the game's Mods folder
./check.sh            # puts every patch on the game's assembly, offline; run after a game update
./workshop.py --help  # Steam Workshop upload
```

The source is one file per concern; `src/Mod.cs` starts with a map of them.

After a game update `./check.sh` says what no longer fits: a patch that cannot be put on (`FAIL`), a patched method with other parameters, or a game method whose logic the mod follows in its own code (`tools/mirrors.txt`) with other code (`CHANGED`). Read those against the mod, then `./check.sh --update` records the new state.

## License

MIT
