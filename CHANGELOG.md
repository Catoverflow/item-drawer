# Changelog

## 0.11.5

- Sorting a container with many drawers of one item no longer stalls: a drawer that arrives beside drawers of its kind asked each of them to take its contents, the full ones as well, and a full one poured itself into one with room. Full drawers are left out now, on both sides. Among some sixty full drawers that was about a second per sort.
- The log line for a frame with twenty or more arrivals says where the time went.

## 0.11.4

- "Make drawers automatically" also works in the trashcan: what a night's trade leaves there makes drawers, as do identical items arranged or thrown in there.
- New experimental setting "Stack machine outputs" (off): a machine's output is a place for drawers like storage. Two identical products there can be made into a drawer by dropping one on the other, and "Make drawers automatically" works there: a product goes into a drawer of its kind, else is left to a hopper that sends it on, else makes a drawer with a loose one like it. Beside a full drawer of its kind a product gets a drawer of its own at once, so a large harvest stays in its machine. Only in panels the game names as output; not in inputs, module bays, single slots, the chem finisher, or grids a machine works on in place (a wine rack, a fridge).
- A hopper lying beside a drawer that has just become full runs at once if it sends on what arrives: one that lists the full-drawer tag no longer waits for the next arrival or the night.
- Unload on a linked drawer with something in it empties it and leaves the drawer for its links; Unload on an empty linked drawer removes it. Until now the first Unload removed it.
- Products of the deconstructor and the auto butcher land loose before they join a drawer in their output: both look at a product once more after setting it down.
- The mod no longer patches the game's hopper link and unlink functions, which kept Pa's optimizer from using its index of outlets. A link changed by dropping one hopper on another or with a hopper window's Unlink button is noticed at once as before; one changed by another mod within two seconds.

## 0.11.3

- **Fix**: two full compacted blocks (compacted scrap metal, a full screw box, a wire spool and the like) dropped on each other make a drawer again. Since game 1.0.2 a block dropped on a block of its kind adds its units to that one, and the game kept the drop for that use even between two full blocks, where it does nothing. Blocks that are not full are merged by the game as before.
- "Make drawers automatically" works everywhere in the store: both sides of the counter and the display case as well as the main area. Those are the places where the game puts what is new in the store (a harvest, a delivery), and what a full drawer no longer took stayed loose there until the store was full.
- **Fix**: many items that arrive in the store in one go (the harvest of a boosted hydroponics bay whose drawer is full) are made into drawers as they arrive. Until now they all lay loose until the frame was over, so a large harvest filled the store, the game destroyed what found no room, and looking for room for each one in a full store froze the game for seconds.
- A full drawer says so at once when an arriving item looks for a place in its container; until now the game looked for room inside every full drawer of the item's kind, for each item. Faster where many arrive at once next to many full drawers.
- **Fix**: part of a drawer dragged with a split key and dropped on a machine's open input grid did nothing (it was to become a drawer of its own there, which a machine does not take). The items go in loose, as a whole drawer's do.
- Items bought from a seller that Wild's Network Expanded sends for a marketplace request share a drawer with the same items from elsewhere. The asking price and markup that mod notes on them stay on the item after the sale, and kept them apart.
- What an item was bought for no longer keeps items apart and is no longer added up and shared out: every item that leaves a drawer has the price of the drawer's inner item (tag rule `ignore`). Shared out in whole numbers, the items of one drawer left with different prices (0, 1, none), and Artisan Workshop packs made of them were not alike and did not share a drawer.

## 0.11.2

- For maintenance: what part of a drawer does where it is dropped (dragged out with a split key) is decided by the same code as for a whole drawer. It was a list of its own, which new features had to be added to twice and sometimes were not. No change in behaviour is meant.

## 0.11.1

- For mod authors: the tag rules `merge_lowest` and `merge_highest` are removed, a day after they came: their use would be rare. A mod that declares one gets `false` and a line in the log; the other rules are unchanged.

## 0.11.0

