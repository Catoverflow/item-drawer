# Item Drawer

A mod for Probably Stolen, inspired by Minecraft's Storage Drawers: a drawer holds any amount of one item in the space of one, cutting down late-game save lag. What it does, how to use it and the changelog for players are on its [Steam Workshop page](https://steamcommunity.com/sharedfiles/filedetails/?id=3849397295); every change is in [CHANGELOG.md](CHANGELOG.md).

物品抽屉：《Probably Stolen》的模组，灵感来自 MC 的抽屉模组。功能介绍、用法和更新说明见[创意工坊页面](https://steamcommunity.com/sharedfiles/filedetails/?id=3849397295)。

Install by subscribing there, or build it (below) and copy the `ItemDrawer` folder into the game's `Mods` folder. Unload your drawers before removing the mod: without it, a save's drawers lose what is in them.

## For mod authors

> `stored`/`withdraw`/`deposit` APIs are stable, tag declarations APIs are new and feedback is welcome. Any changes in API on the drawer side will have a deprecation warning for > 2 weeks in advance.

A mod that looks for items (to stock a counter, to feed a machine) finds a drawer where it expected the item. A drawer is an item with the id `item_drawer`, and it answers three calls through the game's own channel between mods. No reference to this mod's DLL is needed, and the lookups give `null` when the mod is not running.

```csharp
var stored   = ModHelper.Lookup<Func<GameItem, GameItem>>("item_drawer", "stored");
var withdraw = ModHelper.Lookup<Func<GameItem, int, (GameItem item, bool stays)>>("item_drawer", "withdraw");
var deposit  = ModHelper.Lookup<Func<GameItem, GameItem, bool>>("item_drawer", "deposit");

GameItem inside = stored?.Invoke(item);       // the drawer's inner item, or null
if (inside != null && Wanted(inside))
{
    int have = inside.unitCount;              // how many
    var (some, stays) = withdraw(item, 3);    // up to 3 of them, or null
    if (some != null && GraphUtils.TryAcceptAll(target, some) > 0) deposit(item, some);   // no room: back in
    if (!stays) item = null;                  // the drawer is gone in the next frame
}
```

- `stored(drawer)` gives the drawer's inner item; its `unitCount` is the amount. `null` for anything that is not a drawer and for an empty one. It is the real item: read it, do not move or change it.
- `withdraw(drawer, amount)` takes up to `amount` out and gives them as one ordinary item that lies nowhere yet, with `unitCount` set to what came out. Placing it is your part; `deposit` puts back what you cannot place. The item is `null` if nothing came out (not a drawer, empty, not the player's).
  - `stays` tells whether the drawer is still there in the next frame. An empty drawer disappears, unless it is connected to a hopper. When `stays` is `false`, do not keep the drawer.
- `deposit(drawer, item)` (since 0.9.26) puts all of `item` into the drawer and gives `true`, or changes nothing and gives `false`: not a drawer, another kind of item, not enough room for all of it, or locked. `item` may lie somewhere or nowhere yet. After `true` do not use `item` any more: it may have become part of the drawer's stack.

### Declare tag effects

Two items share a drawer only when they are the same in every tag. If you want a different behavior, declare compatibility rules with the following steps:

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

| Rule | Effect | Tags the mod sets this way itself |
|---|---|---|
| `allow` | Drawers ignore the difference in this tag and accept items that only differ on it. The tag is recorded in a stack and recovered when items are withdrawn. | `PRINTED_MATERIALS_STRING`, `INJECTOR_SERIAL`, `BERRY_VISUAL_VARIANT_INT` |
| `ignore` | Tags are overwritten by the drawer's inner item's value | `PINNED_TAG`, `BOUGHT_PRICE_TAG`, `HEATING_TAG`, `LAST_SCAN_RESULT_TAG`, `WINE_BERRY_QUALITY_BADGES_GRADE_V2` (Wine Berry Quality Badges), `local.wilde_progression..market_asking_price`, `local.wilde_progression..market_price_multiplier` (Wild's Network Expanded) |
| `merge_average` | Drawers store the average of its value and withdrawn items carry the average value | `CONTAINER_TEMP_TAG` |
| `reject` | Items with this tag shall not be accepted by drawer, a ToolTip will be displayed when this rule takes effect | none yet |

- A rule covers every value and every type except `merge_average` only works on numbers and `int` is rounded. The call returns false if a rule cannot be applied.
- The drawer keeps one inner item and a count. For a total, multiply by `unitCount` from `stored` calls. Use `allow` if the tag should be restored as-is.
- When multiple rules apply, an item your own mod adds goes by your rules first. Otherwise the strictest declared rule holds (reject > allow > merge_average > ignore), and a declared rule overrides a built-in one.
- If no tag rule is declared, drawers require exact equivalence to accept items.
- Items in a drawer have no unique id of their own: the drawer keeps one inner item and a count. If your mod remembers items by id, use `reject`.
- Reserved tags: `BOUGHT_PRICE_TAG`, `MOD_ID_TAG`, `ITEM_DRAWER_*`.

### Full drawer tag

Since 0.11.0, with a stack limit set, a full drawer is tagged `ITEM_DRAWER_FULL_DRAWER` on the drawer item itself. A hopper whose filter reads tags ([Hopper Tag Filter](https://steamcommunity.com/sharedfiles/filedetails/?id=3843352210)) can list it to send on full drawers and leave the others to fill.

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
