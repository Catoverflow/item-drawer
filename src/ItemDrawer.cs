using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

// Item Drawer
//
// A hydroponics bay that makes 250 pieces of fabric a day fills any storage, and a grid with
// hundreds of items in it is slow: the game redraws every item in a grid when one is added.
// A drawer holds any number of one item in the space of one.
//
// Dropping an item on an identical one turns the two into a drawer, in place. The drawer is
// an item of its own (item_drawer) that looks like what it holds and shows the count. So no
// machine, recipe or customer mistakes it for the item inside.
//
// Inside, the drawer has a small grid with ONE real item in it, whose unit count is the
// number stored. That is the game's own stacking, which the live game only uses in the
// barter screen: the count is drawn and saved by the game, Alt and Shift split a stack while
// dragging, hoppers count units and deliver into a stack. What the mod adds:
//
//   - the rule that says when two items are identical (see Same),
//   - a split copies the stored item instead of building a fresh one from its id,
//   - the price of the stored item counts every unit, so a drawer sells for what its
//     contents would,
//   - what is left of an item that was stacked away is destroyed,
//   - whatever destroys the stored item (a recipe, a request, a thief) uses up one unit,
//   - Unpack, which puts the contents back next to the drawer.
//
// While hoppers are in a drawer one item always stays behind, so the drawer keeps its kind.
// An empty drawer disappears.
//
// Nothing is saved by the mod. Without the mod a save's drawers lose their contents.
namespace ItemDrawer
{
	public class Mod : IMod
	{
		public const string ID = "item_drawer";

		public static ModLog log;

		public void Init(ModManifest manifest)
		{
			log = new ModLog(manifest);
			Auto.Init();
		}

		public void OnEnable()
		{
			Drawer.enabled = true;
			Soft.On();
			ModHook.OnModItemDirectoryInit += Register;
			ModHook.OnCreateTooltipLate += Tip.Add;
			ModHook.OnHandlingNightlyServicesLate += Drawer.LookOver;
			ModHook.OnWakingUpLate += Drawer.LookOver;
			if (runner == null)
			{
				runner = new GameObject("ItemDrawer");
				UnityEngine.Object.DontDestroyOnLoad(runner);
				runner.AddComponent<Runner>();
			}
		}

		public void OnDisable()
		{
			Drawer.enabled = false;
			Soft.Off();
			ModHook.OnModItemDirectoryInit -= Register;
			ModHook.OnCreateTooltipLate -= Tip.Add;
			ModHook.OnHandlingNightlyServicesLate -= Drawer.LookOver;
			ModHook.OnWakingUpLate -= Drawer.LookOver;
			if (runner != null) UnityEngine.Object.Destroy(runner);
			runner = null;
		}

		static void Register(ModItemDirectory directory)
		{
			directory.Add(Drawer.ITEM, Drawer.Create);
		}

		public static string Text(string key, params object[] args)
		{
			return ModHelper.GetLocalized(ID, key, args ?? new object[0]);
		}

		static GameObject runner;
	}

	// The patches the mod can do without.
	//
	// Stacking itself hangs on a handful of public methods of the game, patched the ordinary
	// way: if one of those is gone the mod should not load. Everything around it (the drag
	// gestures, the tooltip, the backdrop, the reason shown for a refused drop, linking by
	// dropping a hopper on a drawer) reaches for private methods and fields, the first things
	// a game update renames. Those are put on one by one here, so that a renamed method costs
	// one convenience and a line in the log, and the drawers still open.
	internal static class Soft
	{
		const string ID = "item_drawer.soft";

		static Harmony harmony;

		// The drop half of the drag gestures is in place: without it a partial drag must not start.
		public static bool drops;

		public static void On()
		{
			if (harmony != null) return;
			harmony = new Harmony(ID);
			drops = Try("splitting and unpacking by drag", () => harmony.Patch(AccessTools.Method(typeof(ItemMouseDragHandler), "EndDrag"),
				new HarmonyMethod(typeof(DropPatch), "Prefix"), new HarmonyMethod(typeof(DropPatch), "Postfix")));
			Try("Alt and Shift on a drawer", () => harmony.Patch(AccessTools.Method(typeof(ItemMouseDragHandler), "StartDrag"),
				null, new HarmonyMethod(typeof(PickPatch), "Postfix")));
			Try("the counts while part of a drawer is dragged", () => harmony.Patch(AccessTools.Method(typeof(GameItemElement), nameof(GameItemElement.UpdateFakeReal)),
				null, new HarmonyMethod(typeof(PartialCountPatch), "Postfix")));
			Try("the stored item's tooltip", () => harmony.Patch(AccessTools.Method(typeof(GameItemElement), "GetTooltipBasic"),
				new HarmonyMethod(typeof(TooltipPatch), "Prefix"), null, null, new HarmonyMethod(typeof(TooltipPatch), "Finalizer")));
			Try("the drawer's backdrop", () => harmony.Patch(AccessTools.Method(typeof(GameItemElement), "ValidateSelectLocked"),
				null, new HarmonyMethod(typeof(BackdropPatch), "Postfix")));
			Try("the reason for a refused drop", () => harmony.Patch(AccessTools.Method(typeof(MachineDnaManipulator), nameof(MachineDnaManipulator.GetIncompatibleDragTarget)),
				null, new HarmonyMethod(typeof(WhyPatch), "Postfix")));
			Try("linking by dropping a hopper on a drawer", () => harmony.Patch(AccessTools.Method(typeof(HopperHelper), "CanLinkPair"),
				new HarmonyMethod(typeof(CanLinkPatch), "Prefix")));
			Try("the display case log", () => harmony.Patch(AccessTools.Method(typeof(ShowcaseHelper), nameof(ShowcaseHelper.GetDisplayCaseCustomer)),
				null, new HarmonyMethod(typeof(DisplayedLogPatch), "Postfix")));
		}

		public static void Off()
		{
			try
			{
				if (harmony != null) harmony.UnpatchAll(ID);
			}
			catch (Exception e)
			{
				Mod.log.Error("unpatch: " + e);
			}
			harmony = null;
			drops = false;
		}

		static bool Try(string what, Action patch)
		{
			try
			{
				patch();
				return true;
			}
			catch (Exception e)
			{
				Mod.log.Warning("Not available in this game version: " + what + " (" + e.GetBaseException().Message + ")");
				return false;
			}
		}
	}

	// Cleans up once the move that caused the mess is over.
	internal sealed class Runner : MonoBehaviour
	{
		void LateUpdate()
		{
			Drawer.Tidy();
		}
	}

	internal sealed class Box
	{
		public GameItem drawer;
		public GameGridInventory grid;
		public PixelWindow window;
		public int count;
		public long bought;     // what the contents were bought for, all together
		public bool loaded;     // bought has been read from the drawer's tag
		public GameItem intake; // the built-in hoppers: real ones, in the grid, never shown
		public GameItem outlet;
		public readonly List<TreeNodeRender> backdrop = new List<TreeNodeRender>(); // the wood behind the item's picture, one square per cell
		public GameItem template; // stands in for the stored item while the drawer is empty
		public bool closing;    // unloaded by the player: goes once it is empty, linked or not
		public bool fed;        // some intake is linked to the outlet
		public int fedStamp = -1;
		public GameItem onward; // the outlet the built-in intake is linked to, as last looked up
		public int onwardStamp = -1;
		public float onwardTime;
		public string lookedName, lookedSprite;   // the stored item's, as last shown on the drawer
		public string lookedTitle;                // the window's title, as last set
		public float fedTime;
	}

	internal static class Drawer
	{
		public const string ITEM = "item_drawer";

		public static bool enabled;

		// Every drawer built, by its grid and by its item; an entry goes when they do.
		static readonly ConditionalWeakTable<GameInventory, Box> byGrid = new ConditionalWeakTable<GameInventory, Box>();
		static readonly ConditionalWeakTable<GameItem, Box> byItem = new ConditionalWeakTable<GameItem, Box>();

		static readonly List<WeakReference> every = new List<WeakReference>();   // all drawers, for LookOver
		static readonly List<Box> dirty = new List<Box>();        // to fold or dissolve
		static readonly List<Box> grown = new List<Box>();        // got more: the built-in intake runs, if sending on is on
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

		// The drawer an item is stored in, hoppers included.
		public static Box Holding(GameItem item)
		{
			return item != null ? Of(item.parentInventory) : null;
		}

		// Stored items take no part in "use this on that": a tool used on the stack would change
		// every unit at once, and an item that merges with its like would merge into the stack
		// right after being stacked onto it. Take one out first.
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

		// ------------------------------------------------------------------------------
		// The built-in hoppers
		// ------------------------------------------------------------------------------
		//
		// A hopper works on the inventory it lies in, so for a drawer to send and receive, an
		// intake and an outlet have to lie in its grid. Every drawer has one of each: the
		// game's own items, with the game's own behaviour, settings and saving, placed outside
		// the visible cells and switched off so they are neither drawn nor clickable. Towards
		// the player the drawer stands in for them: a hopper dropped on a drawer (or a drawer
		// on a hopper) links to the built-in counterpart.

		const int HIDDEN_X = 100;

		static int linkStamp;

		public static void LinksChanged()
		{
			linkStamp++;
		}

		// A link to or from this hopper has just gone. If it was a drawer's, the drawer is
		// looked at again after the move: empty and no longer linked, it has no reason to stay.
		public static void Recheck(GameItem hopper)
		{
			Box box = Holding(hopper);
			if (box != null && HopperHelper.IsHopper(hopper)) Recheck(box);
		}

		static void Recheck(Box box)
		{
			if (!dirty.Contains(box)) dirty.Add(box);
		}

		static void Equip(Box box)
		{
			if (box.intake == null || Gone(box.intake)) box.intake = BuiltIn(box, "intake_hopper", 0);
			if (box.outlet == null || Gone(box.outlet)) box.outlet = BuiltIn(box, "outlet_hopper", 1);
			Settings(box.intake);
		}

		// The built-in intake has no settings of its own for the player: a drawer holds one kind
		// of item, so there is nothing to filter, and when it sends is one setting of the mod
		// for all drawers. Kept as the game's tags because the game's own hopper code reads them.
		static void Settings(GameItem intake)
		{
			if (intake == null) return;
			Flag(intake, "HOPPER_ON_ADD_BOOL", Auto.Forward);
			Flag(intake, "HOPPER_ON_MOVE_BOOL", false);
			Number(intake, "HOPPER_FILTER_MODE_INT", 0);
			Number(intake, "HOPPER_KEEP_INT", 0);
			if (!string.IsNullOrEmpty(intake.GetTagReadonly("HOPPER_FILTER_STRING").GetString())) HopperHelper.SetFilterList(intake, new List<string>());
		}

		static void Flag(GameItem item, string tag, bool value)
		{
			if (item.GetTagReadonly(tag).GetBool() != value) item.ModifyTag(tag, state => state.Enable().SetBool(value));
		}

		static void Number(GameItem item, string tag, int value)
		{
			if (item.GetTagReadonly(tag).GetInt() != value) item.ModifyTag(tag, state => state.Enable().SetInt(value));
		}

		// Linking a drawer to what it is linked to already takes the link away: the outlet it
		// sends to, or the intake that feeds it, dropped on it a second time.
		public static bool Unlinks(GameItem intake, GameItem outlet)
		{
			if (intake == null || outlet == null) return false;
			Box sends = Holding(intake), fed = Holding(outlet);
			bool drawers = (sends != null && intake == sends.intake) || (fed != null && outlet == fed.outlet);
			return drawers && intake.GetTagReadonly("HOPPER_LINK_INT").GetInt() == outlet.GetUniqueID();
		}

		static GameItem BuiltIn(Box box, string identifier, int row)
		{
			GameItem hopper = DirectoryMaster.Item(identifier);
			// Named before it goes in, or the game numbers it like a hopper the player placed.
			GeneralHelper.SetCustomName(hopper, box.drawer.name);
			hopper.modifiedShape = new GridShapeBuilder(hopper.modifiedShape).SetPosition(HIDDEN_X, row);
			box.grid.UncheckedAccept(hopper);
			return hopper;
		}

		static void Adopt(Box box, GameItem hopper)
		{
			if (HopperHelper.IsIntake(hopper) && box.intake == null) box.intake = hopper;
			else if (HopperHelper.IsOutlet(hopper) && box.outlet == null) box.outlet = hopper;
			GameItemElement element = hopper as GameItemElement;
			if (element != null && element.handler != null) element.handler.gameObject.SetActive(false);
		}

		// Part of a chain: it sends somewhere, or something sends to it.
		static bool Linked(Box box)
		{
			if (box.intake != null && box.intake.GetTagReadonly("HOPPER_LINK_INT").GetInt() != 0) return true;
			if (box.outlet == null) return false;
			// Links also change without anyone telling (a linked hopper sold, settings pasted).
			if (box.fedStamp != linkStamp || Time.unscaledTime - box.fedTime > 2f)
			{
				box.fedStamp = linkStamp;
				box.fedTime = Time.unscaledTime;
				box.fed = HopperHelper.FindIntakesOf(box.outlet).Count > 0;
			}
			return box.fed;
		}

