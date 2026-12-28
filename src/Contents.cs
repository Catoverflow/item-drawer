using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace ItemDrawer
{
	// The items in a container's own grids (liquid is in its tags): compared, copied and
	// cleared here. Experimental (Options.Filled): only for the containers Identity lists.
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
				if (!Alike(mine[i].childItems, other[i].childItems)) return new Diff("why_contents", "contents");
			}
			return null;
		}

		// A copy is filled in the order of the one it is a copy of: the same place first.
		static bool Alike(List<GameItem> a, List<GameItem> b)
		{
			int count = a != null ? a.Count : 0;
			if (count != (b != null ? b.Count : 0)) return false;
			if (count == 0) return true;
			bool[] taken = new bool[count];
			for (int i = 0; i < count; i++)
			{
				int match = -1;
				if (!taken[i] && Twin(a[i], b[i])) match = i;
				for (int j = 0; match < 0 && j < count; j++)
				{
					if (!taken[j] && Twin(a[i], b[j])) match = j;
				}
				if (match < 0) return false;
				taken[match] = true;
			}
			return true;
		}

		static bool Twin(GameItem a, GameItem b)
		{
			return a.unitCount == b.unitCount && Identity.Same(a, b);
		}

		// The amount of each liquid is the same in both.
		public static bool SameLiquid(GameItem a, GameItem b)
		{
			return Covers(a, b) && Covers(b, a);
		}

		static bool Covers(GameItem a, GameItem b)
		{
			foreach (KeyValuePair<string, TagState> pair in a.state.dict)
			{
				if (pair.Value == null || !Identity.IsLiquidAmount(pair.Key)) continue;
				TagState other;
				int theirs = b.state.dict.TryGetValue(pair.Key, out other) && other != null ? other.GetInt() : 0;
				if (pair.Value.GetInt() != theirs) return false;
			}
			return true;
		}

		// The liquid amounts of one put on the other (null: none).
		public static void Pour(GameItem from, GameItem to)
		{
			List<string> names = new List<string>();
			foreach (KeyValuePair<string, TagState> pair in to.state.dict)
			{
				if (pair.Value != null && Identity.IsLiquidAmount(pair.Key)) names.Add(pair.Key);
			}
			if (from != null)
			{
				foreach (KeyValuePair<string, TagState> pair in from.state.dict)
				{
					if (pair.Value != null && pair.Value.GetInt() != 0 && Identity.IsLiquidAmount(pair.Key) && !names.Contains(pair.Key)) names.Add(pair.Key);
				}
			}
			foreach (string name in names)
			{
				TagState theirs = null;
				int amount = from != null && from.state.dict.TryGetValue(name, out theirs) && theirs != null ? theirs.GetInt() : 0;
				if (to.state.GetTag(name).GetInt() != amount) Identity.SetTag(to, name, tag => tag.Enable().SetInt(amount));
			}
		}

		// A copy of each item in one's grids goes into the other's, where it lay.
		public static void Fill(GameItem from, GameItem to)
		{
			if (from.contentWindow == null) return;
			List<GameInventory> source = Grids(from), target = Grids(to);
			for (int i = 0; i < source.Count && i < target.Count; i++)
			{
				List<GameItem> held = source[i].childItems;
				if (held == null) continue;
				foreach (GameItem item in held)
				{
					GameItem copy = DirectoryMaster.Item(item.identifier);
					Identity.Copy(item, copy);
					copy.unitCount = item.unitCount;
					// Not an arrival for the automatic settings.
					Auto.Released(copy);
					if (!target[i].UncheckedAccept(copy)) copy.Destroy();
				}
			}
		}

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
