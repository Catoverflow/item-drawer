using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace ItemDrawer
{
	// What the mod keeps in memory about one drawer. None of it is saved as such: the game
	// saves the drawer, the stack and the hoppers as items, and the rest is worked out again.
	internal sealed class Box
	{
		public GameItem drawer;
		public GameGridInventory grid;
		public PixelWindow window;
		public int count;

		public GameItem intake; // the built-in hoppers, once the drawer has been linked (see Hoppers)
		public GameItem outlet;
		public GameItem onward; // the outlet the built-in intake is linked to, as last looked up
		public int onwardStamp = -1;
		public int onwardLink;
		public float onwardTime;
		public List<GameItem> feeders;  // the intakes linked to the built-in outlet, as last looked up
		public int feedersStamp = -1;
		public float feedersTime;

		public GameItem template;   // stands in for the stored item while the drawer is empty (see Kind)
		public string templateBad;  // the remembered item that could not be read, so it is tried once
		public Drawer.Twin twin;    // asked in the drawer's place whether a grid takes it (see Enters)
		public bool closing;        // unloaded by the player: goes once it is empty
		public bool emptying;       // a linked one with something in it, being unloaded: it stays (see Gestures.Unload)
		public GameItem shut;       // the stored item whose own grids are locked while it lies here (see Seal)
		public readonly List<GameInventory> locked = new List<GameInventory>();
		public GameItem stuck;      // a stored container that is no longer as it came and found no place outside (see Spill)
		public Identity.Cast model; // what each unit of a stored container is, taken off it and kept apart (see Model)
		public List<List<Contents.Part>> held;  // and what each has in its grids
		public GameItem modelOf;    // the stored item the model was taken off

		public string shownName, shownSprite, shownTitle;   // as last put on the drawer and its window
		public GameItem pictureOf;                 // the item the drawer's picture was last asked of (see PicturePatch)
		public UnityEngine.Sprite pictureOwn;      // what the drawer's own sprite paths gave then: the room a picture from elsewhere gets
		public bool pictureFitted;                 // the picture was sized by the mod, not by the game (see Backdrop.Fit)
		public readonly List<TreeNodeRender> backdrop = new List<TreeNodeRender>();   // the face behind the picture
		public readonly List<TreeNodeRender> behind = new List<TreeNodeRender>();     // the glass box's back frame, just behind the picture
		public readonly List<TreeNodeRender> copies = new List<TreeNodeRender>();     // the stack: copies of the picture behind it
		public readonly List<TreeNodeRender> carried = new List<TreeNodeRender>();    // the same behind the picture on the mouse while dragged
		public Pile.Laid laid;                     // what the copies were last laid out for (see Pile.Draw)
		public UnityEngine.Vector2? pictureHome;   // where the game put the picture's node, before the stack moved it
		public UnityEngine.Sprite heap;            // the drawer's picture as a heap of its item (see Thrown), made by the mod
		public UnityEngine.Sprite heapFrom;        // the item's picture it was made from
		public int heapThings;                     // and how many things are in it
		public int heapOf;                         // how many things the picture last resolved was to show: 0 for the plain picture
		public readonly List<TreeNodeRender> frame = new List<TreeNodeRender>();      // corner marks or the box's front frame, over the picture
	}

	// The drawer item: what it is built from, what its grid lets in, and the tidying after
	// every change.
	internal static class Drawer
	{
		public const string ITEM = "item_drawer";

		// The mod is on and every patch that stacking depends on is in place.
		public static bool enabled;

		static readonly ConditionalWeakTable<GameInventory, Box> byGrid = new ConditionalWeakTable<GameInventory, Box>();
		static readonly ConditionalWeakTable<GameItem, Box> byItem = new ConditionalWeakTable<GameItem, Box>();

		static readonly List<WeakReference> every = new List<WeakReference>();   // all drawers, for LookOver
		static readonly List<Box> dirty = new List<Box>();        // to fold, dissolve or redraw
		static readonly List<Box> grown = new List<Box>();        // got more: the built-in intake runs
		static readonly List<GameItem> spent = new List<GameItem>();   // stacked away, nothing left

		public static bool IsDrawer(GameItem item)
		{
			return item != null && item.identifier == ITEM;
		}

		public static Box Of(GameInventory grid)
		{
			Box box;
			return (grid != null && byGrid.TryGetValue(grid, out box)) ? box : null;
		}

		public static Box Of(GameItem drawer)
		{
			Box box;
			return (drawer != null && byItem.TryGetValue(drawer, out box)) ? box : null;
		}

		// The drawer an item lies in, hoppers included.
		public static Box Holding(GameItem item)
		{
			return item != null ? Of(item.parentInventory) : null;
		}

		// A stored item: it takes no part in clicks or in "use this on that".
		public static bool Inert(GameItem item)
		{
			return Holding(item) != null && !HopperHelper.IsHopper(item);
		}

		public static GameItem Stored(Box box)
		{
			foreach (GameItem item in box.grid.childItems)
			{
				if (!HopperHelper.IsHopper(item)) return item;
			}
			return null;
		}

		// What a drawer item holds, or null: for anything that is not a drawer and for an empty one.
		public static GameItem StoredIn(GameItem drawer)
		{
			Box box = Of(drawer);
			return box != null ? Stored(box) : null;
		}

		// The item a drawer looks like: what it holds, or while it is empty what it remembers
		// holding, if that has been read already.
		public static GameItem Shown(Box box)
		{
			GameItem stored = Stored(box);
			if (stored != null) return stored;
			return box.template != null && !Gone(box.template) ? box.template : null;
		}

		public static bool Gone(GameItem item)
		{
			return item == null || (item is GameItemElement && ((GameItemElement)item).IsDestroyed());
		}

		// ---- The item ----
		public static GameItem Create()
		{
			Box box = new Box();
			box.window = new PixelWindow(true, null, WindowStyle.Machinery);
			box.grid = new GameGridInventory(1, 1).SetMachineryStyle();
			// Hoppers the player holds do not go in: dropped on a drawer they link to it.
			box.grid.EnableTag(HopperHelper.NO_HOPPER_INVENTORY_TAG);
			// The grid goes straight into the window. Wrapped in a layout element the item reads
			// as a machine: MachineHelper.GetBodyStorage reaches for a battery row and throws.
			box.window.Attach(box.grid);

			GameItem drawer = ItemDirectory.CreateEmptyItem(ITEM).SetContentWindow(box.window);
			drawer.name = Mod.Text("drawer_name", "");
			drawer.shortDescription = Mod.Text("drawer_desc");
			drawer.unitValue = 0L;
			drawer.EnableTag(GeneralHelper.IMPORTANT_TAG);
			// A container to the game, but one that may go into storage and other containers.
			drawer.EnableTag(ContainerHelper.CONTAINER_TAG);
			drawer.EnableTag(ContainerHelper.NESTABLE_DEVICE_TAG);
			drawer.EnableTag(ContainerHelper.STORABLE_PACKAGE_TAG);
			// The game's right-click menu: Open shows the stack (for taking part of it out),
			// Unload empties the drawer into the place it lies in and, emptied, removes it.
			drawer.onUnloadChildItemFunc = (self, child) => Guard("unload", () => Gestures.Unload(box, child));
			// Toggle puts this drawer's item on the blacklist or takes it off (Loose).
			drawer.mayToggleSlotItemFunc = (self, _, __) => Loose.Switches(Kind.Of(box));
			drawer.canToggleSlotItemFunc = (self, _, __) => Loose.Switches(Kind.Of(box)) && GeneralHelper.IsItemOwned(self);
			drawer.onToggleSlotItemFunc = (self, _, __) => Guard("toggle", () => Loose.Switch(Kind.Of(box)));
			drawer.tooltipRichTextFunc = (self, _, __, ___, ____) => Tip.For(box);
			drawer.getItemSpriteModifierForItemFunc = self => Overlays(box);
			drawer.slotSearchPassthroughForItemFunc = (incoming, _, __, self) => Auto.Takes(box, incoming);
			drawer.onSlotAddItemFunc += (self, where, _) => Guard("display", () => Showcase.Follow(box, where));
			drawer.onSlotRemoveItemFunc += (self, _, __) => Guard("display", () => Showcase.Follow(box, null));
			drawer.mayInventoryAddItemFunc = (self, where) => Enters(box, where);
			box.drawer = drawer;
			every.Add(new WeakReference(box));
			byGrid.Add(box.grid, box);
			byItem.Add(drawer, box);

			GameGridInventory grid = box.grid;
			grid.mayInventoryAddItemFunc += (item, _) => Accepts(box, item);
			grid.mayInventoryRemoveItemFunc += (item, _) => enabled;
			// A mod that swaps two items in place asks only this and never mayInventoryAddItemFunc: without
			// it, a spent filter in a pitcher was swapped for the whole stack.
			grid.isItemStateValidFunc = (item, _, __, ___, ____) => Accepts(box, item);
			// The stack limit lives here: whatever adds to a drawer (a drop, a merge, a hopper, the
			// automatic settings) moves what there is room for and leaves the rest where it was.
			grid.maxSlotAmountItemFunc += (item, _, __) => HopperHelper.IsHopper(item) ? 1 : Options.Cap;
			// Nothing that moves items slot by slot can take a built-in hopper out.
			grid.minSlotAmountItemFunc += (item, _, __) => HopperHelper.IsHopper(item) ? 1 : 0;
			grid.onSlotAddItemEndFunc += (item, _, __) => Guard("added", () => Added(box, item));
			grid.onSlotRemoveItemEndFunc += (item, _, __) => Guard("removed", () => Removed(box, item));
			grid.onSlotChangeAmountItemFunc += (item, _, __) => Guard("changed", () => Changed(box));
			return drawer;
		}

		// The drawer's callbacks run in the middle of the game moving an item: a fault here
		// must not stop the move.
		static void Guard(string where, Action work)
		{
			try { work(); }
			catch (Exception e) { Mod.Fail(where, e); }
		}

		// Some items draw part of their look on top of their picture, from their own state: a
		// finished wine's quality label. A drawer shows what its item would show.
		static List<ItemSpriteModifier> Overlays(Box box)
		{
			GameItem kind = Stored(box) ?? box.template;
			if (kind == null || Gone(kind) || kind.getItemSpriteModifierForItemFunc == null) return null;
			try { return kind.getItemSpriteModifierForItemFunc(kind); }
			catch (Exception e) { Mod.Fail("overlays", e); return null; }
		}

		// Whether an item is the same as what the drawer holds or, empty, remembers. False for a
		// drawer that has no kind yet.
		public static bool Fits(Box box, GameItem item)
		{
			GameItem kind = Kind.Of(box);
			if (kind == null) return false;
			if (kind == item) return true;
			// Asked of every drawer in a grid for every item that looks for a place there.
			if (kind.identifier != item.identifier) return false;
			return (Holding(item) != null || Identity.Storable(item)) && Identity.Same(kind, item);
		}

		// What the grid lets in: its kind, or anything that can be stored while it has none.
		static bool Accepts(Box box, GameItem item)
		{
			try
			{
				if (!enabled || item == null || HopperHelper.IsHopper(item)) return false;
				return Kind.Of(box) == null ? Identity.Storable(item) : Fits(box, item);
			}
			catch (Exception e)
			{
				Mod.Fail("accepts", e);
				return false;
			}
		}

		// Whether the drawer itself agrees to lie in this grid. The game asks the item first and the
		// grid second. A mod that lets any container into any other (NestBox) changes only the
		// grid's answer: the drawer then went whole into machines that can do nothing with it.
		static bool Enters(Box box, GameInventory grid)
		{
			try
			{
				if (grid == null) return true;
				if (Of(grid) != null) return false;
				GameItem owner = grid.GetParentItem();
				if (owner == null) return true;
				// Such a mod knows a drawer in a cage by its tag, which the twin has as well.
				if (owner.IsTag(AnimalCage.CAGE_TAG)) return false;
				// The one machine that has a use for a drawer: what it takes, it takes in a drawer too (PatchesFridge).
				if (owner.IsTag(MachineFridge.FRIDGE_TAG) && grid is GameGridInventory)
				{
					GameItem stored = Stored(box);
					return stored != null && MachineFridge.MayZoneAcceptItem(stored);
				}
				Func<GameItem, GameInventory, bool> rule = grid.mayInventoryAddItemFunc;
				if (rule == null) return true;
				if (box.twin == null) box.twin = new Twin();
				return rule.InvokeAllReduce(box.twin.Of(box.drawer), grid, InvokeFuncExtensions.BoolReduceOR);
			}
			// Another mod's rule that cannot deal with the twin: the grid's own answer decides.
			catch (Exception e) { Mod.Fail("twin rule", e); return true; }
		}

		// Stands in for a drawer when a grid is asked about it: the same tags and types, but no
		// contents, so a mod does not take it for a container it should let in. Never shown,
		// placed or saved.
		internal sealed class Twin : GameItem
		{
			public Twin() : base(ITEM) { }

			public Twin Of(GameItem drawer)
			{
				state = drawer.state;
				modifiedState = drawer.modifiedState;
				itemTypes = drawer.itemTypes;
				itemFeatures = drawer.itemFeatures;
				shape = drawer.shape;
				modifiedShape = drawer.modifiedShape;
				parentInventory = drawer.parentInventory;
				return this;
			}

			public override void Destroy() { }
			public override void Validate() { }
		}

		// A new drawer with this item in it, not lying anywhere yet: the caller gives it its
		// place. Null if a drawer has no room there or the item would not go in; the item may
		// then have left the place it lay in. In a machine the drawer takes the place of an item
		// that lies there already, whatever the grid lets the player put in (Machines.Seats).
		public static Box Around(GameItem first, GraphNodeStorage home)
		{
			GameItem drawer = DirectoryMaster.Item(ITEM);
			Box box = Of(drawer);
			if (box != null && (home.MayHaveValidInventorySlot(drawer) || Machines.Seats(home as GameInventory)))
			{
				Identity.Look(drawer, first);
				drawer.shape = first.shape.Clone();
				Size(box, first.shape.width, first.shape.height);
				GraphUtils.TryAcceptAll(box.grid, first);
				if (first.parentInventory == box.grid)
				{
					// The game's Unload leaves pinned items where they are. What joins later
					// stacks onto this item and keeps its state, so its pin is the drawer's.
					if (ItemPinHelper.IsPinned(first)) ItemPinHelper.SetPinned(first, false);
					return box;
				}
			}
			drawer.Destroy();
			return null;
		}

		// ---- A stored container ----
		// It stands for all of its units, so nothing goes into it while it lies here: its grids
		// are locked against adding (the game's own lock, the first thing a grid asks) and
		// opened again when it leaves. A grid someone else has locked is left as it is.
		static void Seal(Box box, GameItem item)
		{
			if (box.shut == item) return;
			foreach (GameInventory grid in box.locked) grid.overrideLockInsert = false;
			box.locked.Clear();
			box.shut = item;
			Forget(box);
			if (item == null) return;
			foreach (GameInventory grid in GraphUtils.FindChildrenType<GameInventory>(item))
			{
				if (grid.overrideLockInsert) continue;
				grid.overrideLockInsert = true;
				box.locked.Add(grid);
			}
		}

		// Whether the stored container would take the item once it is out of the drawer.
		public static bool WouldTake(Box box, GameItem item)
		{
			if (box == null || box.shut == null || box.locked.Count == 0 || !GeneralHelper.MayPlayerInsertInto(box.shut)) return false;
			foreach (GameInventory grid in box.locked) grid.overrideLockInsert = false;
			try { return box.shut.MayHaveValidInventorySlot(item); }
			finally { foreach (GameInventory grid in box.locked) grid.overrideLockInsert = true; }
		}

		// ---- What a stored container holds ----
		// Every unit holds the same: nothing, or (experimental, see Identity.Refusal) what the
		// container held when it came. The stored item is one of them, and can change where it
		// lies, so what the others are is kept apart: the model, all that a copy of the item
		// takes from it (Identity.Take, Contents.Take), taken when it is first asked for. No
		// item: one with a window costs milliseconds to make, for every such drawer at each load.
		static bool Model(Box box)
		{
			GameItem stored = box.shut;
			if (box.modelOf == stored || SaveManager.IsDecoding) return box.model != null;
			Forget(box);
			box.modelOf = stored;
			if (stored == null || !Holds(box, stored)) return false;
			box.model = Identity.Take(stored, true);
			box.held = Contents.Take(stored, true);
			return true;
		}

		static void Forget(Box box)
		{
			box.model = null;
			box.held = null;
			box.modelOf = null;
		}

		static bool Holds(Box box, GameItem stored)
		{
			return box.locked.Count > 0 || stored.IsTag(LiquidContainerHelper.LIQUID_CONTAINER_TAG);
		}

		// A copy of the stored item (SplitPatch) holds what the model holds. Where the stored
		// one has changed and is not out yet (Spill), the copy is the model through and
		// through: liquid changes a bottle's value, type and purity with it.
		public static void Restore(Box box, GameItem stored, GameItem copy)
		{
			if (box.shut != stored || !Holds(box, stored) || !Model(box)) return;
			if (Differs(box, stored)) Identity.Put(box.model, copy);
			Contents.Fill(box.held, copy);
		}

		// Whether the stored container no longer holds what the model does.
		static bool Strayed(Box box, GameItem stored)
		{
			return box.shut == stored && Holds(box, stored) && Model(box) && Differs(box, stored);
		}

		static bool Differs(Box box, GameItem stored)
		{
			if (!Contents.SameLiquid(stored.state, box.model.state)) return true;
			if (Contents.Holds(stored, box.held)) return false;
			// What a fridge and the night do to the things in a container (chilled, frozen, ice
			// cold, and gone again) they do wherever the drawer lies, so to every unit's: no
			// change to one of them, and the model follows.
			if (SaveManager.IsDecoding || !Contents.Holds(stored, box.held, true)) return true;
			box.modelOf = null;
			Model(box);
			return false;
		}

		// What a container's liquid does by itself (the game's reactions, ReactPatch) every
		// unit would have done alike: that is no change to one of them, and the model follows.
		// Before it: the drawer whose stored item this is, if the item is still what the
		// model says; a change from elsewhere that has not been dealt with stays one.
		public static Box Reacts(GameItem container)
		{
			Box box = Holding(container);
			return box != null && box.shut == container && Holds(box, container) && Model(box) && !Differs(box, container) ? box : null;
		}

		// After it: the model is taken anew.
		public static void Reacted(Box box, GameItem container)
		{
			if (box.shut != container || !Differs(box, container)) return;
			box.modelOf = null;
			Model(box);
		}

		// A stored container that has changed where it lay (a machine filled it, something
		// was taken out of it or put in by code that asks no grid): that one comes out as it
		// is, set down as anything that leaves a drawer (Gestures.SetDown), and the others
		// stay as they were.
		static void Spill(Box box, GameItem strayed)
		{
			GameItem rest = strayed.unitCount > 1 ? strayed.GetSplitItem(strayed.unitCount - 1) : null;
			if (Gestures.SetDown(strayed, box.drawer.parentInventory))
			{
				Mod.log.Warning("a stored " + strayed.identifier + " had changed where it lay, taken out of its drawer");
				if (rest != null && !box.grid.UncheckedAccept(rest)) Gestures.SetDown(rest, box.drawer.parentInventory);
				Auto.Landed(strayed);
				return;
			}
			// Nowhere to go: as it was, and looked at again tomorrow.
			if (rest != null) SlotMarker.StackItemUnchecked(rest, strayed, rest.unitCount);
			box.stuck = strayed;
			Mod.log.Warning("a stored " + strayed.identifier + " has changed where it lay and found no place outside its drawer");
		}

		static void Added(Box box, GameItem item)
		{
			if (HopperHelper.IsHopper(item)) Hoppers.Adopt(box, item);
			else
			{
				Seal(box, Stored(box));
				// The grid is exactly the stored item's size.
				Size(box, item.modifiedShape.globalWidth, item.modifiedShape.globalHeight);
				if (enabled && !SaveManager.IsDecoding) Kind.Remember(box, item);
			}
			Changed(box);
		}

		static void Removed(Box box, GameItem item)
		{
			Seal(box, Stored(box));
			if (enabled && !HopperHelper.IsHopper(item) && !SaveManager.IsDecoding)
			{
				if (item.unitCount > 0) Auto.Released(item);
				// The last one out: what the empty drawer will recognise is this item as it is
				// now, which need not be how the first one came in.
				if (Stored(box) == null)
				{
					Kind.Forget(box);
					Kind.Remember(box, item, true);
				}
			}
			Changed(box);
		}

		static void Changed(Box box)
		{
			GameItem stored = Stored(box);
			int count = stored != null ? stored.unitCount : 0;
			if (count > box.count && !grown.Contains(box)) grown.Add(box);
			box.count = count;
			Recheck(box);
		}

		// Have this drawer looked at again once the current move is over.
		public static void Recheck(Box box)
		{
			if (box != null && !dirty.Contains(box)) dirty.Add(box);
		}

		// Something is destroying the stored item: a recipe, a request, a thief. It gets one.
		public static bool TakeOne(GameItem item)
		{
			if (item.unitCount < 2 || SaveManager.IsDecoding || HopperHelper.IsHopper(item)) return false;
			Box box = Holding(item);
			if (box == null || Gone(box.drawer)) return false;
			List<string> units = Units.Of(item);
			item.SetAmount(item.unitCount - 1);
			Units.Split(item, null, 1, units);
			Changed(box);
			return true;
		}

		// Something lowered the stack's amount by so many. units: each unit's values before that.
		public static void Lowered(Box box, GameItem stored, int amount, List<string> units)
		{
			if (amount < 1) return;
			Units.Split(stored, null, amount, units);
			Changed(box);
		}

		// Up to that many out of a drawer, as one ordinary item lying nowhere yet whose unitCount
		// is how many came out. Null if nothing came out (empty, frozen, not the player's).
		public static GameItem Take(GameItem drawer, int amount)
		{
			GameItem stored = enabled ? StoredIn(drawer) : null;
			if (stored == null || Gone(drawer) || !stored.MayRemove()) return null;
			amount = Math.Min(amount, stored.MaxNumRemove());
			if (amount < 1) return null;
			// A container that has changed where it lay stays behind, for Spill.
			Box box = Of(drawer);
			if (amount >= stored.unitCount && amount > 1 && Strayed(box, stored)) amount--;
			// Part of the stack is a copy of the stored item (SplitPatch); all of it is the item itself.
			if (amount < stored.unitCount) return stored.GetSplitItem(amount);
			stored.parentInventory.Expel(stored);
			return stored.parentInventory == null ? stored : null;
		}

		// After something was used on the stored item where it lay (Gestures.Inside), the others
		// split off meanwhile. Still the same: they are stacked back onto it, so it is the item
		// that was used which stays: what was used may go on looking at it (a scanner's window
		// follows the liquid, a test strip knows the bottle it tested by its number), and what
		// that left on it (Identity.ignored) is every unit's. Another item now: it comes out as
		// anything that leaves a drawer, and the others are the drawer's again. Used up or made
		// into something else: the others are the drawer's again.
		public static void Rejoin(Box box, GameItem one, GameItem rest)
		{
			bool here = !Gone(one) && one.unitCount > 0 && one.parentInventory == box.grid;
			if (here && Identity.Same(one, rest))
			{
				SlotMarker.StackItemUnchecked(rest, one, rest.unitCount);
				return;
			}
			GameInventory home = box.drawer.parentInventory;
			if (here)
			{
				if (!Gestures.SetDown(one, home) && box.grid.Expel(one)) GraphUtils.EmporiumTryAdd(one);
				Auto.Landed(one);
			}
			if ((Gone(box.drawer) || !box.grid.UncheckedAccept(rest)) && !Gestures.SetDown(rest, home)) GraphUtils.EmporiumTryAdd(rest);
		}

		// All of the item into a drawer, or nothing: false (another kind, not enough room, locked)
		// leaves both as they were. Into this drawer itself, not where its hopper sends on to.
		public static bool Put(GameItem drawer, GameItem item)
		{
			Box box = enabled ? Of(drawer) : null;
			if (box == null || Gone(drawer) || Gone(item) || item.unitCount < 1 || Holding(item) == box) return false;
			// The game's own search: it asks Accepts, the stack limit, the locks and the item.
			int count = item.unitCount;
			SlotMarker spot = box.grid.TryFindOneValidInventorySlot(item);
			return spot != null && spot.inventory == box.grid && spot.numTransfer >= count && spot.TryAcceptOnce(count) >= count;
		}

		public static void Size(Box box, int width, int height)
		{
			if (box.grid.inventoryShape.width == width && box.grid.inventoryShape.height == height) return;
			box.grid.SetShape(width, height);
			box.window.Validate();
		}

		static void Show(Box box, GameItem stored)
		{
			GameItem drawer = box.drawer;
			string text = box.count.ToString();
			if (stored != null)
			{
				// The window's title, and what other hoppers show as the place they are linked
				// to: "fabric drawer", without the count, so neither is rewritten on every item.
				string title = Mod.Text("drawer_name", stored.name ?? "");
				if (box.shownTitle != title)
				{
					box.shownTitle = title;
					box.window.SetTitle(title);
				}
				Hoppers.Name(box, title);
			}
			// The drawer's own name, which the sale screen and every other list of names shows:
			// the item and how many, as "fabric x250". An empty drawer keeps its item's name.
			string shown = stored != null ? stored.name : box.shownName;
			if (shown != null)
			{
				string name = Mod.Text("drawer_count", shown, box.count);
				if (drawer.name != name) drawer.name = name;
			}
			bool redraw = drawer.customText != text;
			drawer.customText = text;
			// The picture follows the item (a wine that finishes fermenting gets its new bottle).
			if (stored != null)
			{
				if (Identity.Look(drawer, stored)) redraw = true;
				if (box.shownName != stored.name || box.shownSprite != stored.spritePath) redraw = true;
				box.shownName = stored.name;
				box.shownSprite = stored.spritePath;
			}
			else
			{
				// An empty drawer kept for its links has its picture's paths from the save, but
				// whether they name a mod's picture only an item of its kind can tell.
				GameItem kind = Kind.Template(box);
				if (kind != null && drawer.useSpriteFromMod != kind.useSpriteFromMod)
				{
					drawer.useSpriteFromMod = kind.useSpriteFromMod;
					Repaint(drawer);
					redraw = true;
				}
			}
			// The picture is asked of the item held when the game resolves the drawer's sprite
			// (PicturePatch): resolved again if that was before the item was there, or for another.
			if (Patches.Has(Patches.PICTURE) && (box.pictureOf != Shown(box) || Thrown.Stale(box)))
			{
				Repaint(drawer);
				redraw = true;
			}
			if (redraw) drawer.Validate();
		}

		// The game resolves an item's picture only when its sprite is set: set again, as it is.
		static void Repaint(GameItem drawer)
		{
			drawer.SetSprite(drawer.spriteAtlasPath, drawer.spritePath);
		}

		// Every drawer drawn again: the player has chosen another look.
		public static void Redraw()
		{
			foreach (WeakReference reference in every)
			{
				Box box = reference.Target as Box;
				if (box == null || Gone(box.drawer)) continue;
				try
				{
					// The picture itself depends on the settings too (see Thrown): resolved again.
					if (Patches.Has(Patches.PICTURE) && Thrown.Stale(box)) Repaint(box.drawer);
					box.drawer.Validate();
				}
				catch (Exception e) { Mod.Fail("redraw", e); }
			}
		}

		// Once a day, after the night's work and on waking: an item can change in a drawer
		// without anything moving.
		public static void LookOver()
		{
			for (int i = every.Count - 1; i >= 0; i--)
			{
				Box box = every[i].Target as Box;
				if (box == null || Gone(box.drawer)) every.RemoveAt(i);
				else
				{
					box.stuck = null;
					Recheck(box);
				}
			}
		}

		// A hopper link changed somewhere: the empty drawers that stayed for what feeds them.
		public static void Unfed()
		{
			for (int i = every.Count - 1; i >= 0; i--)
			{
				Box box = every[i].Target as Box;
				if (box == null || Gone(box.drawer)) every.RemoveAt(i);
				else if (box.outlet != null && Stored(box) == null) Recheck(box);
			}
		}

		// ---- After the move ----
		// The game drops what is left of a stacked-away item without destroying it.
		public static void Spent(GameItem item)
		{
			if (!spent.Contains(item)) spent.Add(item);
		}

		// Once a frame, after everything that moved has moved.
		public static void Tidy()
		{
			if (SaveManager.IsDecoding) return;
			if (enabled) Auto.Run();
			Handed.Settle();
			// In this order: what settling adds to grown or spent is dealt with in the same frame.
			Drain(dirty, "settle", box => Settle(box));
			Drain(grown, "send", box => { if (enabled) Hoppers.Send(box); });
			Drain(spent, "spent", item => { if (item.unitCount < 1 && item.parentInventory == null && !Gone(item)) item.Destroy(); });
		}

		// Works through what is in the list now; what the work adds waits for the next round.
		static void Drain<T>(List<T> list, string where, Action<T> work)
		{
			if (list.Count == 0) return;
			T[] items = list.ToArray();
			list.Clear();
			foreach (T item in items)
			{
				try { work(item); }
				catch (Exception e) { Mod.Fail(where, e); }
			}
		}

		// A drawer that holds as many as it takes (Options.Cap) says so in a tag of its own, as
		// Artisan Workshop's full packs do: for hopper filters that read tags (Hopper Tag
		// Filter), so that an intake which lists the tag sends full drawers on and leaves the
		// others to fill. With no limit set, no drawer is full.
		public const string FULL = "ITEM_DRAWER_FULL_DRAWER";

		static void Brim(Box box)
		{
			bool full = box.count > 0 && box.count >= Options.Cap;
			TagState tag;
			bool was = box.drawer.state.dict.TryGetValue(FULL, out tag) && tag != null && tag.valueEnabled;
			if (full != was) Identity.SetTag(box.drawer, FULL, mark => mark.SetEnabled(full));
		}

		// What the game takes as the cost of an item it sells (PlayerStore.BOUGHT_PRICE_TAG, for
		// the run's figures): of a drawer, what its item was bought for times how many there are.
		static void Cost(Box box, GameItem stored)
		{
			int cost = (int)Math.Min((long)Paid(stored) * box.count, int.MaxValue);
			if (cost != Paid(box.drawer)) Identity.SetTag(box.drawer, PlayerStore.BOUGHT_PRICE_TAG, mark => mark.Enable().SetInt(cost));
		}

		static int Paid(GameItem item)
		{
			TagState tag;
			return item != null && item.state.dict.TryGetValue(PlayerStore.BOUGHT_PRICE_TAG, out tag) && tag != null && tag.valueEnabled ? tag.valueInt : 0;
		}

		static void Settle(Box box)
		{
			if (Gone(box.drawer)) return;
			box.emptying = false;
			GameItem keep = null;
			List<GameItem> extra = null;
			foreach (GameItem item in box.grid.childItems)
			{
				if (HopperHelper.IsHopper(item)) continue;
				if (keep == null) { keep = item; continue; }
				if (extra == null) extra = new List<GameItem>();
				if (item.unitCount > keep.unitCount) { extra.Add(keep); keep = item; }
				else extra.Add(item);
			}
			box.count = keep != null ? keep.unitCount : 0;
			Seal(box, keep);
			if (!enabled)
			{
				// Frozen or switched off: show what is there and change nothing.
				if (keep != null) Show(box, keep);
				return;
			}
			if (keep != null && keep != box.stuck && Strayed(box, keep))
			{
				// The moves put the drawer back on the list.
				Spill(box, keep);
				return;
			}
			if (extra != null)
			{
				GameInventory home = box.drawer.parentInventory;
				foreach (GameItem item in extra)
				{
					// An identical item that came in beside the stack instead of onto it.
					if (Identity.Same(keep, item)) { SlotMarker.StackItemUnchecked(item, keep, item.unitCount); continue; }
					// Anything else was put here by the game itself (it never asks the drawer):
					// what an item turned into, say. It goes next to the drawer.
					Mod.log.Warning(item.identifier + " turned up in a drawer of " + keep.identifier + ", moved out");
					if (!Gestures.SetDown(item, home) && item.parentInventory == box.grid) GraphUtils.EmporiumTryAdd(item);
					if (item.parentInventory != box.grid) Auto.Landed(item);
				}
				box.count = keep.unitCount;
			}
			Brim(box);
			Cost(box, keep);
			Showcase.Follow(box, box.drawer.parentInventory);
			Hoppers.Refresh(box);
			if (keep != null)
			{
				// Not everything fitted outside: it stays a drawer, unless only the last item of
				// one the player is unloading is left and can take its place.
				bool stays = Stays(box, keep);
				box.closing = false;
				Kind.Forget(box);
				if (!stays && Dissolve(box, keep)) return;
				Show(box, keep);
				return;
			}

			if (Stays(box, null))
			{
				// Room for its item: loaded empty, the grid is the 1x1 it was made with. The
				// drawer has its item's shape; the game turns an arriving item to fit.
				Size(box, box.drawer.shape.width, box.drawer.shape.height);
				Show(box, null);
				return;
			}
			// Otherwise a drawer is nothing without its item. Its hoppers go with it.
			Kind.Forget(box);
			Thrown.Drop(box);
			box.drawer.Destroy();
		}

		// Whether a drawer holding this (null: nothing) is still a drawer once Settle has looked
		// at it. A drawer of one is a drawer like any other (one that is equipped and used down
		// to its last item stays in hand); only where the player is unloading it does the last
		// item take its place, unless it is linked or the item cannot. Empty, a linked drawer stays, so that what feeds it
		// still has somewhere to send and what it feeds is fed again later; it remembers its
		// item (see Kind). One the player unloads while it is empty goes, links and all.
		public static bool Stays(Box box, GameItem stored)
		{
			if (stored != null) return !box.closing || stored.unitCount != 1 || Hoppers.Linked(box) || !Dissolves(box, stored);
			return !box.closing && Kind.Known(box) && Hoppers.Linked(box);
		}

		// The same for a drawer item, as things are now: what another mod is told (see Api).
		public static bool Remains(GameItem drawer)
		{
			Box box = Of(drawer);
			if (box == null || Gone(drawer)) return false;
			return !enabled || Stays(box, Stored(box));
		}

		// Whether the last item can take the drawer's place: not if the drawer lies in a slot or
		// in another drawer, is not the player's any more, or has another shape than the item.
		static bool Dissolves(Box box, GameItem stored)
		{
			GameItem drawer = box.drawer;
			GameGridInventory home = drawer.parentInventory as GameGridInventory;
			return home != null && Of(home) == null && GeneralHelper.IsItemOwned(drawer) && GeneralHelper.IsItemOwned(stored)
				&& drawer.shape.width == stored.shape.width && drawer.shape.height == stored.shape.height;
		}

		// The last item takes the drawer's place (Dissolves said it can). False if it did not come
		// out: then it stays a drawer of one.
		static bool Dissolve(Box box, GameItem stored)
		{
			GameItem drawer = box.drawer;
			GameGridInventory home = (GameGridInventory)drawer.parentInventory;
			GridShape place = drawer.modifiedShape.Clone();
			box.grid.Expel(stored);
			if (stored.parentInventory != null) return false;
			Thrown.Drop(box);
			drawer.Destroy();
			stored.modifiedShape = place;
			if (!home.UncheckedAccept(stored) && !Gestures.SetDown(stored, home)) GraphUtils.EmporiumTryAdd(stored);
			return true;
		}
	}
}