		// Where something arriving at this drawer may go straight on to, or null.
		//
		// A drawer between a farm and a blender would otherwise take every item twice: stacked
		// in (the item is destroyed), then split off again (a new item is built) for the
		// blender. With the mod's "send on at once" setting (on unless turned off), an arriving
		// item is offered to the place the drawer's intake is linked to first, and only what
		// that place does not take enters the drawer.
		public static GameInventory Onward(Box box, GameItem arriving)
		{
			GameItem intake = box.intake;
			if (intake == null || Gone(intake)) return null;
			if (!Auto.Forward || intake.GetTagReadonly("HOPPER_LINK_INT").GetInt() == 0) return null;
			// Finding the linked outlet walks every item in the store: remember it.
			if (box.onwardStamp != linkStamp || Time.unscaledTime - box.onwardTime > 2f || (box.onward != null && Gone(box.onward)))
			{
				box.onwardStamp = linkStamp;
				box.onwardTime = Time.unscaledTime;
				box.onward = HopperHelper.FindOutlet(intake);
			}
			GameInventory to = box.onward != null ? box.onward.parentInventory : null;
			if (to == null || to == box.grid) return null;
			// A place that takes several units in one slot (another drawer; a blender that blends
			// a stack in one go) is better served whole: let the item in, and the built-in
			// intake sends the stack once this frame's arrivals are all here.
			return TakesStacks(to, arriving) ? null : to;
		}

		// The game's own question to an inventory: how many of this item does one slot hold?
		// Without an answer, one.
		static bool TakesStacks(GameInventory inventory, GameItem item)
		{
			Func<GameItem, GameInventory, SlotMarker, int> ask = inventory.maxSlotAmountItemFunc;
			if (ask == null || item == null) return false;
			SlotMarker slot = new SlotMarker { item = item, inventory = inventory };
			try
			{
				foreach (Delegate one in ask.GetInvocationList())
				{
					if (((Func<GameItem, GameInventory, SlotMarker, int>)one)(item, inventory, slot) > 1) return true;
				}
			}
			catch (Exception)
			{
			}
			return false;
		}

		// The built-in hopper of a drawer that pairs with the other end, or the item itself.
		public static GameItem End(GameItem item, GameItem other)
		{
			Box box = IsDrawer(item) ? Of(item) : null;
			if (box == null || other == null) return item;
			if (HopperHelper.IsIntake(other) && box.outlet != null) return box.outlet;
			if (HopperHelper.IsOutlet(other) && box.intake != null) return box.intake;
			return item;
		}

		// A drawer dropped on a hopper the player placed. (The other way round is the game's
		// own gesture, with the drawer swapped for its built-in hopper: see LinkPatch.)
		public static bool Links(GameItem source, GameItem target)
		{
			if (!enabled || !IsDrawer(source) || target == null || !HopperHelper.IsHopper(target)) return false;
			if (Holding(target) != null) return false;
			return End(source, target) != source && GeneralHelper.IsItemOwned(source, target);
		}

		static void Link(GameItem source, GameItem target)
		{
			if (HopperHelper.IsIntake(target)) HopperHelper.Link(target, source);
			else HopperHelper.Link(source, target);
			AudioManager.Instance.Play3("scanner_activate");
		}

		// ------------------------------------------------------------------------------
		// The item
		// ------------------------------------------------------------------------------

		public static GameItem Create()
		{
			Box box = new Box();
			box.window = new PixelWindow(true, null, WindowStyle.Machinery);
			box.grid = new GameGridInventory(1, 1).SetMachineryStyle();
			// Hoppers the player holds do not go in: dropped on a drawer they link to it.
			box.grid.EnableTag(HopperHelper.NO_HOPPER_INVENTORY_TAG);
			// The grid goes straight into the window, as in the game's own containers. Wrapped
			// in a layout element it reads as a machine: MachineHelper.GetBodyStorage takes any
			// item whose window holds a GridPixelElement for one and reaches for its second row
			// (the battery slot), which a drawer does not have, and throws. The game's own power
			// code and other mods' menus call that for whatever item is at hand.
			box.window.Attach(box.grid);

			GameItem drawer = ItemDirectory.CreateEmptyItem(ITEM).SetContentWindow(box.window);
			drawer.name = Mod.Text("drawer_name", "");
			drawer.shortDescription = Mod.Text("drawer_desc");
			drawer.unitValue = 0L;
			drawer.EnableTag("IMPORTANT_TAG");
			// A container to the game, but one that may go into storage and other containers.
			drawer.EnableTag("CONTAINER_TAG");
			drawer.EnableTag("NESTABLE_DEVICE_TAG");
			drawer.EnableTag("STORABLE_PACKAGE_TAG");
			// The game's right-click menu: Open shows the stack (for taking part of it out),
			// Unload empties the drawer into the place it lies in and, emptied, removes it.
			drawer.onUnloadChildItemFunc = (self, child) => Unload(box, child);
			drawer.tooltipRichTextFunc = (self, _, __, ___, ____) => Tip.For(box);
			drawer.getItemSpriteModifierForItemFunc = self => Overlays(box);
			drawer.slotSearchPassthroughForItemFunc = (incoming, _, __, self) => Auto.Takes(box, incoming);
			drawer.onSlotAddItemFunc += (self, where, _) => Display(box, where);
			drawer.onSlotRemoveItemFunc += (self, _, __) => Display(box, null);
			box.drawer = drawer;
			every.Add(new WeakReference(box));
			byGrid.Add(box.grid, box);
			byItem.Add(drawer, box);

			GameGridInventory grid = box.grid;
			grid.mayInventoryAddItemFunc += (item, _) => Accepts(box, item);
			grid.maxSlotAmountItemFunc += (item, _, __) => HopperHelper.IsHopper(item) ? 1 : int.MaxValue;
			// Nothing that moves items slot by slot (Unload, sorting, another hopper) can take a
			// built-in hopper out: outside its drawer a linked intake would empty the container
			// it landed in.
			grid.minSlotAmountItemFunc += (item, _, __) => HopperHelper.IsHopper(item) ? 1 : 0;
			grid.onSlotAddItemEndFunc += (item, _, __) => Added(box, item);
			grid.onSlotRemoveItemEndFunc += (item, _, __) => Removed(box, item);
			grid.onSlotChangeAmountItemFunc += (item, _, __) => Changed(box);
			return drawer;
		}

		// Some items draw part of their look on top of their picture, from their own state: a
		// finished wine's quality label. A drawer shows what its item would show.
		static List<ItemSpriteModifier> Overlays(Box box)
		{
			GameItem kind = Stored(box) ?? box.template;
			if (kind == null || Gone(kind) || kind.getItemSpriteModifierForItemFunc == null) return null;
			try { return kind.getItemSpriteModifierForItemFunc(kind); }
			catch (Exception) { return null; }
		}

		static bool Accepts(Box box, GameItem item)
		{
			if (!enabled || item == null || HopperHelper.IsHopper(item)) return false;
			GameItem stored = Stored(box);
			if (stored == item) return true;
			if (!Storable(item)) return false;
			if (stored == null) stored = Kind.Template(box);
			return stored == null || Same(stored, item);
		}

		static void Added(Box box, GameItem item)
		{
			if (HopperHelper.IsHopper(item)) Adopt(box, item);
			else
			{
				Fit(box, item);
				if (!SaveManager.IsDecoding)
				{
					Paid(box, (long)Price(item) * item.unitCount);
					Kind.Remember(box, item);
				}
			}
			Changed(box);
		}

		static void Removed(Box box, GameItem item)
		{
			if (!HopperHelper.IsHopper(item) && item.unitCount > 0 && !SaveManager.IsDecoding)
			{
				Paid(box, -(long)Price(item) * item.unitCount);
				Auto.Released(item);
			}
			// The last one out: what the empty drawer will recognise is this item as it is now,
			// which need not be how the first one came in.
			if (!HopperHelper.IsHopper(item) && !SaveManager.IsDecoding && Stored(box) == null)
			{
				Kind.Forget(box);
				Kind.Remember(box, item, true);
			}
			Changed(box);
		}

		// ------------------------------------------------------------------------------
		// In the display case
		// ------------------------------------------------------------------------------
		//
		// What is in the display case draws customers by type and by value: the game adds up
		// the value of the displayed items per item type. A drawer's value is already that of
		// its contents; while it lies in the display case it also takes on its item's types
		// (the list, and the tags of the same names), so that it counts exactly as that many
		// of the item. Anywhere else it has none: a drawer of seeds is not a seed to a machine.

		static void Display(Box box, GameInventory where)
		{
			GameItem drawer = box.drawer;
			EmporiumEntry store = EmporiumEntry.Instance;
			GameItem stored = (where != null && store != null && where == store.showcaseElement) ? Stored(box) : null;
			List<string> wanted = stored != null ? stored.itemTypes : null;
			if (drawer.itemTypes == null) drawer.itemTypes = new List<string>();
			foreach (string type in drawer.itemTypes)
			{
				if (wanted == null || !wanted.Contains(type)) Mark(drawer, type, false);
			}
			drawer.itemTypes.Clear();
			if (wanted == null) return;
			foreach (string type in wanted)
			{
				drawer.itemTypes.Add(type);
				Mark(drawer, type, true);
			}
		}

		static void Mark(GameItem item, string tag, bool on)
		{
			if (!on && !item.state.dict.ContainsKey(tag)) return;
			item.state.GetTag(tag).SetEnabled(on);
			if (item.modifiedState != item.state) item.modifiedState.GetTag(tag).SetEnabled(on);
		}

		// The stored item of a drawer that lies in the display case, for the two checks below.
		public static IEnumerable<GameItem> Displayed()
		{
			EmporiumEntry store = EmporiumEntry.Instance;
			if (!enabled || store == null || store.showcaseElement == null) yield break;
			foreach (GameItem item in store.showcaseElement.childItems)
			{
				Box box = Of(item);
				GameItem stored = box != null ? Stored(box) : null;
				if (stored != null) yield return stored;
			}
		}

		// ------------------------------------------------------------------------------
		// What the contents were bought for
		// ------------------------------------------------------------------------------
		//
		// The game notes on an item what the player paid for it, shows that in the tooltip and
		// uses it for the profit statistics when the item is sold. Items that differ only in
		// that note share a drawer. The drawer keeps the sum (its own tag, and the game's tag on
		// the drawer, so selling the drawer books the right profit), the stored item carries
		// the average, and so does every item taken out.

		public const string BOUGHT = PlayerStore.BOUGHT_PRICE_TAG;
		public const string BOUGHT_TOTAL = "ITEM_DRAWER_BOUGHT_LONG";

		public static int Price(GameItem item)
		{
			TagState tag;
			return (item.state.dict.TryGetValue(BOUGHT, out tag) && tag != null && tag.valueEnabled) ? tag.valueInt : 0;
		}

		public static void Paid(Box box, long amount)
		{
			if (!box.loaded)
			{
				box.loaded = true;
				TagState tag;
				if (box.drawer.state.dict.TryGetValue(BOUGHT_TOTAL, out tag) && tag != null) box.bought = tag.valueLong;
			}
			box.bought += amount;

			GameItem stored = null;
			int kinds = 0, count = 0;
			foreach (GameItem item in box.grid.childItems)
			{
				if (HopperHelper.IsHopper(item)) continue;
				stored = item;
				kinds++;
				count += item.unitCount;
			}
			if (count < 1 || box.bought < 0L) box.bought = 0L;
			Note(box.drawer, BOUGHT_TOTAL, box.bought, true);
			Note(box.drawer, BOUGHT, Math.Min(box.bought, int.MaxValue), false);
			// With a second stack waiting to be folded in, each still carries its own price.
			if (kinds == 1 && count > 0) Note(stored, BOUGHT, (long)Math.Round((double)box.bought / count), false);
		}

		// Written straight into the tags: a validated write would redraw the grid around the item.
		static void Note(GameItem item, string name, long value, bool wide)
		{
			if (value == 0L && !item.state.dict.ContainsKey(name)) return;
			Note(item.state, name, value, wide);
			if (item.modifiedState != item.state) Note(item.modifiedState, name, value, wide);
		}

		static void Note(TagSystem tags, string name, long value, bool wide)
		{
			TagState tag = tags.GetTag(name);
			tag.Enable();
			if (wide) tag.SetLong(value);
			else tag.SetInt((int)value);
		}

		// The grid is exactly the stored item's size.
		static void Fit(Box box, GameItem item)
		{
			Size(box, item.modifiedShape.globalWidth, item.modifiedShape.globalHeight);
		}

		static void Size(Box box, int width, int height)
		{
			if (box.grid.inventoryShape.width == width && box.grid.inventoryShape.height == height) return;
			box.grid.SetShape(width, height);
			box.window.Validate();
		}

