using System;
using System.Collections.Generic;
using HarmonyLib;

namespace ItemDrawer
{
	// The mod's settings.
	internal static class Options
	{
		static ConfigEntry<bool> make, join, direct, whole, ghost, egg;
		static ConfigEntry<string> frame, ground, cap;

		// The stack limit's choices: 8 to 1024, or none.
		public const string MAX = "MAX";

		// A drawer's frame and its background (see Backdrop). These are the values as they are
		// stored. The game would also show them as they are, and a section by the name it was
		// defined under: SettingsPatch puts the player's language in their place on the screen
		// (Shown, Section). VANILLA is a value older versions stored, for no frame and for no
		// copies behind the item.
		public const string BOX = "3D frame", FLAT = "Flat frame", CORNERS = "Corners", NONE = "None";
		public const string LIGHT = "Light", DARK = "Dark", INVERTED = "Inverted";
		const string VANILLA = "Vanilla";

		public static void Init()
		{
			ModConfig config = ModConfig.For(Mod.ID);
			make = config.Define("AutoMake", false, "Drawer", () => Mod.Text("cfg_auto_make"), () => Mod.Text("cfg_auto_make_tip"), false);
			join = config.Define("AutoJoin", false, "Drawer", () => Mod.Text("cfg_auto_join"), () => Mod.Text("cfg_auto_join_tip"), false);
			direct = config.Define("DirectSplit", true, "Drawer", () => Mod.Text("cfg_direct"), () => Mod.Text("cfg_direct_tip"), false);
			cap = config.Define("Cap", MAX, "Drawer", () => Mod.Text("cfg_cap"), new[] { "8", "16", "32", "64", "128", "256", "512", "1024", MAX });
			whole = config.Define("Variety", false, "Drawer", () => Mod.Text("cfg_variety"), () => Mod.Text("cfg_variety_tip"), false);
			frame = config.Define("Frame", CORNERS, "Appearance", () => Mod.Text("cfg_frame"), new[] { BOX, FLAT, CORNERS, NONE });
			ground = config.Define("Background", LIGHT, "Appearance", () => Mod.Text("cfg_ground"), new[] { NONE, LIGHT, DARK, INVERTED });
			ghost = config.Define("Ghost", true, "Appearance", () => Mod.Text("cfg_ghost"));
			// Not explained anywhere, and named the same in every language (see Pile.Throw).
			egg = config.Define("Egg", false, "Appearance", () => "I am ERROR");
			Carry(config);
			frame.OnChanged += _ => Drawer.Redraw();
			ground.OnChanged += _ => Drawer.Redraw();
			ghost.OnChanged += _ => Drawer.Redraw();
			egg.OnChanged += _ => Drawer.Redraw();
		}

		// Up to 0.8.2 the copies behind the item were a choice named "Item", of "Ghost" or
		// VANILLA, where they are now a tick box. A player who had chosen VANILLA keeps it:
		// read once from what the settings file still holds under the old name, as long as the
		// file has nothing under the new one.
		static void Carry(ModConfig config)
		{
			try
			{
				Dictionary<string, string> stored = AccessTools.Field(typeof(ModConfig), "rawValues").GetValue(config) as Dictionary<string, string>;
				string old;
				if (stored != null && !stored.ContainsKey("Ghost") && stored.TryGetValue("Item", out old) && old == VANILLA) ghost.Set(false);
			}
			catch (Exception)
			{
				// The game keeps its settings some other way now: the tick box starts ticked.
			}
		}

		// The settings whose choices are translated on the screen.
		public static bool Chosen(string key)
		{
			return key == "Frame" || key == "Background" || key == "Cap";
		}

		// A stored choice in the player's language.
		public static string Shown(string choice)
		{
			switch (choice)
			{
				case BOX: return Mod.Text("opt_box");
				case FLAT: return Mod.Text("opt_flat");
				case CORNERS: return Mod.Text("opt_corners");
				case NONE: return Mod.Text("opt_none");
				case LIGHT: return Mod.Text("opt_light");
				case DARK: return Mod.Text("opt_dark");
				case INVERTED: return Mod.Text("opt_inverted");
				case MAX: return Mod.Text("opt_max");
				default: return choice;
			}
		}