- With a stack limit set, a drawer that has reached it carries the tag `ITEM_DRAWER_FULL_DRAWER`, as Artisan Workshop's full packs carry theirs. A hopper whose filter reads tags (Hopper Tag Filter) can list it to send on full drawers only.
- For mod authors: a mod can say what a tag it writes on items means for stacking, with the new key `tag` (see the README): items may differ in it and each keeps its own (`allow`), it does not matter (`ignore`), the items share one value (`merge_average`, `merge_lowest`, `merge_highest`), or an item with it stays out of drawers (`reject`, and the player is told which mod says so). An item goes by its own mod's rules first. The message `item_drawer:ready` tells mods loaded earlier when to declare.
- Items that differ only in the seller and price that Probably Personal notes on everything a customer sells share a drawer, and each has its own back when it leaves.
- Something used on a drawer whose item takes nothing in (a scanner on bottles, a gun part on gun frames) is used on the stored item where it lies. Until now one came out next to the drawer first, and went back in if nothing had changed. So the game's scanners work on a drawer of containers: the chemical scanner's window follows the liquid as it reacts, the water scanner's last reading shows on the drawer's containers, and the test strip's label button labels them. An item the use changes still comes out; what the game makes of it (a gun of its frame) is put next to the drawer.
- **Fix**: an item dragged out of a drawer with a split key and dropped on a machine's single slot in its window (the heating plate's) did not go in. It did on the machine itself.
- **Fix**: an item dragged out of a drawer with a split key was not used on what it was dropped on (a gun part on a gun), as it is when the whole drawer is dropped there.
- The API is still being tested and may change. After a change the old key or signature keeps working for two weeks, with a deprecation warning in the log.
- Containers in a drawer share one temperature, the mean of what each brought. Until now the ones already in the drawer decided, so a cold bottle became hot by being added to a hot one.

## 0.10.1

- **Fix**: Unload on a drawer of one did nothing when there was no free cell around it. The item now takes the drawer's place.

## 0.10.0

