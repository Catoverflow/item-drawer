# Item Drawer

A mod for Probably Stolen, inspired by Minecraft's Storage Drawers: a drawer holds any amount of one item in the space of one, cutting down late-game save lag. What it does, how to use it and the changelog for players are on its [Steam Workshop page](https://steamcommunity.com/sharedfiles/filedetails/?id=3849397295); every change is in [CHANGELOG.md](CHANGELOG.md).

物品抽屉：《Probably Stolen》的模组，灵感来自 MC 的抽屉模组。功能介绍、用法和更新说明见[创意工坊页面](https://steamcommunity.com/sharedfiles/filedetails/?id=3849397295)。

Install by subscribing there, or build it (below) and copy the `ItemDrawer` folder into the game's `Mods` folder. Unload your drawers before removing the mod: without it, a save's drawers lose what is in them.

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

### The tag on a full drawer

With a stack limit set, a drawer that has reached it carries the tag `ITEM_DRAWER_FULL_DRAWER` on the drawer item itself. A hopper whose filter reads tags ([Hopper Tag Filter](https://steamcommunity.com/sharedfiles/filedetails/?id=3843352210)) can list it to send on full drawers and leave the others to fill.

The API is still being tested: feedback is welcome, and it may change. After a change the old key or signature keeps working for two weeks, with a deprecation warning in the log, before it is removed. Any other storage mod can offer the same delegates under its own id.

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
