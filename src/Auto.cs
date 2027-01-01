using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace ItemDrawer
{
	// The two automatic settings. Join works wherever items arrive, drawers included. Make only
	// in storage and in the store's own areas, not in another container; in a machine where its
	// products arrive, if the player chose so (Machines).
	internal static class Auto
	{
		static readonly List<GameItem> arrived = new List<GameItem>();
		static readonly HashSet<GameItem> released = new HashSet<GameItem>();
		static bool running;
		static bool active;     // the settings as of this frame: Arrived runs for every item set down anywhere

		// Set while a drawer is being emptied by the player: what comes out stays out.
		public static bool releasing;

		// Set while the game takes an item out of a pack (TakeOutPatch): see Takes.
		public static bool placing;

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

		// An item that came out of a drawer changed, or was put out because it had changed,
		// and lies in a grid now: an arrival like any other.
		public static void Landed(GameItem item)
		{
			Used(item);
			GameGridInventory grid = Drawer.Gone(item) ? null : item.parentInventory as GameGridInventory;
			if (grid != null) Arrived(grid, item);
		}

		// An item has been set down in a grid.
		public static void Arrived(GameGridInventory grid, GameItem item)
		{
			if (!active || running || !Drawer.enabled || item == null || item.unitCount != 1) return;
			if (Drawer.Of(grid) != null || HopperHelper.IsHopper(item) || released.Contains(item)) return;
			arrived.Add(item);
			if (Options.Make && Machines.Seats(grid) && !Machines.Counts(grid)) Behind(grid, item);
		}

		// A machine sets down a night's or a harvest's products one after another in one frame.
		// Left until the frame's end, what a full drawer no longer takes would fill the grid and
		// spill into the store. So as each lands, the ones that landed there before it are
		// placed: the first gets a drawer (Place), which takes the next ones as they are
		// delivered (Takes). The one that has just landed waits: what delivered it may still
		// look where it lies.
		static void Behind(GameGridInventory grid, GameItem item)
		{
			if (running || placing || releasing || arrived.Count < 2) return;
			List<GameItem> before = null;
			for (int i = arrived.Count - 2; i >= 0; i--)
			{
				GameItem one = arrived[i];
				if (one.parentInventory != grid && !Drawer.Gone(one)) continue;
				arrived.RemoveAt(i);
				if (before == null) before = new List<GameItem>();
				before.Add(one);
			}
			if (before == null) return;
			running = true;
			landing = item;
			try
			{
				for (int i = before.Count - 1; i >= 0; i--)
				{
					try { Place(before[i]); }
					catch (Exception e) { Mod.Fail("auto", e); }
				}
			}
			finally
			{
				running = false;
				landing = null;
				loose.Clear();
				drawers.Clear();
			}
		}

		// The item that has just landed while the ones before it are placed (Behind): no drawer
		// is made with it yet.
		static GameItem landing;

		// How many arrivals wait for this frame's Run, and from how many on their grids are held
		// still meanwhile (Runner): one redraw at the end costs about as much as one arrival's.
		public const int SEVERAL = 3;
		public static int Waiting { get { return arrived.Count; } }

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

		// The game has just set down something new in the store (SpillPatch). One of a kind waits
		// for the frame's end like any arrival. With a second of the kind waiting they are placed
		// now: the drawer they make takes the next ones as they are delivered (Takes). A harvest
		// of hundreds that its farm's full drawer no longer took lay loose until the frame was
		// over, and what found no cell in the store by then was destroyed.
		public static void Early(GameItem item)
		{
			int last = arrived.Count - 1;
			if (running || placing || releasing || last < 1 || arrived[last] != item) return;
			bool twin = false;
			for (int i = 0; i < last && !twin; i++) twin = arrived[i].identifier == item.identifier;
			if (!twin) return;
			// Run starts a new frame's list of what came out of drawers; this is still the old frame.
			GameItem[] kept = released.Count > 0 ? new List<GameItem>(released).ToArray() : null;
			Run();
			if (kept != null) foreach (GameItem one in kept) released.Add(one);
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

		// How long this frame's arrivals took to place, for the log (Runner).
		public static readonly System.Diagnostics.Stopwatch timer = new System.Diagnostics.Stopwatch();

		static void Place(GameItem item)
		{
			timer.Start();
			try { Put(item); }
			finally { timer.Stop(); }
		}

		static void Put(GameItem item)
		{
			if (Drawer.Gone(item) || item.unitCount != 1) return;
			GameGridInventory grid = item.parentInventory as GameGridInventory;
			if (grid == null || Drawer.Of(grid) != null || ItemPinHelper.IsPinned(item)) return;
			if (Still.On) Still.Hold(grid);
			if (Drawer.IsDrawer(item))
			{
				Merge(item, grid);
				return;
			}
			if (!Identity.Storable(item)) return;
			int number = Identity.Fingerprint(item);

			// Join: into a drawer of its kind.
			List<GameItem> kin = Find(drawers, asDrawer, grid, number);
			bool machine = Options.Make && Machines.Seats(grid) && !Machines.Counts(grid), brim = false;
			for (int i = 0; i < kin.Count; i++)
			{
				GameItem other = kin[i];
				if (Drawer.Gone(other) || other.parentInventory != grid) continue;
				Box box = Drawer.Of(other);
				if (box == null) continue;
				if (Full(box))
				{
					if (machine && !brim) brim = Drawer.Fits(box, item);
					continue;
				}
				if (!Drawer.Fits(box, item)) continue;
				GraphUtils.TryAcceptAll(other, item);
				if (item.parentInventory != grid) return;
			}
			// A drawer of its kind comes first; with none, an item a hopper there sends on is left
			// to it rather than made into a drawer.
			if (Routes.Taken(grid, item)) return;
			if (!Options.Make || Loose.Is(item)) return;
			// In a machine, beside a full drawer of its kind: a drawer of its own where it landed,
			// without waiting for a second loose one. A night's or a harvest's products come in
			// one frame, and each drawer takes the following ones as they are delivered.
			if (machine && brim)
			{
				Box alone = Gestures.Alone(item, true);
				if (alone != null && alone.drawer.parentInventory == grid) File(drawers[grid], number, alone.drawer);
				return;
			}
			if (!machine && !MakesIn(grid)) return;

			// Make: with a loose twin.
			List<GameItem> twins = Find(loose, asLoose, grid, number);
			int tried = 0;
			for (int i = twins.Count - 1; i >= 0; i--)
			{
				GameItem twin = twins[i];
				if (twin == item || twin == landing || ItemPinHelper.IsPinned(twin)) continue;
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
			// Nor a full one: poured into one with room it would leave the same two drawers, and
			// the next full one to arrive would pour into what is left of it, and so on.
			if (moved == null || Full(box) || Hoppers.Linked(box)) return;
			List<GameItem> kin = Find(drawers, asDrawer, grid, Identity.Fingerprint(moved));
			for (int i = 0; i < kin.Count; i++)
			{
				GameItem other = kin[i];
				if (other == arriving || Drawer.Gone(other) || other.parentInventory != grid) continue;
				// Not into one that was itself just emptied this way and is about to go. Nor into
				// a full one: it takes nothing, and to have the game try is a search for a place
				// each time. A container that is sorted has every drawer arrive again, and each
				// asked every other of its kind: some thousand searches among sixty full drawers.
				Box into = Drawer.Of(other);
				if (into == null || Drawer.Stored(into) == null || Full(into)) continue;
				if (!GeneralHelper.IsItemOwned(arriving, other) || !Gestures.Merges(arriving, other)) continue;
				GraphUtils.TryAcceptAll(other, moved);
				if (Drawer.Gone(moved) || moved.parentInventory != box.grid) return;
			}
		}

		// Where drawers may be made without being asked for: storage, the trashcan (a night's trade
		// is delivered there), and the areas where the game sets down what is new in the store (the
		// main area, both sides of the counter, the display case). Left loose there, what a full
		// drawer no longer takes fills the store.
		static bool MakesIn(GameGridInventory grid)
		{
			EmporiumEntry store = EmporiumEntry.Instance;
			GameItem owner = grid.GetParentItem();
			if (owner != null) return owner.IsGameItemType("STORAGE") || (store != null && owner == store.trashcan);
			return store != null && Array.IndexOf(GraphUtils.GetStoreSpillChain(), grid) >= 0;
		}

		// Items that share a number and still differ (fractions further apart than Identity allows) are
		// few; this bounds the odd case.
		const int PER_ITEM = 24;

		static bool Full(Box box)
		{
			return box.count >= Options.Cap;
		}

		// Join at delivery: the game's slot search asks the items in a grid whether the delivery
		// may pass through into them, and a drawer says yes to its own kind.
		public static bool Takes(Box box, GameItem incoming)
		{
			try
			{
				if (!active || releasing || incoming == null || !Drawer.enabled || Drawer.Holding(incoming) == box || ItemPinHelper.IsPinned(incoming)) return false;
				// TEMPORARY (2026-12-08; since 2026-12-27 only where it is known to matter), until
				// these judge a placement by the units placed: an item just made by code (no parent
				// yet) lands loose and joins next frame. Taken in here it lies nowhere, its maker
				// counts it as not placed, and the player has it for nothing.
				if (incoming.parentInventory == null && (placing || !Patches.Has(Patches.TAKE_OUT) || Machines.Counts(box.drawer.parentInventory) || Machines.Looks(box.drawer.parentInventory))) return false;
				// A full drawer says no before it compares: asked of every drawer in a grid for each
				// item that looks for a place there, and a burst leaves many full ones of its kind.
				if (Full(box)) return false;
				return Drawer.Fits(box, incoming);
			}
			catch (Exception e)
			{
				Mod.Fail("takes", e);
				return false;
			}
		}
	}
}