		// A section's name in the player's language.
		public static string Section(string section)
		{
			return section == "Drawer" ? Mod.Text("cfg_section_drawer") : section == "Appearance" ? Mod.Text("cfg_section_appearance") : section;
		}

		// An item that arrives next to an identical loose one makes a drawer with it.
		public static bool Make { get { return make != null && make.Value; } }

		// An item that arrives in a container which has a drawer of its kind goes into it.
		public static bool Join { get { return Make || (join != null && join.Value); } }

		// How many items a drawer takes. One that already holds more keeps them and takes no more.
		public static int Cap
		{
			get
			{
				int limit;
				return cap != null && int.TryParse(cap.Value, out limit) && limit >= 2 ? limit : int.MaxValue;
			}
		}

		// The frame: BOX, FLAT, CORNERS or NONE.
		public static string Frame { get { return frame == null ? CORNERS : frame.Value == BOX || frame.Value == FLAT || frame.Value == NONE ? frame.Value : frame.Value == VANILLA ? NONE : CORNERS; } }

		// The background: LIGHT, DARK, INVERTED or NONE.
		public static string Ground { get { return ground != null && (ground.Value == DARK || ground.Value == INVERTED || ground.Value == NONE) ? ground.Value : LIGHT; } }

		// Copies of the item show behind it.
		public static bool Ghost { get { return ghost == null || ghost.Value; } }

		// The item and its copies lie as if thrown in (see Pile.Throw).
		public static bool Egg { get { return egg != null && egg.Value; } }

		// Alt and Shift work on a drawer itself, without opening it.
		public static bool Direct { get { return direct == null || direct.Value; } }

		// A customer who buys no item twice takes a drawer of several all the same.
		public static bool Whole { get { return whole != null && whole.Value; } }
	}

	// The two automatic settings, both off unless the player turns them on.
	//
	// Join works wherever items arrive, and for drawers too: a drawer that arrives where there
	// is a drawer of the same item empties into it. Make only where a drawer is safe to appear on its own:
	// inside storage (the game's STORAGE items) and in the store's main area. Not in a
	// machine, whose input a drawer is not something the machine can read, and not on the
	// counter or in the display case, where a drawer sells as one item.
	//
	// Either costs a look through the container for arriving items, which have already been
	// set down in the grid by then: the slow part of a delivery. For a steady stream, link the
	// hopper to the drawer instead.
	internal static class Auto
	{
		static readonly List<GameItem> arrived = new List<GameItem>();
		static readonly HashSet<GameItem> released = new HashSet<GameItem>();
		static bool running;
		static bool active;     // the settings as of this frame: Arrived runs for every item set down anywhere

		// Set while a drawer is being emptied by the player: what comes out stays out.
		public static bool releasing;

		// What has just come out of a drawer is left alone until the next frame.
		public static void Released(GameItem item)
		{
			if (item != null && active) released.Add(item);
		}

		// An item has been set down in a grid.
		public static void Arrived(GameGridInventory grid, GameItem item)
		{
			if (!active || running || !Drawer.enabled || item == null || item.unitCount != 1) return;
			if (Drawer.Of(grid) != null || HopperHelper.IsHopper(item)) return;
			if (released.Contains(item)) return;
			arrived.Add(item);
		}

		// Once a frame: place this frame's arrivals.
		public static void Run()
		{
			active = Options.Join;
			if (arrived.Count == 0)
			{
				if (released.Count > 0) released.Clear();
				return;
			}
			GameItem[] items = arrived.ToArray();
			arrived.Clear();
			released.Clear();
			loose.Clear();
			drawers.Clear();
			running = true;
			try
			{
				foreach (GameItem item in items)
				{
					try { Place(item); }
					catch (Exception e) { Mod.Fail("auto", e); }
				}
			}
			finally
			{
				running = false;
				loose.Clear();
				drawers.Clear();
			}
		}