		static void Changed(Box box)
		{
			GameItem stored = Stored(box);
			int count = stored != null ? stored.unitCount : 0;
			if (count > box.count && !grown.Contains(box)) grown.Add(box);
			box.count = count;
			if (!dirty.Contains(box)) dirty.Add(box);
		}

		// Something is destroying the stored item: a recipe, a request, a thief. It gets one.
		public static bool TakeOne(GameItem item)
		{
			if (!enabled || item.unitCount < 2 || SaveManager.IsDecoding || HopperHelper.IsHopper(item)) return false;
			Box box = Holding(item);
			if (box == null || Gone(box.drawer)) return false;
			item.SetAmount(item.unitCount - 1);
			Paid(box, -Price(item));
			Changed(box);
			return true;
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
				if (box.lookedTitle != title)
				{
					box.lookedTitle = title;
					box.window.SetTitle(title);
				}
				if (box.intake != null && GeneralHelper.GetCustomName(box.intake) != title) GeneralHelper.SetCustomName(box.intake, title);
				if (box.outlet != null && GeneralHelper.GetCustomName(box.outlet) != title) GeneralHelper.SetCustomName(box.outlet, title);
			}
			// The drawer's own name, which the sale screen and every other list of names shows:
			// the item and how many, as "fabric x250". An empty drawer keeps its item's name.
			string shown = stored != null ? stored.name : box.lookedName;
			if (shown != null)
			{
				string name = Mod.Text("drawer_count", shown, box.count);
				if (drawer.name != name) drawer.name = name;
			}
			bool redraw = drawer.customText != text;
			drawer.customText = text;
			// The picture follows the item: a wine that finishes fermenting in the drawer gets
			// its new bottle. (The outline is left as it is; a drawer does not change size in
			// place.) The redraw also refreshes what the item draws on top of its picture.
			if (stored != null)
			{
				if (drawer.spritePath != stored.spritePath || drawer.spriteAtlasPath != stored.spriteAtlasPath)
				{
					drawer.SetSprite(stored.spriteAtlasPath, stored.spritePath);
					redraw = true;
				}
				if (box.lookedName != stored.name || box.lookedSprite != stored.spritePath) redraw = true;
				box.lookedName = stored.name;
				box.lookedSprite = stored.spritePath;
			}
			if (redraw) drawer.Validate();
		}

		// An item can change while it lies in a drawer without anything moving: fermentation
		// ends, a night passes. Nothing tells the drawer, so once a day, when the night's work
		// is done and again when the player wakes, every drawer is looked at again.
		public static void LookOver()
		{
			for (int i = every.Count - 1; i >= 0; i--)
			{
				Box box = every[i].Target as Box;
				if (box == null || Gone(box.drawer)) every.RemoveAt(i);
				else Recheck(box);
			}
		}

		// ------------------------------------------------------------------------------
		// What can be stored, and when two items are the same
		// ------------------------------------------------------------------------------

		public static bool Storable(GameItem item)
		{
			return Refusal(item) == null;
		}

		// Why an item cannot go into a drawer, or null if it can.
		static string Refusal(GameItem item)
		{
			if (item == null || string.IsNullOrEmpty(item.identifier) || item.identifier == ITEM) return "no id";
			if (item is GameCharacterItem || HopperHelper.IsHopper(item)) return "kind";
			if (!GeneralHelper.IsItemOwned(item)) return "not owned";
			// Animals, fish and eggs live: they eat, age, breed and die one by one.
			if (item.IsTag("ANIMAL_ITEM_TAG") || item.IsTag("FISH_ROE_TAG") || AquacultureHelper.IsFish(item)) return "alive";
			// Liquid containers keep their contents in tags and are refilled in place.
			// By the game's own flag, which it takes off a bottle once wine is fermenting in it:
			// a finished wine is goods, not a container, though it keeps its capacity tag.
			if (item.IsTag("LIQUID_CONTAINER_TAG")) return "liquid container";
			// Nothing that holds other things: containers, machines, weapons with parts.
			if (item.contentWindow != null || GraphUtils.FindChildrenType<GameInventory>(item).Count > 0) return "has an inventory";
			return null;
		}

		static readonly System.Text.StringBuilder text = new System.Text.StringBuilder();

		// The stand-in of an empty drawer is built from the item's id and has a new item's
		// features; what it stands for had these.
		static readonly ConditionalWeakTable<GameItem, string> standIn = new ConditionalWeakTable<GameItem, string>();

		public static void StandsFor(GameItem template, string features)
		{
			if (features != null) standIn.Add(template, features);
		}

		// Which of an item's price modifiers are part of what the item is. No list of names: the
		// game marks every modifier twice, with a type and with the stage of the price it acts
		// on, and whoever adds a modifier (a mod too) sets both.
		//   stage Innate: a property of the item (durability, taste, purity, wine quality,
		//     genuine or counterfeit, chilled). Market and Final are the market's and the deal's:
		//     events, retail and contraband mark-ups, discounts, bargaining.
		//   type Normale or Special: stays. The other types are the ones the game itself takes
		//     off again when the item leaves the counter or the customer leaves.
		// Of the game's 83 modifiers, 23 pass both tests; a modifier with neither field set
		// passes, so that something unknown keeps two items apart rather than merging them.
		static bool Lasting(ItemFeature feature)
		{
			if (feature == null) return false;
			if (feature.featureType != ItemFeature.FeatureType.Normale && feature.featureType != ItemFeature.FeatureType.Special) return false;
			return feature.GetValueStage() == ItemFeature.ValueStage.Innate;
		}

		// An item's price modifiers (durability, taste, quality, purity and the like) as text:
		// equal text, equal modifiers.
		public static string Features(GameItem item)
		{
			string known;
			if (standIn.TryGetValue(item, out known)) return known;
			if (item.itemFeatures == null || item.itemFeatures.Count == 0) return "";
			List<string> parts = new List<string>();
			foreach (ItemFeature feature in item.itemFeatures)
			{
				if (!Lasting(feature)) continue;
				text.Length = 0;
				text.Append(feature.identifier).Append('/').Append(feature.category).Append('/').Append((int)feature.featureType)
					.Append('/').Append((int)feature.valueStage).Append('/').Append(feature.IsExposed() ? 1 : 0)
					.Append(feature.IsInitiallyShown() ? 1 : 0).Append(feature.isExposing ? 1 : 0).Append(feature.useCondition ? 1 : 0)
					.Append(feature.isDisabled ? 1 : 0).Append(feature.isPublicHidden ? 1 : 0).Append(feature.isExposable ? 1 : 0)
					.Append(feature.isFeatureMatch ? 1 : 0).Append(feature.IsFeatureDiscovered() ? 1 : 0)
					.Append('/').Append(feature.customIntValue1).Append('/').Append(feature.GetToolNeeded());
				if (!feature.useCondition) text.Append('/').Append(feature.GetActualValueModifier()).Append('/').Append(feature.GetFakeValueModifier());
				Condition(feature.realCondition);
				Condition(feature.fakeCondition);
				parts.Add(text.ToString());
			}
			parts.Sort(string.CompareOrdinal);
			return string.Join(";", parts.ToArray());
		}

		static void Condition(ItemCondition condition)
		{
			if (condition == null) { text.Append("/-"); return; }
			text.Append('/').Append(condition.identifier).Append(':').Append(condition.modValue).Append(':').Append(condition.customValue);
		}

		// One line per kind of item and reason, for when a pair that looks identical is refused.
		static readonly HashSet<string> told = new HashSet<string>();

		static void Tell(GameItem item, string reason)
		{
			if (told.Add(item.identifier + ": " + reason)) Mod.log.Log(item.identifier + " not paired: " + reason);
		}

		// Identical: everything the game saves for an item is equal, its own ids aside.
		// Shape aside: version 0.1.0 took items out of a drawer with the wrong shape, and such an
		// item is put right by going back into a drawer of its kind.
		public static bool Same(GameItem a, GameItem b)
		{
			return Difference(a, b, false) == null;
		}

		// What tells two items apart, or null if nothing does.
		static string Difference(GameItem a, GameItem b, bool shape)
		{
			what = null;
			if (a == null || b == null || a == b) return "same object";
			if (a.identifier != b.identifier) return "id";
			if (a.unitValue != b.unitValue || a.unitBaseValue != b.unitBaseValue) return Differs("value", a.unitValue.ToString(), b.unitValue.ToString(), "value");
			if (a.lateUnitValue != b.lateUnitValue || a.backupUnitValue != b.backupUnitValue) return Differs("value", a.lateUnitValue.ToString(), b.lateUnitValue.ToString(), "late value");
			if (a.name != b.name || a.spritePath != b.spritePath || a.spriteAtlasPath != b.spriteAtlasPath) return Differs("name", null, null, "name or sprite");
			if (a.shortDescription != b.shortDescription || a.flavorText != b.flavorText) return Differs("description", null, null, "description");
			if (shape && (a.shape.width != b.shape.width || a.shape.height != b.shape.height)) return Differs("shape", null, null, "shape");
			if ((a.itemFeatures != null && a.itemFeatures.Count > 0) || (b.itemFeatures != null && b.itemFeatures.Count > 0))
			{
				string mine = Features(a), other = Features(b);
				if (mine != other) return Differs("features", Modifiers(a), Modifiers(b), "features [" + mine + "] against [" + other + "]");
			}
			if (a.itemTypes.Count != b.itemTypes.Count) return Differs("types", null, null, "types");
			foreach (string type in a.itemTypes)
			{
				if (!b.itemTypes.Contains(type)) return Differs("types", null, null, "types");
			}
			return Uncovered(a.state, b.state, false) ?? Uncovered(b.state, a.state, true);
		}

		// What the last Difference found, for telling the player: the kind of difference, the
		// tag's name if it was a tag, and the two values in the order the items were given.
		static string what, whatTag, whatA, whatB;

		static string Differs(string kind, string a, string b, string log)
		{
			what = kind;
			whatTag = null;
			whatA = a;
			whatB = b;
			return log;
		}

		// An item's lasting modifiers, short enough for a tooltip.
		static string Modifiers(GameItem item)
		{
			List<string> parts = new List<string>();
			if (item.itemFeatures != null)
			{
				foreach (ItemFeature feature in item.itemFeatures)
				{
					if (!Lasting(feature)) continue;
					ItemCondition condition = feature.useCondition ? (feature.IsExposed() ? feature.realCondition : feature.fakeCondition) : null;
					parts.Add(Label(feature) + " " + (condition != null ? (string.IsNullOrEmpty(condition.display) ? condition.identifier : condition.display) : feature.GetActualValueModifier().ToString("+0;-0") + "%"));
				}
			}
			return parts.Count > 0 ? string.Join(", ", parts.ToArray()) : null;
		}

		// A modifier's name as the game's own tooltips show it, in the player's language; its
		// internal id when it has none.
		static string Label(ItemFeature feature)
		{
			string shown = null;
			try { shown = LocHelper.RelocalizeIfMissing(feature.GetBaseCurrentDisplay()); }
			catch (Exception) { }
			if (shown != null) shown = shown.Trim().TrimEnd(':', '：').Trim();
			return string.IsNullOrEmpty(shown) ? feature.identifier : shown;
		}

		// A tag's value, short: the numbers and text it holds, "0" for one that is only switched on.
		static string Short(TagState tag)
		{
			List<string> parts = new List<string>();
			if (tag.valueInt != 0) parts.Add(tag.valueInt.ToString());
			if (tag.valueLong != 0L) parts.Add(tag.valueLong.ToString());
			if (tag.valueFloat != 0f) parts.Add(tag.valueFloat.ToString());
			if (tag.valueDouble != 0.0) parts.Add(tag.valueDouble.ToString());
			if (tag.valueBool) parts.Add("true");
			if (!string.IsNullOrEmpty(tag.GetString())) parts.Add(tag.GetString());
			if (parts.Count == 0) return tag.valueEnabled ? "0" : null;
			return string.Join(" ", parts.ToArray());
		}

