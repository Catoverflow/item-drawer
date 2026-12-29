using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace ItemDrawer
{
	// The items in a container's own grids (liquid is in its tags): compared, copied and
	// cleared here. A container goes in a drawer with them only where the player chose so (Options.Filled).
	internal static class Contents
	{
		// An empty drawer's stand-in for a container that had items in it (see Kind): what was
		// in it is not written down, so the next one of its kind decides.
		static readonly ConditionalWeakTable<GameItem, object> open = new ConditionalWeakTable<GameItem, object>();

		public static void Open(GameItem template)
		{
			open.GetValue(template, _ => new object());
		}

		public static List<GameInventory> Grids(GameItem item)
		{
			return GraphUtils.FindChildrenType<GameInventory>(item);
		}

		// The items lying in these grids.
		public static List<GameItem> In(List<GameInventory> grids)
		{
			List<GameItem> found = new List<GameItem>();
			foreach (GameInventory grid in grids)
			{
				List<GameItem> held = grid.childItems;
				if (held != null) found.AddRange(held);
			}
			return found;
		}

		public static bool Any(GameItem item)
		{
			return item.contentWindow != null && In(Grids(item)).Count > 0;
		}

		// What tells the contents of two items of a kind apart, or null: grid by grid the same
		// items in the same numbers, wherever they lie.
		public static Diff Difference(GameItem a, GameItem b)
		{
			// An item reaches its grids through its window.
			if (a.contentWindow == null && b.contentWindow == null) return null;
			object any;
			if (open.TryGetValue(a, out any) || open.TryGetValue(b, out any)) return null;
			List<GameInventory> mine = Grids(a), other = Grids(b);
			if (mine.Count != other.Count) return new Diff("why_contents", "contents");
			for (int i = 0; i < mine.Count; i++)
			{
				if (!Alike(mine[i].childItems, other[i].childItems, twin)) return new Diff("why_contents", "contents");
			}
			return null;
		}

		// Each of one list has one of its own in the other. A copy is filled in the order of
		// the one it is a copy of: the same place first.
		static bool Alike<A, B>(List<A> a, List<B> b, Func<A, B, bool> same)
		{
			int count = a != null ? a.Count : 0;
			if (count != (b != null ? b.Count : 0)) return false;
			if (count == 0) return true;
			bool[] taken = new bool[count];
			for (int i = 0; i < count; i++)
			{
				int match = -1;
				if (!taken[i] && same(a[i], b[i])) match = i;
				for (int j = 0; match < 0 && j < count; j++)
				{
					if (!taken[j] && same(a[i], b[j])) match = j;
				}
				if (match < 0) return false;
				taken[match] = true;
			}
			return true;
		}

		static readonly Func<GameItem, GameItem, bool> twin = (a, b) => a.unitCount == b.unitCount && Identity.Same(a, b);

		// The amount of each liquid is the same in both.
		public static bool SameLiquid(TagSystem a, TagSystem b)
		{
			return Covers(a, b) && Covers(b, a);
		}

		static bool Covers(TagSystem a, TagSystem b)
		{
			foreach (KeyValuePair<string, TagState> pair in a.dict)
			{
				if (pair.Value == null || !Identity.IsLiquidAmount(pair.Key)) continue;
				TagState other;
				int theirs = b.dict.TryGetValue(pair.Key, out other) && other != null ? other.GetInt() : 0;
				if (pair.Value.GetInt() != theirs) return false;
			}
			return true;
		}

		// ---- Taken off an item ----
		// One item in a grid as Identity.Take gives it, and how many of it. number: what
		// Identity.Fingerprint gave for it when it was taken to keep (see Holds).
		public sealed class Part
		{
			public Identity.Cast cast;
			// number: Identity.Fingerprint; plain: the same without what a fridge leaves on an item.
			public int count, number, plain;
		}

		// What is in an item's grids, grid by grid; null for an item without a window. keep: as
		// Identity.Take.
		public static List<List<Part>> Take(GameItem from, bool keep)
		{
			if (from.contentWindow == null) return null;
			List<List<Part>> all = new List<List<Part>>();
			foreach (GameInventory grid in Grids(from))
			{
				List<Part> parts = new List<Part>();
				List<GameItem> held = grid.childItems;
				if (held != null)
				{
					foreach (GameItem item in held) parts.Add(new Part { cast = Identity.Take(item, keep), count = item.unitCount, number = keep ? Identity.Fingerprint(item) : 0, plain = keep ? Identity.Fingerprint(item, false) : 0 });
				}
				all.Add(parts);
			}
			return all;
		}

		// A copy of each item in one's grids goes into the other's, where it lay.
		public static void Fill(GameItem from, GameItem to)
		{
			Fill(Take(from, false), to);
		}

		public static void Fill(List<List<Part>> from, GameItem to)
		{
			if (from == null) return;
			List<GameInventory> target = Grids(to);
			for (int i = 0; i < from.Count && i < target.Count; i++)
			{
				foreach (Part part in from[i])
				{
					GameItem copy = DirectoryMaster.Item(part.cast.id);
					Identity.Put(part.cast, copy);
					copy.unitCount = part.count;
					// Not an arrival for the automatic settings.
					Auto.Released(copy);
					if (!target[i].UncheckedAccept(copy)) copy.Destroy();
				}
			}
		}

		// Whether an item's grids still hold what was taken off them to keep: grid by grid as
		// many of each. What was kept is no item to compare with, so an item in a grid is
		// told by its number, the one the automatic settings find twins by: all that tells
		// items apart, fractions aside.
		public static bool Holds(GameItem item, List<List<Part>> kept, bool plain = false)
		{
			if (kept == null) return true;
			List<GameInventory> grids = Grids(item);
			if (grids.Count != kept.Count) return false;
			for (int i = 0; i < grids.Count; i++)
			{
				if (!Alike(grids[i].childItems, kept[i], plain ? bare : kin)) return false;
			}
			return true;
		}

		static readonly Func<GameItem, Part, bool> kin = (item, part) => item.unitCount == part.count && Identity.Fingerprint(item) == part.number;
		static readonly Func<GameItem, Part, bool> bare = (item, part) => item.unitCount == part.count && Identity.Fingerprint(item, false) == part.plain;

		// Whatever is in its grids is destroyed (what a factory puts into a new item).
		public static void Clear(GameItem item)
		{
			if (item.contentWindow == null) return;
			foreach (GameItem inside in In(Grids(item)))
			{
				if (!Drawer.Gone(inside)) inside.Destroy();
			}
		}
	}
}