		// Finding the drawer (or the loose twin) for an arrival without comparing it with everything
		// in the container: each grid that gets arrivals in a frame is gone through once, and its
		// drawers and loose items are filed under a number worked out from everything that makes
		// two items the same (Identity.Fingerprint). An arrival then looks up its own number; what
		// it finds there is still compared for real. So a frame costs one pass over the container
		// plus one look-up per arrival, however many of each there are.
		static readonly Dictionary<GameGridInventory, Dictionary<int, List<GameItem>>> drawers = new Dictionary<GameGridInventory, Dictionary<int, List<GameItem>>>();
		static readonly Dictionary<GameGridInventory, Dictionary<int, List<GameItem>>> loose = new Dictionary<GameGridInventory, Dictionary<int, List<GameItem>>>();
		static readonly List<GameItem> nothing = new List<GameItem>();

		static void File(Dictionary<int, List<GameItem>> index, int number, GameItem item)
		{
			List<GameItem> same;
			if (!index.TryGetValue(number, out same)) index[number] = same = new List<GameItem>();
			same.Add(item);
		}

		// What files an item of a grid: the item whose number it goes under, or null to leave it out.
		// A drawer goes under its kind, a loose single item under itself.
		static readonly Func<GameItem, GameItem> asDrawer = other => Drawer.IsDrawer(other) && Drawer.Of(other) != null ? Kind.Of(Drawer.Of(other)) : null;
		static readonly Func<GameItem, GameItem> asLoose = other =>
			other.unitCount != 1 || Drawer.IsDrawer(other) || HopperHelper.IsHopper(other) || string.IsNullOrEmpty(other.identifier) ? null : other;

		// The items of this grid filed under this number, in the given index (built at first use).
		static List<GameItem> Find(Dictionary<GameGridInventory, Dictionary<int, List<GameItem>>> indexes, Func<GameItem, GameItem> filedAs, GameGridInventory grid, int number)
		{
			Dictionary<int, List<GameItem>> index;
			if (!indexes.TryGetValue(grid, out index))
			{
				indexes[grid] = index = new Dictionary<int, List<GameItem>>();
				foreach (GameItem other in grid.childItems)
				{
					GameItem like = filedAs(other);
					if (like != null) File(index, Identity.Fingerprint(like), other);
				}
			}
			List<GameItem> same;
			return index.TryGetValue(number, out same) ? same : nothing;
		}

		static void Place(GameItem item)
		{
			if (Drawer.Gone(item) || item.unitCount != 1) return;
			GameGridInventory grid = item.parentInventory as GameGridInventory;
			if (grid == null || Drawer.Of(grid) != null) return;
			if (Drawer.IsDrawer(item))
			{
				Merge(item, grid);
				return;
			}
			if (!Identity.Storable(item)) return;
			int number = Identity.Fingerprint(item);

			// Join: into a drawer of its kind.
			List<GameItem> kin = Find(drawers, asDrawer, grid, number);
			for (int i = 0; i < kin.Count; i++)
			{
				GameItem other = kin[i];
				if (Drawer.Gone(other) || other.parentInventory != grid) continue;
				Box box = Drawer.Of(other);
				if (box == null || !Drawer.Fits(box, item)) continue;
				GraphUtils.TryAcceptAll(other, item);
				if (item.parentInventory != grid) return;
			}
			if (!Options.Make || !MakesIn(grid) || Loose.Is(item)) return;

			// Make: with a loose twin.
			List<GameItem> twins = Find(loose, asLoose, grid, number);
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
				if (!Gestures.Pairs(item, twin)) continue;
				twins.RemoveAt(i);
				twins.Remove(item);
				Gestures.Make(item, twin, true);
				// The new drawer is there for this frame's later arrivals.
				Box made = Drawer.Holding(twin);
				if (made != null && made.drawer.parentInventory == grid) File(drawers[grid], number, made.drawer);
				return;
			}
		}