		// Why this item will not go with that one, in the player's language; null when it would
		// (or when the two are not even the same kind of thing, which needs no explaining).
		public static string WhyNot(GameItem dragged, GameItem hovered)
		{
			if (!enabled || dragged == null || hovered == null || dragged == hovered) return null;
			if (IsDrawer(dragged) || Inert(dragged)) return null;
			GameItem kind;
			bool pairing = false;
			Box box = Of(hovered);
			if (box != null) kind = Stored(box) ?? Kind.Template(box);
			else if (Inert(hovered)) kind = hovered;
			else
			{
				if (hovered.unitCount != 1 || dragged.unitCount != 1 || !(hovered.parentInventory is GameGridInventory)) return null;
				kind = hovered;
				pairing = true;
			}
			if (kind == null || kind.identifier != dragged.identifier) return null;

			string refusal = Refusal(dragged) ?? (pairing ? Refusal(kind) : null);
			if (refusal != null)
			{
				if (refusal == "not owned") return Mod.Text("why_owned");
				if (refusal == "alive") return Mod.Text("why_alive");
				if (refusal == "liquid container") return Mod.Text("why_liquid");
				if (refusal == "has an inventory") return Mod.Text("why_inventory");
				if (refusal == "kind") return Mod.Text("why_kind");
				return null;
			}
			if (Difference(dragged, kind, pairing) == null || what == null) return null;
			string none = Mod.Text("why_none");
			switch (what)
			{
				case "value": return Mod.Text("why_value", whatA, whatB);
				case "name": return Mod.Text("why_name");
				case "description": return Mod.Text("why_description");
				case "shape": return Mod.Text("why_shape");
				case "types": return Mod.Text("why_types");
				case "features": return Mod.Text("why_features", whatA ?? none, whatB ?? none);
				case "tag": return Mod.Text("why_tag", whatTag, whatA ?? none, whatB ?? none);
			}
			return null;
		}

		// The first tag of one that says something the other does not, or null.
		static string Uncovered(TagSystem one, TagSystem other, bool swapped)
		{
			foreach (KeyValuePair<string, TagState> pair in one.dict)
			{
				TagState tag = pair.Value;
				if (tag == null || pair.Key == BOUGHT) continue;
				bool value = Value(pair.Key);
				if (!Says(tag, value)) continue;
				TagState match;
				if (!other.dict.TryGetValue(pair.Key, out match) || match == null)
				{
					Differs("tag", swapped ? null : Short(tag), swapped ? Short(tag) : null, null);
					whatTag = pair.Key;
					return "tag " + pair.Key + " (" + Value(tag) + " against none)";
				}
				if ((!value && tag.valueEnabled != match.valueEnabled) || tag.valueInt != match.valueInt || tag.valueLong != match.valueLong
					|| !Close(tag.valueFloat, match.valueFloat) || !Close(tag.valueDouble, match.valueDouble) || tag.valueBool != match.valueBool
					|| (tag.GetString() ?? "") != (match.GetString() ?? ""))
				{
					Differs("tag", Short(swapped ? match : tag), Short(swapped ? tag : match), null);
					whatTag = pair.Key;
					return "tag " + pair.Key + " (" + Value(tag) + " against " + Value(match) + ")";
				}
			}
			return null;
		}

		static string Value(TagState tag)
		{
			return (tag.valueEnabled ? "on" : "off") + " " + tag.valueInt + " " + tag.valueLong + " " + tag.valueFloat + " " + tag.valueDouble + " " + (tag.valueBool ? "true" : "false") + " '" + tag.GetString() + "'";
		}

		// One number from everything Difference compares: items that are the same have the same
		// number. Fractions go in rounded to two places, a hundred times coarser than the
		// tolerance they are compared with, so two that count as equal almost always round
		// alike; the rare pair that straddles a rounding step is simply not found as a twin.
		public static int Number(GameItem item)
		{
			unchecked
			{
				int number = item.identifier.GetHashCode();
				number = number * 31 + item.unitValue.GetHashCode();
				number = number * 31 + item.unitBaseValue.GetHashCode();
				number = number * 31 + item.lateUnitValue.GetHashCode();
				number = number * 31 + item.backupUnitValue.GetHashCode();
				number = number * 31 + (item.name ?? "").GetHashCode();
				number = number * 31 + (item.spritePath ?? "").GetHashCode();
				number = number * 31 + (item.spriteAtlasPath ?? "").GetHashCode();
				number = number * 31 + (item.shortDescription ?? "").GetHashCode();
				number = number * 31 + (item.flavorText ?? "").GetHashCode();
				number = number * 31 + item.shape.width * 64 + item.shape.height;
				int types = item.itemTypes.Count;
				foreach (string type in item.itemTypes) types += type.GetHashCode();
				number = number * 31 + types;
				int tags = 0;
				foreach (KeyValuePair<string, TagState> pair in item.state.dict)
				{
					TagState tag = pair.Value;
					if (tag == null || pair.Key == BOUGHT) continue;
					bool value = Value(pair.Key);
					if (!Says(tag, value)) continue;
					int one = pair.Key.GetHashCode();
					one = one * 31 + (value ? 0 : (tag.valueEnabled ? 1 : 2));
					one = one * 31 + tag.valueInt;
					one = one * 31 + tag.valueLong.GetHashCode();
					one = one * 31 + Math.Round((double)tag.valueFloat, 2).GetHashCode();
					one = one * 31 + Math.Round(tag.valueDouble, 2).GetHashCode();
					one = one * 31 + (tag.valueBool ? 1 : 0);
					one = one * 31 + (tag.GetString() ?? "").GetHashCode();
					tags += one;
				}
				number = number * 31 + tags;
				string features = (item.itemFeatures != null && item.itemFeatures.Count > 0) ? Features(item) : "";
				return number * 31 + features.GetHashCode();
			}
		}

		// A tag is a switch and a set of values in one. The game names the ones that are there
		// for their value by its type (…_INT, …_STRING and so on) and reads them through
		// GetTagReadonly, which gives the same zero for a tag that was never written as for one
		// that was written with zero. So for those only the values count: one that is merely
		// switched on (a scratch value set to 0 at some point, as on a module node that was
		// once evaluated) says nothing. For every other tag the switch is the content.
		static bool Value(string name)
		{
			return name.EndsWith("_INT") || name.EndsWith("_LONG") || name.EndsWith("_FLOAT") || name.EndsWith("_DOUBLE") || name.EndsWith("_STRING") || name.EndsWith("_BOOL");
		}

		static bool Says(TagState tag, bool value)
		{
			return (tag.valueEnabled && !value) || tag.valueInt != 0 || tag.valueLong != 0L || !Close(tag.valueFloat, 0.0)
				|| !Close(tag.valueDouble, 0.0) || tag.valueBool || !string.IsNullOrEmpty(tag.GetString());
		}

		// Fractions drift: a bottle's temperature settles towards the room's and never quite
		// gets there. Two that are within a ten-thousandth count as the same.
		const double TOLERANCE = 0.0001;

		static bool Close(double a, double b)
		{
			return a == b || Math.Abs(a - b) <= TOLERANCE;
		}

		// A field-for-field copy of an object: the game's feature class keeps half of itself private.
		static readonly Func<object, object> shallow = (Func<object, object>)Delegate.CreateDelegate(typeof(Func<object, object>), AccessTools.Method(typeof(object), "MemberwiseClone"));

		// A split builds a fresh item from the id. Make it the stored item's twin.
		public static void Copy(GameItem from, GameItem to)
		{
			// Tag by tag. The game's TagSystem.Clone copies the list and leaves both lists pointing
			// at the same tags, so that a change to one item (sold: no longer owned; used: less
			// durable) would change the stack it came from and everything else taken from it.
			TagSystem state = new TagSystem();
			foreach (KeyValuePair<string, TagState> pair in from.state.dict)
			{
				state.dict[pair.Key] = pair.Value != null ? pair.Value.Clone() : null;
			}
			to.state = state;
			// An item's own two lists do share their tags, as in the game.
			to.modifiedState = state.Clone();
			to.name = from.name;
			to.shortDescription = from.shortDescription;
			to.flavorText = from.flavorText;
			to.unitValue = from.unitValue;
			to.unitBaseValue = from.unitBaseValue;
			to.lateUnitValue = from.lateUnitValue;
			to.backupUnitValue = from.backupUnitValue;
			to.itemTypes = new List<string>(from.itemTypes);
			// The modifiers too, each a copy of its own: a harvested plant's taste, say, is not
			// what a new item of that id is built with.
			if (to.itemFeatures == null) to.itemFeatures = new List<ItemFeature>();
			to.itemFeatures.Clear();
			if (from.itemFeatures != null)
			{
				foreach (ItemFeature feature in from.itemFeatures)
				{
					if (!Lasting(feature)) continue;
					ItemFeature copy = (ItemFeature)shallow(feature);
					if (copy.fakeCondition != null) copy.fakeCondition = (ItemCondition)shallow(copy.fakeCondition);
					if (copy.realCondition != null) copy.realCondition = (ItemCondition)shallow(copy.realCondition);
					copy.parentItemUniqueId = to.GetUniqueID();
					to.itemFeatures.Add(copy);
				}
			}
			// Sized variants (a large dream cap) share an id and differ in sprite and shape.
			// The slot the copy goes to was measured with the stored item's shape.
			to.shape = from.shape.Clone();
			to.modifiedShape = from.modifiedShape.Clone();
			if (to.spritePath != from.spritePath || to.spriteAtlasPath != from.spriteAtlasPath) to.SetSprite(from.spriteAtlasPath, from.spritePath);
			Loaded(to);
		}

		// A fresh item with saved state put on it is what the game has after loading a save,
		// and there it lets the item finish itself: a wine bottle that finds itself fermented
		// drops its ingredient window and becomes a drink. The same hook, for the same reason.
		public static void Loaded(GameItem item)
		{
			if (item.onLoaded == null) return;
			try { item.onLoaded(item); }
			catch (Exception e) { Mod.log.Error("loaded " + item.identifier + ": " + e); }
		}

		// ------------------------------------------------------------------------------
		// Making a drawer out of two identical items
		// ------------------------------------------------------------------------------

		// Set by the game's "may this be used on that" question, read by its answer.
		static GameItem askedSource, askedTarget;

		public static bool Pairs(GameItem source, GameItem target)
		{
			if (!enabled || source == null || target == null || source == target) return false;
			if (source.identifier != target.identifier) return false;
			if (source.unitCount != 1 || target.unitCount != 1) return false;
			if (source.parentInventory == null || !(target.parentInventory is GameGridInventory)) return false;
			if (Holding(source) != null || Holding(target) != null) return false;
			if (IsDrawer(source) || HopperHelper.IsHopper(source)) return false;
			string reason = Refusal(source) ?? Refusal(target) ?? Difference(source, target, true);
			if (reason == null) return true;
			Tell(source, reason);
			return false;
		}

		// A drawer dropped on a drawer of the same item empties into it.
		public static bool Merges(GameItem source, GameItem target)
		{
			if (!enabled || source == target || !IsDrawer(source) || !IsDrawer(target)) return false;
			Box from = Of(source), into = Of(target);
			if (from == null || into == null) return false;
			// The other drawer may be an empty one that is kept for its links: then what it
			// remembers of its item is what counts.
			GameItem moved = Stored(from), kept = Stored(into) ?? Kind.Template(into);
			return moved != null && kept != null && Same(kept, moved);
		}

		static void Merge(GameItem source, GameItem target)
		{
			GameItem moved = Stored(Of(source));
			// Onto the stack there, or into the empty drawer. The emptied drawer goes in Tidy.
			GraphUtils.TryAcceptAll(target, moved);
			AudioManager.Instance.TryPlayOne(moved.soundDragEnd, moved.soundDragStart);
		}

		// A drawer dropped on something that takes what is in it but not the drawer: a stack of
		// seeds on a hydroponics bay, of fillerweed on a blender. As much as fits goes in.
		public static bool Feeds(GameItem source, GameItem target)
		{
			if (!enabled || source == target || target == null || IsDrawer(target) || HopperHelper.IsHopper(target)) return false;
			Box box = Of(source);
			GameItem stored = box != null ? Stored(box) : null;
			if (stored == null || Holding(target) != null) return false;
			return GeneralHelper.MayPlayerInsertInto(target) && !target.MayHaveValidInventorySlot(source) && target.MayHaveValidInventorySlot(stored);
		}

		// The same for a drop on an open grid. True if anything went in.
		public static bool Feed(GameItem source, GameInventory target)
		{
			Box box = enabled ? Of(source) : null;
			GameItem stored = box != null ? Stored(box) : null;
			if (stored == null || target == null || Of(target) != null) return false;
			if (target.MayHaveValidInventorySlot(source) || !target.MayHaveValidInventorySlot(stored)) return false;
			int before = stored.unitCount;
			GraphUtils.TryAcceptAll(target, stored);
			return Gone(stored) || stored.parentInventory != box.grid || stored.unitCount < before;
		}

		// A drawer dropped on a loose item of its kind takes it in (the drawer stays where it was).
		public static bool Absorbs(GameItem source, GameItem target)
		{
			if (!enabled || source == target || target == null || IsDrawer(target) || Holding(target) != null) return false;
			Box box = Of(source);
			if (box == null || target.unitCount != 1) return false;
			GameItem kind = Stored(box) ?? Kind.Template(box);
			return kind != null && kind.identifier == target.identifier && Storable(target) && Same(kind, target);
		}

