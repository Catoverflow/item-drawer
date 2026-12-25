using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace ItemDrawer
{
	// The mod's settings.
	internal static class Options
	{
		static ConfigEntry<bool> make, join, direct, whole, ghost, egg;
		static ConfigEntry<string> frame, ground, cap, one, half;

		// The stack limit's choices: 8 to 1024, or none.
		public const string MAX = "MAX";

		// Frame and background values as stored (English); shown translated (Shown, Section).
		// VANILLA: a value older versions stored.
		public const string BOX = "3D frame", FLAT = "Flat frame", CORNERS = "Corners", NONE = "None";
		public const string LIGHT = "Light", DARK = "Dark", INVERTED = "Inverted";
		const string VANILLA = "Vanilla";
		// The keys on offer for dragging part of a drawer: the three either side of the space bar, and
		// letters the game has no use for by default.
		public const string ALT = "Alt", SHIFT = "Shift", CTRL = "Ctrl";
		static readonly string[] KEYS = { ALT, SHIFT, CTRL, "A", "C", "D", "G", "T", "V", "W", "X", "Z" };

		public static void Init()
		{
			ModConfig config = ModConfig.For(Mod.ID);
			make = config.Define("AutoMake", false, "Drawer", () => Mod.Text("cfg_auto_make"), () => Mod.Text("cfg_auto_make_tip"), false);
			join = config.Define("AutoJoin", false, "Drawer", () => Mod.Text("cfg_auto_join"), () => Mod.Text("cfg_auto_join_tip"), false);
			direct = config.Define("DirectSplit", true, "Drawer", () => Mod.Text("cfg_direct"), () => Mod.Text("cfg_direct_tip"), false);
			one = config.Define("KeyOne", ALT, "Drawer", () => Mod.Text("cfg_key_one"), KEYS);
			half = config.Define("KeyHalf", SHIFT, "Drawer", () => Mod.Text("cfg_key_half"), KEYS);
			cap = config.Define("Cap", MAX, "Drawer", () => Mod.Text("cfg_cap"), new[] { "8", "16", "32", "64", "128", "256", "512", "1024", MAX });
			whole = config.Define("Variety", false, "Drawer", () => Mod.Text("cfg_variety"), () => Mod.Text("cfg_variety_tip"), false);
			frame = config.Define("Frame", CORNERS, "Appearance", () => Mod.Text("cfg_frame"), new[] { BOX, FLAT, CORNERS, NONE });
			ground = config.Define("Background", LIGHT, "Appearance", () => Mod.Text("cfg_ground"), new[] { NONE, LIGHT, DARK, INVERTED });
			ghost = config.Define("Ghost", true, "Appearance", () => Mod.Text("cfg_ghost"));
			// Not explained anywhere, and named the same in every language (see Thrown).
			egg = config.Define("Egg", false, "Appearance", () => "I am ERROR");
			Carry(config);
			frame.OnChanged += _ => Drawer.Redraw();
			ground.OnChanged += _ => Drawer.Redraw();
			ghost.OnChanged += _ => Drawer.Redraw();
			egg.OnChanged += _ => Drawer.Redraw();
		}

		// Up to 0.8.2 the copies were a choice named "Item": a saved VANILLA becomes an unticked box.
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
			return key == "Frame" || key == "Background" || key == "Cap" || key == "KeyOne" || key == "KeyHalf";
		}

		// A stored choice in the player's language.
		static readonly Dictionary<string, string> shown = new Dictionary<string, string> { { BOX, "opt_box" }, { FLAT, "opt_flat" }, { CORNERS, "opt_corners" },
			{ NONE, "opt_none" }, { LIGHT, "opt_light" }, { DARK, "opt_dark" }, { INVERTED, "opt_inverted" }, { MAX, "opt_max" }, { SHIFT, "opt_shift" }, { CTRL, "opt_ctrl" } };

		public static string Shown(string choice)
		{
			string key;
			return choice != null && shown.TryGetValue(choice, out key) ? Mod.Text(key) : choice;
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

		// The item and its copies lie as if thrown in (see Thrown).
		public static bool Egg { get { return egg != null && egg.Value; } }

		// Two keys work on a drawer itself, without opening it.
		public static bool Direct { get { return direct == null || direct.Value; } }

		// They are held down now: the one for a single item, the one for half.
		public static bool OneHeld { get { return Held(one, ALT); } }
		public static bool HalfHeld { get { return Held(half, SHIFT); } }

		static bool Held(ConfigEntry<string> key, string standard)
		{
			// A value that is not on offer (the file edited by hand) counts as the standard key.
			string name = key != null && Array.IndexOf(KEYS, key.Value) >= 0 ? key.Value : standard;
			if (name == ALT) return Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt);
			if (name == SHIFT) return Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
			if (name == CTRL) return Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
			return Input.GetKey(KeyCode.A + (name[0] - 'A'));
		}

		// A customer who buys no item twice takes a drawer of several all the same.
		public static bool Whole { get { return whole != null && whole.Value; } }
	}

	// The two automatic settings. Join works wherever items arrive, drawers included. Make only
	// in storage and the store's main area: not in a machine, on the counter or in the display case.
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

		// It has been used since and is another item now: it is placed like any arrival.
		public static void Used(GameItem item)
		{
			released.Remove(item);
		}

		// An item has been set down in a grid.
		public static void Arrived(GameGridInventory grid, GameItem item)
		{
			if (!active || running || !Drawer.enabled || item == null || item.unitCount != 1) return;
			if (Drawer.Of(grid) != null || HopperHelper.IsHopper(item) || released.Contains(item)) return;
			arrived.Add(item);
		}

		// Once a frame: place this frame's arrivals.
		public static void Run()
		{
			active = Options.Join;
			Routes.Forget();
			if (released.Count > 0) released.Clear();
			if (arrived.Count == 0) return;
			GameItem[] items = arrived.ToArray();
			arrived.Clear();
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

		// Each grid that gets arrivals in a frame is gone through once, its drawers and loose
		// items filed under Identity.Fingerprint; an arrival looks up its own number, and what it
		// finds is still compared for real.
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
			if (grid == null || Drawer.Of(grid) != null || ItemPinHelper.IsPinned(item)) return;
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
			// A drawer of its kind comes first; with none, an item a hopper there sends on is left
			// to it rather than made into a drawer.
			if (Routes.Taken(grid, item)) return;
			if (!Options.Make || !MakesIn(grid) || Loose.Is(item)) return;

			// Make: with a loose twin.
			List<GameItem> twins = Find(loose, asLoose, grid, number);
			int tried = 0;
			for (int i = twins.Count - 1; i >= 0; i--)
			{
				GameItem twin = twins[i];
				if (twin == item || ItemPinHelper.IsPinned(twin)) continue;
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

		// A drawer has arrived: it empties into a drawer of the same item lying there. Not a
		// linked one: emptied, it would stay behind for its links.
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

		// Items that share a number and still differ (fractions further apart than Identity allows) are
		// few; this bounds the odd case.
		const int PER_ITEM = 24;

		// Join at delivery: the game's slot search asks the items in a grid whether the delivery
		// may pass through into them, and a drawer says yes to its own kind.
		public static bool Takes(Box box, GameItem incoming)
		{
			try
			{
				if (!active || releasing || incoming == null || !Drawer.enabled || Drawer.Holding(incoming) == box || ItemPinHelper.IsPinned(incoming)) return false;
				// TEMPORARY (2026-12-08), to be removed once callers judge a placement by the units
				// placed: an item just made by code (no parent yet) lands loose and joins next frame.
				// Taken in here it has no parent, and MaterialCompactorHelper.TakeOneOut and Pen's chem
				// batch then count it as not placed and duplicate it. Harvests check the result.
				if (incoming.parentInventory == null && !PlantHarvest.isHarvesting) return false;
				return Drawer.Fits(box, incoming);
			}
			catch (Exception e)
			{
				Mod.Fail("takes", e);
				return false;
			}
		}
	}

	// The drawer blacklist: item ids that "Make drawers automatically" passes by, kept with the
	// save (the game's mod data, ids joined by ;). Switched with Toggle in a drawer's menu.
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