		// A drawer has arrived: if a drawer of the same item lies there, it empties into that one
		// (and, empty, goes in the tidying). A linked drawer is left as it is: emptied it would
		// stay behind for its links.
		static void Merge(GameItem arriving, GameGridInventory grid)
		{
			Box box = Drawer.Of(arriving);
			GameItem moved = box != null ? Drawer.Stored(box) : null;
			if (moved == null || Hoppers.Linked(box)) return;
			List<GameItem> kin = Find(drawers, asDrawer, grid, Identity.Fingerprint(moved));
			for (int i = 0; i < kin.Count; i++)
			{
				GameItem other = kin[i];
				if (other == arriving || Drawer.Gone(other) || other.parentInventory != grid) continue;
				// Not into one that was itself just emptied this way and is about to go.
				Box into = Drawer.Of(other);
				if (into == null || Drawer.Stored(into) == null) continue;
				if (!GeneralHelper.IsItemOwned(arriving, other) || !Gestures.Merges(arriving, other)) continue;
				GraphUtils.TryAcceptAll(other, moved);
				if (Drawer.Gone(moved) || moved.parentInventory != box.grid) return;
			}
		}

		// Where drawers may be made without being asked for.
		static bool MakesIn(GameGridInventory grid)
		{
			GameItem owner = grid.GetParentItem();
			if (owner != null) return owner.IsGameItemType("STORAGE");
			EmporiumEntry store = EmporiumEntry.Instance;
			return store != null && grid == store.invElement;
		}

		// Items that share a number and still differ are rare; this only bounds the odd case.
		const int PER_ITEM = 24;

		// Join, at the moment something is delivered to a container: the game's search for a
		// slot in a grid first asks the items lying in it whether the delivery may pass through
		// into them (a bag takes what fits it). A drawer says yes to its own kind. So a
		// hopper's delivery goes straight into the drawer, also when the grid itself has no
		// free cell left, and never lands in the grid first.
		public static bool Takes(Box box, GameItem incoming)
		{
			try
			{
				if (!active || releasing || incoming == null || !Drawer.enabled || Drawer.Holding(incoming) == box) return false;
				return Drawer.Fits(box, incoming);
			}
			catch (Exception e)
			{
				Mod.Fail("takes", e);
				return false;
			}
		}
	}

	// The drawer blacklist: items that "Make drawers automatically" passes by. Batteries, say,
	// laid out side by side in a box around a charger that charges its neighbours: made into a
	// drawer, the layout would be gone. Nothing else looks at the list: a listed item still
	// goes into a drawer that is there, by hand, by a hopper or by the other automatic setting.
	//
	// The list belongs to the save: item ids with ; between them, in the game's store of mod
	// data for the run.
	//
	// An item is switched with Toggle in the right-click menu of a drawer of it, the game's own
	// entry for an item that has something to switch, there only while the setting is on. A
	// line in the tooltip of the drawer, and of a loose item, says when it is listed.
	internal static class Loose
	{
		const string LIST = "blacklist";

		static readonly HashSet<string> ids = new HashSet<string>();
		static string read;

		static HashSet<string> Ids()
		{
			string list = ModHelper.GetModData(Mod.ID, LIST, "");
			if (list != read)
			{
				read = list;
				ids.Clear();
				foreach (string id in list.Split(';'))
				{
					if (id.Length > 0) ids.Add(id);
				}
			}
			return ids;
		}

		public static bool Is(GameItem item)
		{
			return item != null && !string.IsNullOrEmpty(item.identifier) && Ids().Contains(item.identifier);
		}

		// There is something to switch for this item: the setting is on and the item is one
		// that goes in drawers.
		public static bool Switches(GameItem kind)
		{
			return Options.Make && Drawer.enabled && kind != null && !string.IsNullOrEmpty(kind.identifier) && !Drawer.IsDrawer(kind) && !HopperHelper.IsHopper(kind);
		}

		public static void Switch(GameItem kind)
		{
			if (!Switches(kind)) return;
			List<string> list = new List<string>(Ids());
			bool on = !list.Remove(kind.identifier);
			if (on) list.Add(kind.identifier);
			ModHelper.SetModData(Mod.ID, LIST, string.Join(";", list.ToArray()));
			if (StoreUIManager.Instance != null) StoreUIManager.Instance.Notify(Mod.Text(on ? "loose_on" : "loose_off", kind.name ?? kind.identifier));
		}
	}
}