		public static void Use(GameItem source, GameItem target)
		{
			if (Absorbs(source, target))
			{
				Ask(null, null, false);
				GraphUtils.TryAcceptAll(source, target);
				AudioManager.Instance.TryPlayOne(target.soundDragEnd, target.soundDragStart);
			}
			else if (Feeds(source, target))
			{
				Ask(null, null, false);
				GameItem stored = Stored(Of(source));
				GraphUtils.TryAcceptAll(target, stored);
				AudioManager.Instance.TryPlayOne(stored.soundDragEnd, stored.soundDragStart);
			}
			else if (Links(source, target))
			{
				Ask(null, null, false);
				Link(source, target);
			}
			else if (Merges(source, target))
			{
				Ask(null, null, false);
				Merge(source, target);
			}
			else Make(source, target);
		}

		public static void Ask(GameItem source, GameItem target, bool pairs)
		{
			askedSource = pairs ? source : null;
			askedTarget = pairs ? target : null;
		}

		public static bool Asked(GameItem source, GameItem target)
		{
			return source != null && askedSource == source && askedTarget == target;
		}

		public static void Make(GameItem source, GameItem target, bool quiet = false)
		{
			Ask(null, null, false);
			if (!Pairs(source, target)) return;
			GameGridInventory home = (GameGridInventory)target.parentInventory;
			GridShape place = target.modifiedShape.Clone();
			GridShape shape = target.shape.Clone();

			GameItem drawer = DirectoryMaster.Item(ITEM);
			Box box = Of(drawer);
			if (box == null || !home.MayHaveValidInventorySlot(drawer))
			{
				drawer.Destroy();
				return;
			}
			drawer.SetSprite(target.spriteAtlasPath, target.spritePath);
			Size(box, shape.width, shape.height);

			GraphUtils.TryAcceptAll(box.grid, target);
			if (target.parentInventory != box.grid)
			{
				// Put it back where it was.
				if (target.parentInventory == null)
				{
					target.modifiedShape = place;
					home.UncheckedAccept(target);
				}
				drawer.Destroy();
				return;
			}

			drawer.shape = shape;
			drawer.modifiedShape = place;
			home.UncheckedAccept(drawer);
			GraphUtils.TryAcceptAll(drawer, source);
			if (!quiet) AudioManager.Instance.TryPlayOne(target.soundDragEnd, target.soundDragStart);
		}

		// ------------------------------------------------------------------------------
		// Splitting: part of the stack dragged out of the drawer's window
		// ------------------------------------------------------------------------------
		//
		// The game's own keys choose how much is dragged: Alt one, Shift half, neither all of it.
		// Dropped on a grid, the game would set down a single unit whatever was dragged. One
		// unit still does that. Half becomes a drawer of its own at that spot. All of it is
		// unpacked into that grid as loose items.
		// True if the drop was dealt with here, done or not.
		// Alt or Shift held when a drawer itself is picked up: the drag carries one item, or half,
		// out of it, and the drawer stays where it is. Decided at the start of the drag, as the
		// game does for its own stacks, and carried out at the drop.
		public static GameItem partialOf;
		public static int partialCount;