- Empty containers go in drawers: empty bottles, wine bottles, and any other item that holds things, as long as it is empty and the game lets it into a container itself (so no crates, backpacks or machines). Drag an item onto such a drawer (berries onto wine bottles, a pitcher onto empty bottles) and one container comes out next to the drawer with the item in it, as much of it as fits; a drawer dragged onto it with Alt or Shift puts in one of its items or half. A click on the drawer with the item equipped puts in one. While a container is in a drawer nothing can be put into it. Two empty bottles dragged onto each other make a drawer, as other items do; a container's temperature is no difference between two of them.
- 加了很变态的功能. Experimental, off by default (the setting "Stack filled containers", in a section of its own): containers go in drawers with what is in them, liquid or items, when the contents are the same: water bottles, pitchers, bottles of chemicals, tablet and test strip containers, seed packets, beer cases, and any other container the game lets into a container itself, other mods' included. Not one that holds another container with something in it. Each one taken out holds the same; one whose contents change while it is in the drawer comes out on its own; what the liquid in a stored bottle does by itself (the game's reactions) is not such a change and counts for every bottle in the drawer. Where this setting would let an item in, the red text over the drawer says so. Two such bottles that are full and hold the same, dropped on each other, make a drawer (a pour would move nothing); partly filled ones are poured as before.
- Where the game has a use of its own for a drop (one bottle onto another: pour), the reason the two do not stack is shown on a line under it. Until now it was shown only where the drop was refused, so over two bottles it was never seen. A bottle that is simply not empty is explained this way only with the experimental setting on. Two partly filled bottles that would be a pair are poured, and the line says so.
- The reason two items do not stack tells a different name from a different look, each with both values (the two names, the two pictures' file names), as it does for tags.
- Long values in that reason that begin alike (another mod's record of what a pack holds) are shown from where they first differ; they were shown whole, the difference somewhere inside.
- The log gets one line when a drawer brought to a machine does nothing there, with what the machine answered.
- No reason is shown over a machine, crate, backpack or hopper dragged onto another of its kind: such a drop is not meant for a drawer. A fridge dragged onto a fridge said that items with slots do not go in drawers.
- A drawer goes in a fridge when the fridge takes its item, and the fridge does to the stored item what it does to one lying loose: liquid in a stored container is cooled second by second, drinks are chilled and ice cream is kept frozen overnight. Every item in the drawer is as cold as that one. So with what stored containers hold (the beers in a drawer of beer cases, experimental): chilled, frozen, ice cold, and warm again after a night outside, the same in every unit.
- What leaves a drawer and finds no room beside it now goes to the container that one lies in, and so on outwards, before the store.
- A container that was filled where it lay in a drawer and is put out joins or makes a drawer like any item that arrives.
- With Visible Item Durability | 物品耐久显示, a drawer of used items (filters, perfumes, compacted materials) shows the greyed picture those items show, as do the copies behind it.
- A drawer stays a drawer down to its last item, and goes when it is empty. Until now a drawer of one turned back into the item, so an equipped drawer used down to its last item was no longer in hand. Unload still leaves the last item in the drawer's place.
- **Fix**: a drawer turned while it is dragged and redrawn before it is dropped showed its copies a cell away from the picture on the mouse.

## 0.9.30

- **Fix**: items that a drawer puts out take part in automatic merging.

## 0.9.29

- Several items joining drawers in the same frame (a batch of products from a machine) redraw their container once instead of once per item.

## 0.9.28

- With Wild's Network Expanded, the cartel handler who collects dream dust from a drawer on the counter is recognised by his id. He was recognised by his name, which no longer matched once the game's language was changed while he was on his way.
- A newly made item (a machine's product, a purchase) joins a drawer of its kind at once again, also when the container has no free cell left for it. Since 0.9.0 such items first had to land in a free cell and were turned away from a full container. That is now so only where taking them in at once gives items for nothing: in the chem finisher (with Pen的便利性优化's batch pressing) and for an item taken out of a packed material.
- Selling a drawer: every item in it now goes through all of the game's checks for a sold item, and through what other mods add to them. Until now three of the five were made per item; the other two concern bottles of water and ammo boxes, which a drawer does not hold.
- A black market trade paid from a drawer while a stack of keycards lies in the trashcan (可叠钥匙卡) is now made by the game's own code, so charges on hacked keycards and anything a later game version adds are handled as in any other trade.
- If a game update makes drawers freeze, the stored stack stays protected: a click, Open, Unload or a pin still does not reach it, and what destroys it uses up one item. Until now a frozen drawer lost these too.
- With Pa的全面性能优化包：模组兼容: the mod now declares to it that its per-frame work already does nothing when idle, so the add-on no longer needs to read the mod's internals for that.
- Another mod's fault in a rule the drawer asks (a grid's stacking rule, a picture overlay) is written to the log once instead of being swallowed.
- For mod authors: the API key `take`, deprecated since 0.9.13, is removed. Use `withdraw`.
- For maintenance: `./check.sh` now also says when a patched game method has other parameters, when a game method whose logic the mod follows has changed (`tools/mirrors.txt`), and whether Pa's add-on still recognises the methods it compares. Source files split by concern; no change in behaviour from that.

## 0.9.27

- A drawer of stolen goods or contraband counts as such for customers who refuse contraband and for mods that ask the game (highlighting, sorting). Inspections and evidence count its items as before.
- The Repackager lowers the heat of stolen goods in a drawer next to it.

## 0.9.26

- For mod authors: a new API key `deposit` puts an item into a drawer and tells whether it went in: all of it, or nothing changes.

## 0.9.25

- **Fix**: with 深空套包 | NestBox, a drawer dropped on an animal cage, or with that mod's "no limits" setting on any machine, went in whole and just lay there. A drawer now refuses such places itself and unloads into them as usual. Storage, backpacks and other containers take drawers as before.

## 0.9.24

- Fish meat that differs only in the fish it came from (a bought eel fillet and one you cut) now shares a drawer, and each piece comes out with its own source. Meat of animals is still told apart: an animal that eats its own kind can fall ill.
- **Fix**: with 更好的水商操作体验 | Better Water Trading, a spent filter in a pitcher was swapped for the whole stack in a drawer, and all of it wore down as one filter. That mod's automatic replacement now passes over filters in drawers.

## 0.9.23

- **Fix**: Instant Promo Refresh 2.5 did not find enough items in a drawer when a trade asks for two or more of an item: it now asks the game in another way, which the mod did not know about.

## 0.9.22

- **New**: the keys for taking one item (Alt) and half (Shift) out of a drawer can be changed in the settings. With **Game options**, the first choice, the key gets a line among the game's own key bindings and can be any key, also one the game uses. Click Apply there to keep it.
- **Fix**: a drawer, or half of one, dropped on a closed container such as a backpack was unpacked into it. It now goes in as a drawer.
- The count of a pinned drawer lies over the pin's texture.
- What the automatic drawers and the key bindings need in the game is only patched while they are on, so optimization mods step back less often.

## 0.9.21

- **New**: an item that can be used on what is in a drawer can be used on the drawer. One comes out and the item is used on it: a gun part on a drawer of gun frames makes a gun next to the drawer. Works by dragging, with the item equipped, and with one drawer on another.
- **Fix**: several drawers selected with the box and dragged onto a machine that takes their items but not drawers did nothing. They are now unpacked into it, as a single drawer is, and dragged onto a drawer of their kind they merge.

## 0.9.20

- **Fix**: what was left of an item after using it with its drawer equipped (a filter with less durability, a block of compacted metal) was passed over by the automatic drawers. It now joins or makes a drawer like any item that arrives.
- **Fix**: with Wild's Network Expanded, the cartel handler did not see the dream dust in a drawer on the counter: that mod reads the counter in its own way. Its weekly quota, supplies and purchases now take dust from a drawer too.

## 0.9.19

- Supports game version 1.0.2 (open beta).

## 0.9.18

- **Fix**: a drawer could not be used on something that takes single items only, such as an Artisan Workshop pack counted by cells (fillerweed, fresh meat): the mod asked whether the whole stack could be used, not the one item that comes out.

## 0.9.17

- Unloading a drawer, or dropping it on a machine that takes its items, is much faster with many items. The mod compared every item coming out with all those already out, the slowest part by far; the search for a free cell now goes on from the last one, and the container is redrawn once at the end instead of after every item. Where the items end up has not changed.

## 0.9.16

- **Fix**: with 可叠钥匙卡 (stackable keycards) on, a drawer took only five keycards, was worth its count squared (five cards at 75 sold for 1875 instead of 375), and let stolen and clean cards stack together. Keycards in a drawer now follow the drawer's own rules: its limit, the sum of their prices, and only identical ones. An inspection that finds them also counts each card once. Loose stacks stay as that mod makes them.
- **Fix**: the black market's poison trade paid for the whole drawer instead of the items it took (two items at 20 from a drawer of ten paid 100 energy credits instead of 40).
- **Fix**: when the loan shark took goods for an unpaid week, a drawer counted with its full price but lost a single item. Its items are now counted and taken one by one, like loose ones.

## 0.9.15

- **Fix**: overnight black market trades took nothing from a drawer in the trashcan, because the game counted the drawer as one item, and the janitor then threw the drawer away. The night now trades a drawer's items one by one, as trades made at once with Instant Promo Refresh already did. A drawer that gave items to a trade stays in the trashcan with the rest; one that did not is thrown away with the trash.

## 0.9.14

- Marketplace requests now count every item in a drawer and take them from it; before, a drawer gave a request only one item. Together with Artisan Workshop's coming support for requests from sealed packs, loose items and drawers are used first and packs make up the rest.

## 0.9.13

- For mod authors: a new API key `withdraw` takes items out of a drawer like `take` and also tells whether the drawer will still be there in the next frame. `take` is deprecated: it still works and writes a warning in the log once a session, and will be removed in a later version.

## 0.9.12

- **Fix**: an item inside a drawer could be opened where it lay when another mod gives it a window (Artisan Workshop's packs). Taking one thing out of such a pack took it out of every pack in the drawer. A click on an item inside a drawer now only examines it, and its Open and Unload are off. Take one out of the drawer to open it.

## 0.9.11

- A drawer of any item can now be picked with **Equip** or **Use** in its right-click menu, not only items the game lets you equip on their own. A click then uses one item on whatever takes it, such as a filter on another mod's integrated filter; a click on anything else does nothing.
- **Fix**: chemical items that differ only in an empty liquid amount now share a drawer. The game writes a zero amount for every liquid it knows onto each chemical item, so after a mod adds a liquid (Artisan Workshop's drug recipes add two), new items carried one more zero than old ones and were refused with "CURRENT_PART_… differs (none / 0)".

## 0.9.10

- **Fix**: targeting a sealed pack at Artisan Workshop's packaging machine could recursively ask whether the machine accepts it until the main thread ran out of stack. Ordinary items no longer enter the drawer-use slot check, and nested queries for the same pair of item objects leave the outer query in charge.

## 0.9.9
- **Fix**: after loading a save, an empty drawer kept for its hopper links took nothing in (a drop on it was refused, and its items lying next to it did not join) when its item is larger than one cell, such as metal ore.
- Berries that differ only in their picture (the game picks one of three at random) now share a drawer, and each comes out with its own. Their quality is still compared, so unripe and dried berries (both quality −1, told apart by the picture in some mods) can share one: the drawer shows the first berry's picture.

## 0.9.8

- Needs game version 1.0.1 or later: 0.46D and the 1.0.0 beta are no longer supported.

## 0.9.7

- 3D prints that differ only in the materials their print used, and injectors (Immunivax) that differ only in their serial number, now always share a drawer, and each comes out with its own. The test setting **beta: extend stacking range** is gone.

## 0.9.6

- **Test feature** **beta: extend stacking range** now also lets injectors (Immunivax) that differ only in their serial number share a drawer; each comes out with its own serial. Counterfeit, expired and recalled injectors still differ from genuine ones.

## 0.9.5

- Fractions, such as a product's purity or a bottle's temperature, now count as equal within 0.005 (was 0.0001).
- **Fix**: equal items were sometimes not merged automatically, only by hand, when their fractions lay on either side of a rounding step.

## 0.9.4

- Intake hoppers now come after drawers: an item joins a drawer of its kind even where an intake hopper would send it on (before, it stayed loose, and a drop on a full container went nowhere). The hopper still keeps such items from being made into new drawers.
- **Fix**: a black market trade made at once with Instant Promo Refresh, with a drawer in the trashcan (for example Oxymore for an Immunivax injector), passed its check and then took nothing and gave nothing. It now takes one item from the drawer per item asked. The night's own trades are not covered.
- **Fix**: with Wine Berry Quality Badges, an arriving berry did not join a drawer of inspected berries of the same quality automatically (only by hand), because that mod marks a berry with its grade when it is inspected. That mark is now ignored when comparing; the grade comes from the berry's quality, which is still compared.

## 0.9.3

- **Fix**: with a drawer equipped or picked to Use, the text by the mouse names its item without the count ("use Water Tablet on …", not "Water Tablet ×10"): each use takes one.
- **Fix**: with **Item ghost** on, the copies behind a drawer's item now move with it when the drawer is dragged, instead of staying behind in its cell with the frame and background.

## 0.9.2

- **Fix**: customers who comment on what is set on the counter (addicts, weapon and drug buyers by tier, and others) no longer call a drawer of what they want the wrong item before buying it.

## 0.9.1

- **Fix**: a drawer made by hand from pinned items could not be unloaded. A new drawer's items are no longer pinned, and pinned items can be merged by hand (they lose the pin). The automatic settings still leave pinned items alone.
- A drawer can be used as its item: drag it onto something the item can be used on (scrap metal on a toolbox), or pick Equip or Use in its right-click menu and click the target. Each use takes one item from the drawer.

## 0.9.0

- The automatic settings now leave items to intake hoppers: in a container with a connected intake hopper, an item that the hopper's filter would send on is neither added to a drawer nor made into one, and the hopper moves it as usual.
- **Test feature**: new setting **beta: extend stacking range** (off). 3D prints that differ only in the materials their print used share a drawer, and each comes out with its own record.
- **Fix**: an Alt or Shift drag of a drawer dropped on a loose item of the same kind now makes a drawer of both there; before, nothing happened.
- **Fix**: taking one item out of a packed material (and a few mod recipes) no longer duplicates it when a drawer is next to it. Such new items land next to the drawer and join it a moment later.

## 0.8.9

- **Fix**: dropping an item on an identical one now does what another mod offers for that drop (for example Module Stack Upgrade merging two modules) instead of always making a drawer.
- A drawer's built-in outlet now lets an auto blending blender finish its queue before it delivers, as the game's own hoppers do from 1.0.1.
- Supports game version 1.0.1.

## 0.8.8

- **For mod authors**: other mods can now ask a drawer what it holds and take items out of it, through `ModHelper.Lookup` (`stored` and `take` under `item_drawer`). See the README.

## 0.8.7

- **Fix**: the cartel's weekly collection now counts the dream dust in a drawer on the counter, item by item, and collects all of it. Before, dust in a drawer was not seen, and with no loose dust on the counter the collection ended the game.

## 0.8.6

- **Fix**: an item taken out of a drawer now has its picture looked up again, so mods that choose an item's picture from its state (for example berries shown by quality) no longer show a random one.

## 0.8.5

- **Fix**: selling a drawer now counts every item inside toward trafficking, fencing, dangerous goods, and standing checks instead of just one. Inspections that catch a drawer's contents also calculate fines, standing loss, and seizures for all items inside.
- **Fix**: Variety customers no longer treat every drawer as the same item—each drawer now counts as the item it holds.
- **Settings**: added **Variety customers buy whole drawers** (off). When off, Variety customers only buy drawers holding a single item.
- **Make drawers automatically**: can now be disabled for a specific item by right-clicking its drawer (for example, batteries arranged around a charger). Excluded items still go into existing drawers, and the list is stored with your save.
- **Fix**: drawers now respond to the cursor anywhere within their grid cells, rather than only over opaque pixels of the sprite.
- Shortened setting tooltips.

## 0.8.4

- Easter egg.

## 0.8.3

- **Pictures from other mods**: a drawer now shows the picture the stored item itself would show, so mods that swap an item's sprite (for example berries shown by quality) apply to drawers too. A swapped picture of another size is fitted into the drawer's cells. Mods that draw on an item's own node instead (durability shading, badges) still only show on the item inside the drawer.
- **Ghost look**: with **Item ghost** on, the stacked copies now always fit inside the drawer's cells instead of being cut off at the edge. One copy stands out to one side of the item and the next to the other, up and down or left and right, whichever way the item needs less shrinking for, and each is up to 1 pixel out of line the other way. A fixed margin is kept free around the item, measured from the part of its picture that is not transparent: 2 pixels on either side along the pile and 1 across. An item that already leaves that much of its cells empty is drawn at full size and its copies use the room there is, up to 4 pixels; one that does not is drawn smaller by just those pixels, so small items shrink the most (a one-cell item that fills its cell to 75%) and large ones hardly at all. Works at any rotation. The picture under the mouse while dragging stays full size.
- **Settings**: the **Item** dropdown (`Ghost` / `Normal`) is now a tick box, **Item ghost**. A saved `Normal` carries over as unticked.
- A swapped picture whose texture cannot be read no longer writes an error to the log each time the mouse passes over the drawer.

## 0.8.2

- **Fix**: the mod now works on the game's default branch (`0.46D`). Sending on from a linked drawer called `MachineFeedDispenser.FlushPendingAutoBlend`, which only the beta branch has; the first delivery anywhere in the store (including the store's own start-up) then failed with a `MissingMethodException`. The call is now looked up and skipped where the game lacks it, as that build's own hoppers do.

## 0.8.0 – 0.8.1

- **Appearance settings**: added **Frame** (`3D frame`, `Flat frame`, `Corners`, `None`), **Background** (`Light`, `Dark`, `Inverted`, `None` — tinted from the item and toned down for near-white items), and **Item** (`Ghost` stack copies behind the item, or `Normal`). The item count now sits clear of the frame.
- **Stack limit**: added a configurable limit (`8` to `1024`, or `No limit` by default), enforced when adding to or merging drawers. Drawers already over the limit keep their contents.
- **Localized settings**: settings section headers and dropdown choices now follow the game's language across all 11 supported languages.
- **Removed the "Send on at once" setting**: a linked drawer always passes arriving items straight on, as it did with the setting on.
- **Fixes**:
  - Drawers holding items from other mods now display that item's sprite properly.
  - Dropping a drawer onto an item inside a machine's open window feeds that machine's grid.
  - Manually created drawers are no longer immediately merged away by automatic merging.

## 0.7.2

- **Internal cleanup**: consolidated repeated checks and helpers across `Kind`, `Drawer`, `Gestures`, `Identity`, `Auto`, and `Patches` with no change in behavior.

## 0.7.1

- With **Add to drawers automatically** enabled, arriving drawers now merge into an existing drawer of the same item (linked drawers and manually split drawers are left alone).
- **Performance**: automatic drawer adding now looks up matching drawers by item fingerprint hash instead of scanning every drawer.

## 0.7.0

- **Safe patch loading**: Harmony patches are now applied individually instead of via `[HarmonyPatch]` attributes. A failed optional patch only disables that convenience, while a failed core patch freezes drawers safely (preserving contents without taking or giving items) until the mod is updated. Added offline verification (`./check.sh`).
- **Behavior**:
  - A drawer down to 1 item dissolves back into the single item unless linked to a hopper.
  - **Make drawers automatically** now also works in the store's main area.
  - Built-in hoppers are created on demand when linking; both drawer-on-hopper and hopper-on-drawer gestures work.
  - External stackable items from other mods keep their own splitting behavior outside drawers.
  - Black market trades now count a drawer's contents properly.
  - Improved tooltip performance for hopper links.

## 0.6.1

- Drawers now show `{item} ×{count}` as their item name (used on sale screens and lists), while window titles and hopper link labels keep `{item} Drawer`.

## 0.6.0

- First version, before the Workshop release (the Workshop item started at 0.7.0).
