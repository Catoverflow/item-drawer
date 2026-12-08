using System;
using System.Collections.Generic;
using System.Globalization;

namespace ItemDrawer
{
	// TEST FEATURE, setting "Units" (off by default). Items that differ only in TAGS share a
	// drawer: the stack keeps each unit's values of those tags in a tag of its own (TAG), and a
	// unit that leaves gets its own values back. The stack's own tags hold the first unit's.
	// The list travels with the stack, out of the drawer too. Only a stack whose units differ
	// carries it.
	internal static class Units
	{
		// May differ within a stack: each matters only once the unit is out of the drawer.
		// PRINTED_MATERIALS_STRING (1.0.1): what a 3D print spent, read by the recycler.
		static readonly string[] TAGS = { "PRINTED_MATERIALS_STRING" };

		// One entry per unit, separated by ';', the last leaves first; an entry's values by ','.
		public const string TAG = "ITEM_DRAWER_UNITS_STRING";

		// Not a difference between two items (Identity.Counts).
		public static bool Ignored(string name)
		{
			return name == TAG || (Options.Units && Array.IndexOf(TAGS, name) >= 0);
		}

		// Each unit's entry, or null when the stack carries no list (all its units alike).
		// A count that no longer fits the list (another mod set it) is made to fit.
		public static List<string> Of(GameItem stack)
		{
			string list = stack != null ? Read(stack, TAG) : "";
			if (list.Length == 0) return null;
			List<string> entries = new List<string>(list.Split(';'));
			int count = Math.Max(1, stack.unitCount);
			while (entries.Count < count) entries.Add(entries[0]);
			if (entries.Count > count) entries.RemoveRange(count, entries.Count - count);
			return entries;
		}

		// Before src gives amount units to dst (SlotMarker.StackItemUnchecked): who ends with what.
		// Null when nothing differs.
		public sealed class Plan
		{
			public GameItem src, dst;
			public List<string> srcEntries, dstEntries;
		}

		public static Plan Stacking(GameItem src, GameItem dst, int amount)
		{
			if (src == null || dst == null || src == dst || src.state == null || dst.state == null) return null;
			int moving = amount < 0 ? src.unitCount : Math.Min(amount, src.unitCount);
			if (moving <= 0) return null;
			List<string> from = Of(src), into = Of(dst);
			if (from == null && into == null && Entry(src) == Entry(dst)) return null;
			if (from == null) from = Alike(src);
			if (into == null) into = Alike(dst);
			int keep = from.Count - moving;
			Plan plan = new Plan { src = src, dst = dst, srcEntries = from.GetRange(0, keep), dstEntries = new List<string>(into) };
			plan.dstEntries.AddRange(from.GetRange(keep, moving));
			return plan;
		}

		public static void Stacked(Plan plan)
		{
			if (plan == null) return;
			if (plan.dst.unitCount == plan.dstEntries.Count) Set(plan.dst, plan.dstEntries);
			if (plan.src.unitCount > 0 && plan.src.unitCount == plan.srcEntries.Count) Set(plan.src, plan.srcEntries);
		}

		// After count units came off stack as part (GetSplitItem); entries: the stack's before.
		public static void Split(GameItem stack, GameItem part, int count, List<string> entries)
		{
			if (entries == null || part == null || part == stack) return;
			int moving = Math.Min(count, entries.Count);
			int keep = entries.Count - moving;
			Set(part, entries.GetRange(keep, moving));
			Set(stack, entries.GetRange(0, keep));
		}

		// count units used up: the last ones.
		public static void Used(GameItem stack, List<string> entries, int count)
		{
			if (entries == null) return;
			Set(stack, entries.GetRange(0, Math.Max(0, entries.Count - count)));
		}

		static List<string> Alike(GameItem item)
		{
			string own = Entry(item);
			List<string> entries = new List<string>();
			for (int i = Math.Max(1, item.unitCount); i > 0; i--) entries.Add(own);
			return entries;
		}

		// The item's own tags from the first entry; the list only if the entries differ.
		static void Set(GameItem stack, List<string> entries)
		{
			if (entries.Count == 0) return;
			if (Entry(stack) != entries[0]) Apply(stack, entries[0]);
			bool alike = true;
			for (int i = 1; i < entries.Count && alike; i++) alike = entries[i] == entries[0];
			Write(stack, TAG, alike ? "" : string.Join(";", entries.ToArray()));
		}

		static string Entry(GameItem item)
		{
			string[] values = new string[TAGS.Length];
			for (int i = 0; i < TAGS.Length; i++) values[i] = Uri.EscapeDataString(Read(item, TAGS[i]));
			return string.Join(",", values);
		}

		static void Apply(GameItem item, string entry)
		{
			string[] values = entry.Split(',');
			for (int i = 0; i < TAGS.Length; i++) Write(item, TAGS[i], i < values.Length ? Uri.UnescapeDataString(values[i]) : "");
		}

		// Values as the game saves them (the item's own list; the other is refreshed only on a
		// redraw). Empty for a tag that is missing, off, or zero.
		static string Read(GameItem item, string name)
		{
			TagState tag;
			if (item.state == null || !item.state.dict.TryGetValue(name, out tag) || tag == null) return "";
			if (name.EndsWith("_INT")) return tag.valueInt == 0 ? "" : tag.valueInt.ToString(Identity.plain);
			return tag.GetString() ?? "";
		}

		static void Write(GameItem item, string name, string value)
		{
			if (value.Length == 0)
			{
				// Nothing to say: no tag, as on an item that never had one.
				item.state.dict.Remove(name);
				if (item.modifiedState != null && item.modifiedState != item.state) item.modifiedState.dict.Remove(name);
				return;
			}
			if (name.EndsWith("_INT"))
			{
				int number;
				int.TryParse(value, NumberStyles.Integer, Identity.plain, out number);
				Identity.SetTag(item, name, tag => tag.Enable().SetInt(number));
			}
			else Identity.SetTag(item, name, tag => tag.Enable().SetString(value));
		}
	}
}