		public static void Picked(GameItemElement dragged)
		{
			partialOf = null;
			partialCount = 0;
			if (!enabled || !Soft.drops || !Auto.Direct || !IsDrawer(dragged)) return;
			bool one = Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt);
			bool half = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
			if (!one && !half) return;
			Box box = Of(dragged);
			GameItem stored = box != null ? Stored(box) : null;
			if (stored == null) return;
			partialOf = dragged;
			partialCount = one ? 1 : Math.Max(1, (stored.unitCount + 1) / 2);
			// Redraw the two counts: what stays in the cell, what is on the mouse.
			dragged.UpdateFakeReal(1);
		}

		// The drop of such a drag. Afterwards the game's own drop finds nothing left to do.
		public static void Dropped(GameItemElement dragged, GameItem onItem, GameInventory onInventory, bool cancelled)
		{
			int count = partialCount;
			partialOf = null;
			partialCount = 0;
			Box box = Of(dragged);
			GameItem stored = box != null ? Stored(box) : null;
			if (cancelled || stored == null) return;
			count = Math.Min(count, stored.MaxNumRemove());
			if (count < 1) return;
			if (onItem != null && onItem != dragged)
			{
				// Whatever takes the item: a machine, a container, another drawer of the kind.
				if (GeneralHelper.MayPlayerInsertInto(onItem) && onItem.MayHaveValidInventorySlot(stored)) GraphUtils.TryAcceptAll(onItem, stored, count);
				return;
			}
			GameGridInventory grid = onInventory as GameGridInventory;
			if (grid == null || !GeneralHelper.MayPlayerInsertInto(grid)) return;
			if (count >= 2 && count < stored.unitCount && Of(grid) == null)
			{
				Drop(stored as GameItemElement, count, grid, dragged);
				return;
			}
			SlotMarker slot = grid.TryInventorySlot(stored, 1, dragged.GetFakeRotatorCenteredPosition(), dragged.tempShape, stored.modifiedState);
			if (slot != null && slot.IsValid()) slot.TryAcceptOnce(1);
		}

		// where: the element that is on the mouse, when that is not the item itself.
		public static bool Drop(GameItemElement item, int count, GameInventory target, GameItemElement where = null)
		{
			if (where == null) where = item;
			if (!enabled || item == null || count < 2 || !Inert(item)) return false;
			GameGridInventory grid = target as GameGridInventory;
			if (grid == null || Of(grid) != null) return false;
			Box from = Holding(item);
			count = Math.Min(count, item.MaxNumRemove());
			if (count < 2) return false;

			SlotMarker slot = grid.TryInventorySlot(item, count, where.GetFakeRotatorCenteredPosition(), where.tempShape, item.modifiedState);
			if (slot == null || !slot.IsValid() || slot.itemGridShape == null) return true;

			if (count >= item.unitCount)
			{
				// Everything: unpack. One where it was dropped, the rest wherever there is room
				// in that grid; what does not fit stays in the drawer.
				slot.TryAcceptOnce(1);
				Auto.releasing = true;
				try { if (item.parentInventory == from.grid) GraphUtils.TryAcceptAll(grid, item); }
				finally { Auto.releasing = false; }
				return true;
			}

			GameItem drawer = DirectoryMaster.Item(ITEM);
			Box box = Of(drawer);
			if (box == null || !grid.MayHaveValidInventorySlot(drawer))
			{
				drawer.Destroy();
				return true;
			}
			GameItem part = item.GetSplitItem(count);
			drawer.SetSprite(item.spriteAtlasPath, item.spritePath);
			Size(box, item.shape.width, item.shape.height);
			GraphUtils.TryAcceptAll(box.grid, part);
			if (part.parentInventory != box.grid)
			{
				SlotMarker.StackItemUnchecked(part, item, part.unitCount);
				drawer.Destroy();
				return true;
			}
			drawer.shape = item.shape.Clone();
			drawer.modifiedShape = new GridShapeBuilder(item.modifiedShape).SetTransform(slot.itemGridShape);
			grid.UncheckedAccept(drawer);
			return true;
		}

		// ------------------------------------------------------------------------------
		// Taking everything out again
		// ------------------------------------------------------------------------------

		// The game's Unload, for each item in the drawer's window.
		static void Unload(Box box, GameItem child)
		{
			// The contents go out, and a drawer that the player has emptied this way goes too,
			// links and all (one that a hopper drains stays). An empty one has only its hoppers
			// for the game to hand over: that is the way to remove a drawer kept for its links.
			if (!enabled) return;
			box.closing = true;
			if (HopperHelper.IsHopper(child))
			{
				Recheck(box);
				return;
			}
			GameInventory home = box.drawer.parentInventory;
			if (home == null) return;
			// One call: the forty-slot limit is lifted for stacks leaving a drawer (FortyPatch).
			Auto.releasing = true;
			try { GraphUtils.TryAcceptAll(home, child); }
			finally { Auto.releasing = false; }
		}

		// ------------------------------------------------------------------------------
		// After the move
		// ------------------------------------------------------------------------------

		public static void Spent(GameItem item)
		{
			if (!spent.Contains(item)) spent.Add(item);
		}

		public static void Tidy()
		{
			if (SaveManager.IsDecoding) return;
			Auto.Run();
			if (dirty.Count == 0 && spent.Count == 0 && grown.Count == 0) return;

			Box[] boxes = dirty.ToArray();
			dirty.Clear();
			foreach (Box box in boxes)
			{
				try { Settle(box); }
				catch (Exception e) { Mod.log.Error("settle: " + e); }
			}

			Box[] fed = grown.ToArray();
			grown.Clear();
			foreach (Box box in fed)
			{
				if (Gone(box.drawer)) continue;
				foreach (GameItem hopper in new List<GameItem>(box.grid.childItems))
				{
					if (hopper == box.intake && Auto.Forward) HopperHelper.RunAndRecord(hopper);
				}
			}

			GameItem[] leftovers = spent.ToArray();
			spent.Clear();
			foreach (GameItem item in leftovers)
			{
				if (item.unitCount < 1 && item.parentInventory == null && !Gone(item)) item.Destroy();
			}
		}

		public static bool Gone(GameItem item)
		{
			return item == null || (item is GameItemElement && ((GameItemElement)item).IsDestroyed());
		}

		static void Settle(Box box)
		{
			if (Gone(box.drawer)) return;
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
			if (extra != null)
			{
				GameInventory home = box.drawer.parentInventory;
				foreach (GameItem item in extra)
				{
					// An identical item that came in beside the stack instead of onto it.
					if (Same(keep, item)) { SlotMarker.StackItemUnchecked(item, keep, item.unitCount); continue; }
					// Anything else was put here by the game itself (it never asks the drawer):
					// what an item turned into, say. It goes next to the drawer.
					Mod.log.Warning(item.identifier + " turned up in a drawer of " + keep.identifier + ", moved out");
					if (home != null) GraphUtils.TryAcceptAll(home, item);
					if (item.parentInventory == box.grid) GraphUtils.EmporiumTryAdd(item);
				}
			}
			box.count = keep != null ? keep.unitCount : 0;
			Display(box, box.drawer.parentInventory);
			if (keep != null)
			{
				// Not everything fitted outside: it stays a drawer.
				box.closing = false;
				Kind.Forget(box);
				Equip(box);
				Show(box, keep);
				return;
			}

			// Empty. A linked drawer stays, so that what feeds it still has somewhere to send
			// and what it feeds is fed again later; it remembers its item (see Kind).
			if (!box.closing && Kind.Known(box) && Linked(box))
			{
				Show(box, null);
				return;
			}
			// Otherwise a drawer is nothing without its item. Its hoppers go with it.
			Kind.Forget(box);
			box.drawer.Destroy();
		}
	}

	// What an empty drawer holds: enough of the item it was made for to recognise the next one.
	//
	// While there is a stored item, that item is the reference. When the last one leaves a
	// linked drawer, nothing of it is left in the game's item tree (on purpose: an item lying
	// in an empty drawer would be found by everything that looks for items, and sold or used).
	// So the first item to enter writes itself down in a tag of the drawer, in the fields the
	// game saves for an item, and an empty drawer builds a stand-in from that when it has to
	// compare. The stand-in belongs to no inventory, is never shown and never saved.
	internal static class Kind
	{
		public const string TAG = "ITEM_DRAWER_KIND_STRING";

		static readonly System.Globalization.CultureInfo plain = System.Globalization.CultureInfo.InvariantCulture;

		public static bool Known(Box box)
		{
			return !string.IsNullOrEmpty(Read(box.drawer));
		}

		static string Read(GameItem drawer)
		{
			TagState tag;
			return (drawer.state.dict.TryGetValue(TAG, out tag) && tag != null) ? tag.GetString() : null;
		}

		public static void Remember(Box box, GameItem item, bool again = false)
		{
			if (!again && Known(box)) return;
			string data = Pack(item);
			Write(box.drawer.state, data);
			if (box.drawer.modifiedState != box.drawer.state) Write(box.drawer.modifiedState, data);
		}

		static void Write(TagSystem tags, string data)
		{
			TagState tag = tags.GetTag(TAG);
			tag.Enable();
			tag.valueString = data;
		}

		public static GameItem Template(Box box)
		{
			if (box.template != null && !Drawer.Gone(box.template)) return box.template;
			box.template = null;
			string data = Read(box.drawer);
			if (string.IsNullOrEmpty(data)) return null;
			try
			{
				box.template = Unpack(data, box.drawer);
			}
			catch (Exception e)
			{
				Mod.log.Error("kind: " + e);
			}
			return box.template;
		}

		public static void Forget(Box box)
		{
			if (box.template != null && !Drawer.Gone(box.template)) box.template.Destroy();
			box.template = null;
		}

		static void Put(System.Text.StringBuilder to, string value)
		{
			if (value == null) to.Append("-1:");
			else to.Append(value.Length).Append(':').Append(value);
		}

		static string Take(string data, ref int at)
		{
			int colon = data.IndexOf(':', at);
			int length = int.Parse(data.Substring(at, colon - at), plain);
			at = colon + 1;
			if (length < 0) return null;
			string value = data.Substring(at, length);
			at += length;
			return value;
		}

		static string Pack(GameItem item)
		{
			System.Text.StringBuilder to = new System.Text.StringBuilder();
			Put(to, "1");
			Put(to, item.identifier);
			Put(to, item.name);
			Put(to, item.shortDescription);
			Put(to, item.flavorText);
			Put(to, item.unitValue.ToString(plain));
			Put(to, item.unitBaseValue.ToString(plain));
			Put(to, item.lateUnitValue.ToString(plain));
			Put(to, item.backupUnitValue.ToString(plain));
			Put(to, item.itemTypes.Count.ToString(plain));
			foreach (string type in item.itemTypes) Put(to, type);
			List<KeyValuePair<string, TagState>> tags = new List<KeyValuePair<string, TagState>>();
			foreach (KeyValuePair<string, TagState> pair in item.state.dict)
			{
				TagState tag = pair.Value;
				if (tag == null || pair.Key == Drawer.BOUGHT) continue;
				if (tag.valueEnabled || tag.valueInt != 0 || tag.valueLong != 0L || tag.valueFloat != 0f || tag.valueDouble != 0.0 || tag.valueBool || !string.IsNullOrEmpty(tag.GetString())) tags.Add(pair);
			}
			Put(to, tags.Count.ToString(plain));
			foreach (KeyValuePair<string, TagState> pair in tags)
			{
				TagState tag = pair.Value;
				Put(to, pair.Key);
				Put(to, tag.valueEnabled ? "1" : "0");
				Put(to, tag.valueInt.ToString(plain));
				Put(to, tag.valueLong.ToString(plain));
				Put(to, tag.valueFloat.ToString("R", plain));
				Put(to, tag.valueDouble.ToString("R", plain));
				Put(to, tag.valueBool ? "1" : "0");
				Put(to, tag.GetString());
			}
			Put(to, Drawer.Features(item));
			return to.ToString();
		}

		static GameItem Unpack(string data, GameItem drawer)
		{
			int at = 0;
			if (Take(data, ref at) != "1") return null;
			GameItem item = DirectoryMaster.Item(Take(data, ref at));
			item.name = Take(data, ref at);
			item.shortDescription = Take(data, ref at);
			item.flavorText = Take(data, ref at);
			item.unitValue = long.Parse(Take(data, ref at), plain);
			item.unitBaseValue = long.Parse(Take(data, ref at), plain);
			item.lateUnitValue = long.Parse(Take(data, ref at), plain);
			item.backupUnitValue = long.Parse(Take(data, ref at), plain);
			int types = int.Parse(Take(data, ref at), plain);
			item.itemTypes = new List<string>();
			for (int i = 0; i < types; i++) item.itemTypes.Add(Take(data, ref at));
			TagSystem state = new TagSystem();
			int tags = int.Parse(Take(data, ref at), plain);
			for (int i = 0; i < tags; i++)
			{
				TagState tag = state.GetTag(Take(data, ref at));
				tag.valueEnabled = Take(data, ref at) == "1";
				tag.valueInt = int.Parse(Take(data, ref at), plain);
				tag.valueLong = long.Parse(Take(data, ref at), plain);
				tag.valueFloat = float.Parse(Take(data, ref at), plain);
				tag.valueDouble = double.Parse(Take(data, ref at), plain);
				tag.valueBool = Take(data, ref at) == "1";
				tag.valueString = Take(data, ref at);
			}
			item.state = state;
			item.modifiedState = state.Clone();
			if (at < data.Length) Drawer.StandsFor(item, Take(data, ref at));
			// The drawer has the item's own shape and sprite.
			item.shape = drawer.shape.Clone();
			item.modifiedShape = drawer.shape.Clone();
			if (item.spritePath != drawer.spritePath || item.spriteAtlasPath != drawer.spriteAtlasPath) item.SetSprite(drawer.spriteAtlasPath, drawer.spritePath);
			Drawer.Loaded(item);
			GameItemElement element = item as GameItemElement;
			if (element != null && element.handler != null) element.handler.gameObject.SetActive(false);
			return item;
		}
	}

	// The two settings, both off unless the player turns them on.
	//
	// Join: an item that arrives in a container which has a drawer of its kind goes into it.
	// Make: an item that arrives in a storage bay next to an identical loose item makes a drawer
	// with it. Only in storage (the game's STORAGE items): in a machine's input a drawer would
	// be something the machine cannot read.
	//
	// Either costs a look through the container for every arriving item, and the item has
	// already been set down in the grid by then, which is the slow part of a delivery. For a
	// steady stream, link the hopper to the drawer instead.
	internal static class Auto
	{
		public static ConfigEntry<bool> make, join, forward, direct;

		// Alt and Shift work on a drawer itself, without opening it.
		public static bool Direct { get { return direct == null || direct.Value; } }

		// Send on what arrives at a drawer that is linked to an outlet, at once.
		public static bool Forward { get { return forward == null || forward.Value; } }

		static readonly List<GameItem> arrived = new List<GameItem>();
		static readonly HashSet<GameItem> released = new HashSet<GameItem>();
		static bool running;
		static bool active;     // the settings as of this frame: Arrived runs for every item set down anywhere

		public static void Init()
		{
			ModConfig config = ModConfig.For(Mod.ID);
			make = config.Define("AutoMake", false, "Drawer", () => Mod.Text("cfg_auto_make"), () => Mod.Text("cfg_auto_make_tip"), false);
			join = config.Define("AutoJoin", false, "Drawer", () => Mod.Text("cfg_auto_join"), () => Mod.Text("cfg_auto_join_tip"), false);
			forward = config.Define("Forward", true, "Drawer", () => Mod.Text("cfg_forward"), () => Mod.Text("cfg_forward_tip"), false);
			direct = config.Define("DirectSplit", true, "Drawer", () => Mod.Text("cfg_direct"), () => Mod.Text("cfg_direct_tip"), false);
		}

		static bool Make { get { return make != null && make.Value; } }
		static bool Join { get { return Make || (join != null && join.Value); } }

		// What has just come out of a drawer is left alone until the next frame.
		public static void Released(GameItem item)
		{
			if (item != null && active) released.Add(item);
		}

		public static void Arrived(GameGridInventory grid, GameItem item)
		{
			if (!active || running || !Drawer.enabled || item == null || item.unitCount != 1) return;
			if (Drawer.Of(grid) != null || Drawer.IsDrawer(item) || HopperHelper.IsHopper(item)) return;
			if (released.Contains(item)) return;
			arrived.Add(item);
		}

		public static void Run()
		{
			active = Join;
			if (arrived.Count == 0)
			{
				if (released.Count > 0) released.Clear();
				return;
			}
			GameItem[] items = arrived.ToArray();
			arrived.Clear();
			released.Clear();
			loose.Clear();
			running = true;
			try
			{
				foreach (GameItem item in items)
				{
					try { Place(item); }
					catch (Exception e) { Mod.log.Error("auto: " + e); }
				}
			}
			finally
			{
				running = false;
				loose.Clear();
			}
		}

		static void Place(GameItem item)
		{
			if (Drawer.Gone(item) || item.unitCount != 1) return;
			GameGridInventory grid = item.parentInventory as GameGridInventory;
			if (grid == null || Drawer.Of(grid) != null || !Drawer.Storable(item)) return;

			foreach (GameItem other in new List<GameItem>(grid.childItems))
			{
				if (other == item || !Drawer.IsDrawer(other)) continue;
				Box box = Drawer.Of(other);
				GameItem kind = box != null ? (Drawer.Stored(box) ?? Kind.Template(box)) : null;
				if (kind == null || kind.identifier != item.identifier || !Drawer.Same(kind, item)) continue;
				GraphUtils.TryAcceptAll(other, item);
				if (item.parentInventory != grid) return;
			}
			if (!Make) return;
			GameItem owner = grid.GetParentItem();
			if (owner == null || !owner.IsGameItemType("STORAGE")) return;

			// The loose items of this grid, by a number worked out from everything that makes
			// two items the same: one pass over the grid for all of this frame's arrivals, then
			// each arrival looks up its own number. Equal numbers are still checked for real.
			Dictionary<int, List<GameItem>> index;
			if (!loose.TryGetValue(grid, out index))
			{
				index = new Dictionary<int, List<GameItem>>();
				loose[grid] = index;
				foreach (GameItem other in grid.childItems)
				{
					if (other.unitCount != 1 || Drawer.IsDrawer(other) || HopperHelper.IsHopper(other) || string.IsNullOrEmpty(other.identifier)) continue;
					int key = Drawer.Number(other);
					List<GameItem> same;
					if (!index.TryGetValue(key, out same)) index[key] = same = new List<GameItem>();
					same.Add(other);
				}
			}
			List<GameItem> twins;
			if (!index.TryGetValue(Drawer.Number(item), out twins)) return;
			int tried = 0;
			for (int i = twins.Count - 1; i >= 0; i--)
			{
				GameItem twin = twins[i];
				if (twin == item) continue;
				if (Drawer.Gone(twin) || twin.parentInventory != grid || twin.unitCount != 1)
				{
					twins.RemoveAt(i);
					continue;
				}
				if (tried++ >= PER_ITEM) return;
				if (!Drawer.Pairs(item, twin)) continue;
				twins.RemoveAt(i);
				twins.Remove(item);
				Drawer.Make(item, twin, true);
				return;
			}
		}

		// Items that share a number and still differ are rare; this only bounds the odd case.
		const int PER_ITEM = 24;
		static readonly Dictionary<GameGridInventory, Dictionary<int, List<GameItem>>> loose = new Dictionary<GameGridInventory, Dictionary<int, List<GameItem>>>();

		// The first setting, at the moment something is delivered to a container: the game's
		// search for a slot in a grid first asks the items lying in it whether the delivery may
		// pass through into them (a bag takes what fits it). A drawer says yes to its own kind.
		// So a hopper's delivery goes straight into the drawer, also when the grid itself has
		// no free cell left, and never lands in the grid first.
		public static bool Takes(Box box, GameItem incoming)
		{
			if (!active || releasing || incoming == null || !Drawer.enabled || Drawer.Holding(incoming) == box) return false;
			GameItem kind = Drawer.Stored(box) ?? Kind.Template(box);
			if (kind == null || kind.identifier != incoming.identifier) return false;
			return (Drawer.Holding(incoming) != null || Drawer.Storable(incoming)) && Drawer.Same(kind, incoming);
		}

		// Set while a drawer is being emptied by the player: what comes out stays out.
		public static bool releasing;
	}

	// TEMPORARY, for one report (a drawer of 100 fabric on display did not bring the station
	// engineer): whenever the game works out the display case's customers while a drawer is
	// on display, write down what it saw.
	internal static class DisplayedLogPatch
	{
		static string last;

		static void Postfix(List<(string clientId, string type)> __result)
		{
			try
			{
				EmporiumEntry store = EmporiumEntry.Instance;
				if (!Drawer.enabled || store == null || store.showcaseElement == null) return;
				System.Text.StringBuilder text = new System.Text.StringBuilder();
				bool any = false;
				foreach (GameItem item in store.showcaseElement.childItems)
				{
					bool drawer = Drawer.IsDrawer(item);
					any |= drawer;
					text.Append("\n  ").Append(drawer ? "DRAWER " : "").Append(item.identifier).Append(" types [").Append(string.Join(",", item.GetGameItemType().ToArray()))
						.Append("] current ").Append(item.GetCurrentValue(false, true, true, false, 0L)).Append(" negotiated ").Append(item.GetNegociatedValue());
				}
				if (!any) return;
				text.Insert(0, "display case, day " + StoreStation.Instance.dayCounter + ", attractiveness " + PlayerStore.Instance.GetCurrentStoreAttractiveness()
					+ ", type slots " + PlayerStore.Instance.GetShowcaseTypeVisitorCount() + ", types [" + string.Join(",", ShowcaseHelper.GetDisplayCaseType().ToArray()) + "], customers ["
					+ string.Join(",", __result.ConvertAll(pair => pair.clientId + ":" + pair.type).ToArray()) + "]");
				string line = text.ToString();
				if (line == last) return;
				last = line;
				Mod.log.Log(line);
			}
			catch (Exception e)
			{
				Mod.log.Error("display log: " + e);
			}
		}
	}

	// Security looks at what is on display. Contraband or stolen goods in a displayed drawer
	// are on display.
	[HarmonyPatch(typeof(ShowcaseHelper), nameof(ShowcaseHelper.IsShowCaseContainSeriousContraband))]
	internal static class DisplayedContrabandPatch
	{
		static void Postfix(ref bool __result)
		{
			if (__result) return;
			foreach (GameItem stored in Drawer.Displayed())
			{
				if (stored.IsTag("CONTRABAND_ITEM_TAG")) { __result = true; return; }
			}
		}
	}

	[HarmonyPatch(typeof(ShowcaseHelper), nameof(ShowcaseHelper.IsShowCaseContainSeriousStolen))]
	internal static class DisplayedStolenPatch
	{
		static void Postfix(ref bool __result)
		{
			if (__result) return;
			foreach (GameItem stored in Drawer.Displayed())
			{
				if (stored.IsTag("STOLEN_TAG") && RNG.Roll(StolenHelper.GetFoundChance(stored)))
				{
					StolenHelper.SetHeat(stored, 100);
					__result = true;
					return;
				}
			}
		}
	}

	// A customer takes a drawer exactly when they would take what is in it. Left to the game, a
	// drawer is a container without any of the types customers look for, whose contents
	// include two hoppers.
	[HarmonyPatch(typeof(StoreClient), nameof(StoreClient.IsClientBuyingThisItem), new Type[] { typeof(GameItem), typeof(bool) })]
	internal static class BuyingPatch
	{
		static void Postfix(StoreClient __instance, GameItem gameItem, bool ignoreContents, ref bool __result)
		{
			Box box = Drawer.enabled ? Drawer.Of(gameItem) : null;
			if (box == null) return;
			GameItem stored = Drawer.Stored(box);
			__result = stored != null && __instance.IsClientBuyingThisItem(stored, ignoreContents);
		}
	}

	[HarmonyPatch(typeof(StoreClient), nameof(StoreClient.IsClientRefusingItem))]
	internal static class RefusingPatch
	{
		static void Postfix(StoreClient __instance, GameItem gameItem, bool ignoreContents, ref bool __result)
		{
			Box box = Drawer.enabled ? Drawer.Of(gameItem) : null;
			if (box == null) return;
			GameItem stored = Drawer.Stored(box);
			__result = stored == null || __instance.IsClientRefusingItem(stored, ignoreContents);
		}
	}

	// Every item set down in a grid, for the two automatic settings.
	[HarmonyPatch(typeof(GameGridInventory), nameof(GameGridInventory.UncheckedAccept))]
	internal static class ArrivedPatch
	{
		static void Postfix(GameGridInventory __instance, GameItem item, bool __result)
		{
			if (__result && !SaveManager.IsDecoding) Auto.Arrived(__instance, item);
		}
	}

	// What hovering over a drawer shows: the stored item's own tooltip (two drawers of berries
	// look alike and differ in what the tooltip says), then the drawer's lines. An empty drawer
	// has no item to ask and shows its own.
	internal static class Tip
	{
		// The game builds an item's tooltip in a private method. Looked up at the first use and
		// inside For's guard: if a game version has renamed it, the drawer shows its own tooltip.
		static Func<GameItemElement, RichTextBuilder> basic;
		static bool looked;

		public static RichTextBuilder For(Box box)
		{
			try
			{
				GameItemElement stored = Drawer.Stored(box) as GameItemElement;
				if (stored == null) return null;
				if (!looked)
				{
					looked = true;
					basic = (Func<GameItemElement, RichTextBuilder>)Delegate.CreateDelegate(typeof(Func<GameItemElement, RichTextBuilder>), AccessTools.Method(typeof(GameItemElement), "GetTooltipBasic"));
				}
				if (basic == null) return null;
				RichTextBuilder builder = basic(stored);
				if (builder == null) return null;
				Lines(builder, box);
				ContainerHelper.CreateContainerTooltip(builder, box.drawer);
				return builder;
			}
			catch (Exception e)
			{
				Mod.log.Error("tooltip: " + e);
				return null;
			}
		}

		// The hook every tooltip passes through: the drawer's own, kept for when it is empty.
		public static void Add(RichTextBuilder builder, GameItem item)
		{
			Box box = Drawer.Of(item);
			if (box == null || builder == null) return;
			Lines(builder, box);
		}

		// The count is on the drawer's picture. Here: what all of it is worth (the item's own
		// lines above are for one), and one line for each built-in hopper that is linked.
		static void Lines(RichTextBuilder builder, Box box)
		{
			List<string> lines = new List<string>();
			if (box.count > 1) lines.Add(Mod.Text("drawer_total", box.drawer.GetCurrentValue(false, true, true, false, 0L)));
			GameItem outlet = box.intake != null ? HopperHelper.FindOutlet(box.intake) : null;
			if (outlet != null) lines.Add(Link(box.intake, outlet.GetDisplayName(true)));
			if (box.outlet != null)
			{
				List<GameItem> feeders = HopperHelper.FindIntakesOf(box.outlet);
				if (feeders.Count > 0) lines.Add(Link(box.outlet, string.Join(", ", feeders.ConvertAll(feeder => feeder.GetDisplayName(true)).ToArray())));
			}
			if (lines.Count == 0) return;
			builder.AddLine(" ");
			foreach (string line in lines) builder.AddLine(line, true, RenderHandler.ColorPalette.LightCyan);
		}

		static string Link(GameItem hopper, string labels)
		{
			return Mod.Text("drawer_link", hopper.name, LocHelper.GetLocalizedMechanic("mech_hopper_linked_to", labels));
		}
	}

	// What lies in a drawer is a stack. Anything done to it by a click (switching a lamp on,
	// opening a crate that then destroys itself, equipping, pinning) would be done to all of
	// it at once, or to something the game takes for one item. So the stored item answers no
	// to all of that; take one out to use it.
	[HarmonyPatch]
	internal static class HandsOffPatch
	{
		static IEnumerable<System.Reflection.MethodBase> TargetMethods()
		{
			yield return AccessTools.Method(typeof(GameItem), nameof(GameItem.MayActivateSlotItem));
			yield return AccessTools.Method(typeof(GameItem), nameof(GameItem.MayToggleSlotItem));
			yield return AccessTools.Method(typeof(GameItem), nameof(GameItem.MayConfigureSlotItem));
			yield return AccessTools.Method(typeof(GameItem), nameof(GameItem.MaySelectSlotItem));
		}

		static void Postfix(GameItem __instance, ref bool __result)
		{
			if (__result && Drawer.enabled && Drawer.Inert(__instance)) __result = false;
		}
	}

	// A pin is a tag on the item: a pinned stack would no longer be the same as what arrives.
	[HarmonyPatch(typeof(ItemPinHelper), nameof(ItemPinHelper.MayPin))]
	internal static class NoPinPatch
	{
		static void Postfix(GameItem item, ref bool __result)
		{
			if (__result && Drawer.enabled && Drawer.Inert(item)) __result = false;
		}
	}

	// The tooltip of a stack. For anything with more than one unit the game's tooltip swaps
	// its price line for "unit / total barter value", and tooltip mods multiply values by the
	// count on their own, on top of this mod's doing so. So while its tooltip is being built
	// the stack counts as a single item: every line, the game's and other mods', is about one
	// of it. The drawer adds how many there are and what they are worth together.
	internal static class TooltipPatch
	{
		static void Prefix(GameItemElement __instance, out int __state)
		{
			__state = 0;
			if (!Drawer.enabled || __instance.unitCount < 2 || !Drawer.Inert(__instance)) return;
			__state = __instance.unitCount;
			__instance.unitCount = 1;
		}

		static void Finalizer(GameItemElement __instance, int __state)
		{
			if (__state > 0) __instance.unitCount = __state;
		}
	}

	// The barter screen adds up this value for everything inside what is offered: a drawer's
	// built-in hoppers are no part of what it is worth.
	[HarmonyPatch(typeof(GameItem), nameof(GameItem.GetValue))]
	internal static class BarterValuePatch
	{
		static void Postfix(GameItem __instance, ref long __result)
		{
			if (__result != 0L && Drawer.enabled && HopperHelper.IsHopper(__instance) && Drawer.Holding(__instance) != null) __result = 0L;
		}
	}

	// A drawer looks like the item it holds, with a count. So that it also looks like a drawer:
	// a light brown square behind the picture in each cell it covers. Drawn the way the game
	// draws its pinned-item mask (one node per cell, children of the item's own node), but as
	// the first children, under the picture, where the pin mask goes on top as the last.
	internal static class Backdrop
	{
		// A lighter rim around the drawer's outline, a darker face inside it.
		static readonly Color rim = new Color(0.80f, 0.64f, 0.44f, 0.50f);
		static readonly Color face = new Color(0.50f, 0.37f, 0.24f, 0.42f);

		public static void Draw(GameItemElement drawer)
		{
			Box box = Drawer.Of(drawer);
			TreeNodeRender middle = drawer.middle;
			if (box == null || middle == null) return;
			// Hidden with the picture: all of a dragged item is at the mouse, not in its cell.
			bool visible = !drawer.isDebugMenu && drawer.background != null && drawer.background.image != null && drawer.background.image.enabled;
			GridShape shape = drawer.modifiedShape;
			int size = UISettings.current.gridSize;
			// One pixel of the game's art, whatever the interface scale.
			int px = Mathf.Max(1, size / 16);
			int used = 0;
			for (int y = shape.minY; y <= shape.maxY; y++)
			{
				for (int x = shape.minX; x <= shape.maxX; x++)
				{
					if (!Covers(shape, x, y)) continue;
					// On the sides where the drawer ends, stay a pixel inside the cell, so that
					// two drawers side by side do not run together; where its next cell follows,
					// run through.
					int left = Covers(shape, x - 1, y) ? 0 : px, right = Covers(shape, x + 1, y) ? 0 : px;
					int top = Covers(shape, x, y - 1) ? 0 : px, bottom = Covers(shape, x, y + 1) ? 0 : px;
					float cellX = (x - shape.minX) * size, cellY = (y - shape.minY) * size;

					TreeNodeRender outer = Node(box, middle, used++, rim, 0);
					Place(outer, cellX + left, cellY + top, size - left - right, size - top - bottom, visible);
					// The face lies on the rim and leaves a pixel of it showing on the open sides.
					TreeNodeRender inner = Node(box, middle, used++, face, 1);
					Place(inner, cellX + 2 * left, cellY + 2 * top, size - 2 * left - 2 * right, size - 2 * top - 2 * bottom, visible);
				}
			}
			for (int i = used; i < box.backdrop.Count; i++)
			{
				if (box.backdrop[i] != null) box.backdrop[i].image.enabled = false;
			}
		}

		static bool Covers(GridShape shape, int x, int y)
		{
			return x >= shape.minX && x <= shape.maxX && y >= shape.minY && y <= shape.maxY && shape.Get(x, y) != 0;
		}

		static TreeNodeRender Node(Box box, TreeNodeRender middle, int index, Color color, int sibling)
		{
			if (index < box.backdrop.Count && box.backdrop[index] != null) return box.backdrop[index];
			TreeNodeRender node = TreeNodeRender.Instantiate().SetParent(middle);
			node.gameObject.name = "DrawerBackdrop";
			node.rectTransform.anchorMin = new Vector2(0f, 1f);
			node.rectTransform.anchorMax = new Vector2(0f, 1f);
			node.rectTransform.pivot = new Vector2(0f, 1f);
			node.image.sprite = null;
			node.image.color = color;
			node.image.raycastTarget = false;
			// Under the picture; what the game adds later (pin mask, marks) it adds last. A rim
			// goes to the very bottom, its face directly above it.
			node.rectTransform.SetSiblingIndex(sibling);
			if (index < box.backdrop.Count) box.backdrop[index] = node;
			else box.backdrop.Add(node);
			return node;
		}

		static void Place(TreeNodeRender node, float x, float y, float width, float height, bool visible)
		{
			node.rectTransform.sizeDelta = new Vector2(Mathf.Max(0f, width), Mathf.Max(0f, height));
			node.rectTransform.anchoredPosition = new Vector2(x, -y);
			node.image.enabled = visible;
		}
	}

	// Every redraw of an item ends here; the game's pin mask is refreshed in the same place.
	internal static class BackdropPatch
	{
		static void Postfix(GameItemElement __instance)
		{
			if (!Drawer.enabled || __instance.identifier != Drawer.ITEM) return;
			try { Backdrop.Draw(__instance); }
			catch (Exception e) { Mod.log.Error("backdrop: " + e); }
		}
	}

	// An item fits on the stack in a drawer when it is identical to it.
	[HarmonyPatch(typeof(GameItem), nameof(GameItem.MayStack))]
	internal static class StackPatch
	{
		static void Postfix(GameItem __instance, GameItem otherItem, ref bool __result)
		{
			if (__result || !Drawer.enabled || otherItem == null || __instance == otherItem) return;
			if (__instance.identifier != otherItem.identifier) return;
			GameItem stored = Drawer.Holding(__instance) != null ? __instance : (Drawer.Holding(otherItem) != null ? otherItem : null);
			if (stored == null) return;
			GameItem other = stored == __instance ? otherItem : __instance;
			if (Drawer.Holding(other) == null && !Drawer.Storable(other)) return;
			__result = Drawer.Same(stored, other);
		}
	}

	// What comes off the stack is a copy of the stored item, not a fresh one.
	[HarmonyPatch(typeof(GameItem), nameof(GameItem.GetSplitItem))]
	internal static class SplitPatch
	{
		static void Postfix(GameItem __instance, GameItem __result, int requestedAmount)
		{
			if (__result == null || __result == __instance || !Drawer.enabled) return;
			Box box = Drawer.Holding(__instance);
			if (box == null)
			{
				// A stack that left a drawer whole (a blender takes many units as one item) and
				// is split where it now lies. The game's own stacks, in the barter screen, are
				// items not bought yet; those are left to the game.
				if (GeneralHelper.IsItemOwned(__instance) && !__instance.IsTag(GameCharacterItem.TAG_NOT_PURCHASED)) Drawer.Copy(__instance, __result);
				return;
			}
			Drawer.Copy(__instance, __result);
			Drawer.Paid(box, -(long)Drawer.Price(__instance) * requestedAmount);
			Auto.Released(__result);
		}
	}

	// The game drops what is left of a stacked item without destroying it.
	[HarmonyPatch(typeof(SlotMarker), nameof(SlotMarker.StackItemUnchecked))]
	internal static class SpentPatch
	{
		internal sealed class Move
		{
			public Box from;
			public long paid;
		}

		static void Prefix(GameItem item, int amount, out Move __state)
		{
			__state = null;
			if (item == null) return;
			__state = new Move();
			__state.from = Drawer.Holding(item);
			__state.paid = (long)Drawer.Price(item) * (amount == -1 ? item.unitCount : amount);
		}

		static void Postfix(GameItem item, GameItem targetItem, Move __state)
		{
			Box into = Drawer.Holding(targetItem);
			if (__state != null && !SaveManager.IsDecoding)
			{
				if (into != null) Drawer.Paid(into, __state.paid);
				if (__state.from != null) Drawer.Paid(__state.from, -__state.paid);
			}
			// Emptied into a drawer, or out of one onto a stack elsewhere (one waiting in a
			// blender): either way the game leaves the empty item lying about.
			if (item == null || item.unitCount > 0 || (into == null && (__state == null || __state.from == null))) return;
			Drawer.Spent(item);
		}
	}

	// The stored item is worth all of its units, so the drawer is worth its contents.
	[HarmonyPatch(typeof(GameItem), nameof(GameItem.GetCurrentValue))]
	internal static class ValuePatch
	{
		static void Postfix(GameItem __instance, ref long __result)
		{
			if (Drawer.Holding(__instance) == null) return;
			// The built-in hoppers are part of the drawer, not something it is worth more for.
			if (HopperHelper.IsHopper(__instance)) __result = 0L;
			else __result *= __instance.unitCount;
		}
	}

	// Whatever destroys the stored item uses up one of them, not the whole stack.
	[HarmonyPatch(typeof(GameItemElement), nameof(GameItemElement.Destroy))]
	internal static class DestroyPatch
	{
		static bool Prefix(GameItemElement __instance)
		{
			return !Drawer.TakeOne(__instance);
		}
	}

	// Dropping an item on an identical one: the game asks whether one may be used on the other.
	[HarmonyPatch(typeof(GameItem), nameof(GameItem.MayTarget))]
	internal static class MayTargetPatch
	{
		static void Postfix(GameItem __instance, GameItem targetItem, ref bool __result)
		{
			if (Drawer.Inert(__instance) || Drawer.Inert(targetItem))
			{
				Drawer.Ask(null, null, false);
				__result = false;
				return;
			}
			bool pairs = !__result && (Drawer.Pairs(__instance, targetItem) || Drawer.Merges(__instance, targetItem) || Drawer.Links(__instance, targetItem) || Drawer.Absorbs(__instance, targetItem) || Drawer.Feeds(__instance, targetItem));
			Drawer.Ask(__instance, targetItem, pairs);
			if (pairs) __result = true;
		}
	}

	[HarmonyPatch(typeof(GameItem), nameof(GameItem.CanTarget))]
	internal static class CanTargetPatch
	{
		static void Postfix(GameItem __instance, GameItem targetItem, ref bool __result)
		{
			if (Drawer.Inert(__instance) || Drawer.Inert(targetItem)) __result = false;
			else if (!__result && Drawer.Asked(__instance, targetItem)) __result = true;
		}
	}

	// A stack dragged out of a drawer and dropped on a grid (see Drawer.Drop). Setting the
	// dragged amount to nothing leaves the game's own drop with nothing to place.
	internal static class DropPatch
	{
		// __state: the drawer whose window the dragged item was taken from.
		static void Prefix(bool cancelled, GameItemElement ___currentItem, ref GameItem ___lastItem, ref GameInventory ___lastInventory, ref int ___currentRemove, out Box __state)
		{
			__state = (Drawer.enabled && Drawer.Inert(___currentItem)) ? Drawer.Holding(___currentItem) : null;
			// An Alt or Shift drag of a drawer: part of its contents goes, the drawer does not.
			if (Drawer.partialOf != null)
			{
				bool mine = Drawer.partialOf == ___currentItem;
				try
				{
					if (mine) Drawer.Dropped(___currentItem, ___lastItem, ___lastInventory, cancelled);
				}
				catch (Exception e)
				{
					Mod.log.Error("partial: " + e);
				}
				Drawer.partialOf = null;
				if (mine)
				{
					___currentRemove = 0;
					___lastItem = null;
					___lastInventory = null;
					return;
				}
			}
			if (cancelled || ___lastItem != null || ___lastInventory == null) return;
			if (!GeneralHelper.MayPlayerInsertInto(___lastInventory)) return;
			try
			{
				// A drawer dropped on a grid that takes its contents but not the drawer.
				if (Drawer.IsDrawer(___currentItem))
				{
					if (Drawer.Feed(___currentItem, ___lastInventory)) ___currentRemove = 0;
					return;
				}
				if (___currentRemove < 2) return;
				if (Drawer.Drop(___currentItem, ___currentRemove, ___lastInventory)) ___currentRemove = 0;
			}
			catch (Exception e)
			{
				Mod.log.Error("drop: " + e);
			}
		}

		// After a drop the game brings the window that was dropped on to the front. A drawer's
		// small window usually lies over the storage window its drawer is in, so a drop from
		// it into that storage buried it: it looked closed, and came back when the next window
		// was opened. Put it back on top.
		static void Postfix(Box __state)
		{
			try
			{
				if (__state == null || __state.window == null || Drawer.Gone(__state.drawer)) return;
				if (__state.window.IsVisible()) __state.window.ToFront();
			}
			catch (Exception e)
			{
				Mod.log.Error("front: " + e);
			}
		}
	}

	// While something is dragged over a target that takes it neither as contents nor as a tool,
	// the game asks this for a reason to show in red by the mouse (it has one case of its own,
	// seeds over the DNA machine). Here: the same kind of item that will not go into the drawer
	// or pair up, and what tells the two apart.
	internal static class WhyPatch
	{
		static void Postfix(GameItem dragged, GameItem hoveredItem, ref string reason, ref GameItem __result)
		{
			if (__result != null || hoveredItem == null) return;
			try
			{
				string why = Drawer.WhyNot(dragged, hoveredItem);
				if (why == null) return;
				__result = hoveredItem;
				reason = why;
			}
			catch (Exception e)
			{
				Mod.log.Error("why: " + e);
			}
		}
	}

	internal static class PickPatch
	{
		static void Postfix(GameItemElement ___currentItem, bool ___isDragging)
		{
			try
			{
				if (___isDragging) Drawer.Picked(___currentItem);
				else Drawer.partialOf = null;
			}
			catch (Exception e)
			{
				Mod.log.Error("pick: " + e);
			}
		}
	}

	// The two counts while part of a drawer is on the mouse.
	internal static class PartialCountPatch
	{
		static void Postfix(GameItemElement __instance, TreeNodeRender ___stackCountText, TreeNodeRender ___stackCountTextBackground, TreeNodeRender ___fakeStackCountText, TreeNodeRender ___fakeStackCountTextBackground)
		{
			if (Drawer.partialOf != __instance || Drawer.partialCount < 1) return;
			Box box = Drawer.Of(__instance);
			if (box == null) return;
			__instance.ToggleBackground(true);
			string stays = Math.Max(0, box.count - Drawer.partialCount).ToString(), goes = Drawer.partialCount.ToString();
			Set(___stackCountText, stays);
			Set(___stackCountTextBackground, stays);
			Set(___fakeStackCountText, goes);
			Set(___fakeStackCountTextBackground, goes);
		}

		static void Set(TreeNodeRender node, string text)
		{
			if (node == null || node.text == null) return;
			node.text.text = text;
			node.text.enabled = true;
		}
	}

	// A hopper dropped on a drawer: the game asks whether the two can be linked, and links
	// them. In both, the drawer is swapped for its built-in hopper of the other kind.
	internal static class CanLinkPatch
	{
		static void Prefix(ref GameItem a, ref GameItem b)
		{
			if (!Drawer.enabled) return;
			GameItem first = a, second = b;
			a = Drawer.End(first, second);
			b = Drawer.End(second, first);
		}
	}

	[HarmonyPatch(typeof(HopperHelper), nameof(HopperHelper.Link))]
	internal static class LinkPatch
	{
		// __state: the outlet this intake was linked to before, which may be a drawer's.
		static bool Prefix(ref GameItem intake, ref GameItem outlet, out GameItem __state)
		{
			__state = null;
			if (!Drawer.enabled) return true;
			GameItem first = intake, second = outlet;
			intake = Drawer.End(first, second);
			outlet = Drawer.End(second, first);
			// Linking a drawer to the outlet it is linked to already: unlink instead.
			if (Drawer.Unlinks(intake, outlet))
			{
				HopperHelper.Unlink(intake);
				return false;
			}
			if (intake != null && HopperHelper.IsIntake(intake)) __state = HopperHelper.FindOutlet(intake);
			return true;
		}

		static void Postfix(GameItem __state)
		{
			Drawer.LinksChanged();
			Drawer.Recheck(__state);
		}
	}

	[HarmonyPatch(typeof(HopperHelper), nameof(HopperHelper.Unlink))]
	internal static class UnlinkPatch
	{
		static void Prefix(GameItem intake, out GameItem __state)
		{
			__state = (Drawer.enabled && intake != null && HopperHelper.IsIntake(intake)) ? HopperHelper.FindOutlet(intake) : null;
		}

		static void Postfix(GameItem intake, GameItem __state)
		{
			Drawer.LinksChanged();
			Drawer.Recheck(intake);    // a drawer's own intake, unlinked from its settings
			Drawer.Recheck(__state);   // a drawer's outlet that this intake was feeding
		}
	}

	// The game moves a stack into ordinary slots one unit per slot and gives up after forty.
	// For a stack leaving a drawer, carry on until it is out or nothing more fits.
	[HarmonyPatch(typeof(GraphUtils), nameof(GraphUtils.TryAcceptAll), new Type[] { typeof(GraphNodeStorage), typeof(GameItem), typeof(int) })]
	internal static class FortyPatch
	{
		const int LIMIT = 40;

		static bool again;

		static int passing;

		// First: a delivery to a drawer's grid (what a hopper or a farm's overflow does; the
		// player's drops address the drawer item instead) is offered to where the drawer sends
		// on to. See Drawer.Onward.
		static bool Prefix(GraphNodeStorage currentNode, GameItem item, ref int amount, ref int __result, out int __state)
		{
			__state = 0;
			if (item == null) return true;
			if (Drawer.enabled && passing < 4 && currentNode is GameInventory)
			{
				Box box = Drawer.Of((GameInventory)currentNode);
				GameInventory onward = (box != null && Drawer.Holding(item) != box) ? Drawer.Onward(box, item) : null;
				if (onward != null)
				{
					int wanted = amount < 0 ? item.unitCount : amount;
					passing++;
					try
					{
						MachineFeedDispenser.FlushPendingAutoBlend(onward);
						if (wanted > 0 && GraphUtils.CanAccept(onward, item))
						{
							int left = GraphUtils.TryAcceptAll(onward, item, wanted);
							if (left <= 0)
							{
								__result = 0;
								return false;
							}
							amount = left;
						}
					}
					finally
					{
						passing--;
					}
				}
			}
			__state = amount < 0 ? item.unitCount : amount;
			return true;
		}

		static void Postfix(GraphNodeStorage currentNode, GameItem item, ref int __result, int __state)
		{
			if (again || __result <= 0 || __state - __result < LIMIT || !Drawer.enabled || Drawer.Holding(item) == null) return;
			again = true;
			try
			{
				for (int round = 0; round < 100000 && __result > 0 && Drawer.Holding(item) != null; round++)
				{
					int left = GraphUtils.TryAcceptAll(currentNode, item, __result);
					if (left >= __result) break;
					__result = left;
				}
			}
			finally
			{
				again = false;
			}
		}
	}

	[HarmonyPatch(typeof(GameItem), nameof(GameItem.Target), new Type[] { typeof(GameItem) })]
	internal static class TargetPatch
	{
		static bool Prefix(GameItem __instance, GameItem targetItem)
		{
			if (!Drawer.Asked(__instance, targetItem)) return true;
			try { Drawer.Use(__instance, targetItem); }
			catch (Exception e) { Mod.log.Error("use: " + e); }
			return false;
		}
	}
}
