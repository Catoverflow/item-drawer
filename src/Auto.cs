using System;
using System.Collections.Generic;

namespace ItemDrawer
{
	// The mod's settings.
	internal static class Options
	{
		static ConfigEntry<bool> make, join, forward, direct;

		public static void Init()
		{
			ModConfig config = ModConfig.For(Mod.ID);
			make = config.Define("AutoMake", false, "Drawer", () => Mod.Text("cfg_auto_make"), () => Mod.Text("cfg_auto_make_tip"), false);
			join = config.Define("AutoJoin", false, "Drawer", () => Mod.Text("cfg_auto_join"), () => Mod.Text("cfg_auto_join_tip"), false);
			forward = config.Define("Forward", true, "Drawer", () => Mod.Text("cfg_forward"), () => Mod.Text("cfg_forward_tip"), false);
			direct = config.Define("DirectSplit", true, "Drawer", () => Mod.Text("cfg_direct"), () => Mod.Text("cfg_direct_tip"), false);
		}

		// An item that arrives next to an identical loose one makes a drawer with it.
		public static bool Make { get { return make != null && make.Value; } }

		// An item that arrives in a container which has a drawer of its kind goes into it.
		public static bool Join { get { return Make || (join != null && join.Value); } }

		// A linked drawer sends on what arrives at once.
		public static bool Forward { get { return forward == null || forward.Value; } }

		// Alt and Shift work on a drawer itself, without opening it.
		public static bool Direct { get { return direct == null || direct.Value; } }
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
			}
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

			foreach (GameItem other in new List<GameItem>(grid.childItems))
			{
				if (other == item || !Drawer.IsDrawer(other)) continue;
				Box box = Drawer.Of(other);
				GameItem kind = box != null ? (Drawer.Stored(box) ?? Kind.Template(box)) : null;
				if (kind == null || kind.identifier != item.identifier || !Identity.Same(kind, item)) continue;
				GraphUtils.TryAcceptAll(other, item);
				if (item.parentInventory != grid) return;
			}
			if (!Options.Make || !MakesIn(grid)) return;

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
					int key = Identity.Fingerprint(other);
					List<GameItem> same;
					if (!index.TryGetValue(key, out same)) index[key] = same = new List<GameItem>();
					same.Add(other);
				}
			}
			List<GameItem> twins;
			if (!index.TryGetValue(Identity.Fingerprint(item), out twins)) return;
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
			foreach (GameItem other in new List<GameItem>(grid.childItems))
			{
				if (other == arriving || !Drawer.IsDrawer(other)) continue;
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
		static readonly Dictionary<GameGridInventory, Dictionary<int, List<GameItem>>> loose = new Dictionary<GameGridInventory, Dictionary<int, List<GameItem>>>();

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
				GameItem kind = Drawer.Stored(box) ?? Kind.Template(box);
				if (kind == null || kind.identifier != incoming.identifier) return false;
				return (Drawer.Holding(incoming) != null || Identity.Storable(incoming)) && Identity.Same(kind, incoming);
			}
			catch (Exception e)
			{
				Mod.Fail("takes", e);
				return false;
			}
		}
	}
}
