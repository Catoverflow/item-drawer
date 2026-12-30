using System;
using System.Collections.Generic;
using System.Globalization;

namespace ItemDrawer
{
	// Items that differ only in TAGS share a drawer; a stack whose units differ keeps each unit's
	// values in TAG, which travels with the stack, and a unit that leaves gets its own values back.
	// The stack's own tags hold the first unit's.
	internal static class Units
	{
		// May differ within a stack: each matters only once the unit is out of the drawer. New ones go
		// last (an entry from before lacks them, which reads as no tag).
		// PRINTED_MATERIALS_STRING (1.0.1): what a 3D print spent, read when it is taken apart.
		// INJECTOR_SERIAL: an injector's own number, shown on inspection; whether it is genuine is in
		// the ISSUE_ tags and the condition modifier, which are still compared.
		// BERRY_VISUAL_VARIANT_INT: a berry's random picture (0-2); the quality is BERRY_CONDITION_INT.
		// MEAT_TYPE_TAG: the fish a fillet was cut from (see Ignored).
		static readonly string[] TAGS = { MachinePrinter.PRINTED_MATERIALS_STRING, InsInjectorHelper.INJECTOR_SERIAL, WineHelper.BERRY_VISUAL_VARIANT_INT, MEAT };

		const string MEAT = HusbandryHelper.MEAT_TYPE_TAG;

		// While the game is asked about a stack as one item. One gives what All needs to put the
		// count back; zero stands for nothing to put back.
		public static int One(GameItem stack)
		{
			int state = stack.unitCount + 1;
			stack.unitCount = 1;
			return state;
		}

		public static void All(GameItem stack, int state)
		{
			if (state != 0) stack.unitCount = state - 1;
		}

		// One entry per unit, separated by ';', the last leaves first; an entry's values by ','.
		public const string TAG = "ITEM_DRAWER_UNITS_STRING";

		// Not a difference between two items (Identity.Counts). Meat of an animal is one: an animal
		// that eats its own kind can fall ill. Of fish ("FISH" when bought, "FISH_EEL" and so on when
		// cut) the game only asks whether there is a source at all.
		public static bool Ignored(string name, TagState tag)
		{
			if (name == MEAT) return (tag.GetString() ?? "").StartsWith("FISH", StringComparison.Ordinal);
			return name == TAG || Array.IndexOf(TAGS, name) >= 0;
		}

		// Each unit's entry, or null when the stack carries no list (all its units alike).
		// A count that no longer fits the list (another mod set it) is made to fit.
		public static List<string> Of(GameItem stack)
		{
			string list = stack != null ? Read(stack, TAG) : "";
			if (list.Length == 0) return null;
			List<string> entries = new List<string>(list.Split(';'));
			for (int i = 0; i < entries.Count; i++) entries[i] = Full(entries[i]);
			int count = Math.Max(1, stack.unitCount);
			while (entries.Count < count) entries.Add(entries[0]);
			if (entries.Count > count) entries.RemoveRange(count, entries.Count - count);
			return entries;
		}

		// An entry with a value for every tag, as Entry writes it, so equal units compare equal.
		static string Full(string entry)
		{
			int values = entry.Split(',').Length;
			return values >= TAGS.Length ? entry : entry + new string(',', TAGS.Length - values);
		}

		// Before src gives amount units to dst (SlotMarker.StackItemUnchecked): who ends with what.
		// Null when nothing differs.
		public sealed class Plan
		{
			public GameItem src, dst;
			public List<string> srcEntries, dstEntries;
			public double? warmth;   // of every unit of dst afterwards (see Warmth)
		}

		public static Plan Stacking(GameItem src, GameItem dst, int amount)
		{
			if (src == null || dst == null || src == dst || src.state == null || dst.state == null) return null;
			int moving = amount < 0 ? src.unitCount : Math.Min(amount, src.unitCount);
			if (moving <= 0) return null;
			List<string> from = Of(src), into = Of(dst);
			// Every stack in the game passes here: nothing is built unless units differ.
			double? warmth = Warmth(src, dst, moving);
			if (from == null && into == null && Alike(src, dst)) return warmth != null ? new Plan { dst = dst, warmth = warmth } : null;
			if (from == null) from = Alike(src);
			if (into == null) into = Alike(dst);
			int keep = from.Count - moving;
			into.AddRange(from.GetRange(keep, moving));
			return new Plan { src = src, dst = dst, srcEntries = from.GetRange(0, keep), dstEntries = into, warmth = warmth };
		}

		// A container's temperature is no difference (Identity.ignored), and read while it lies in
		// the drawer: the reactions of the stored one stand for every unit's. So the units share
		// one, the mean of what each brought, as liquids poured together do. Null: nothing to change.
		static double? Warmth(GameItem src, GameItem dst, int moving)
		{
			TagState mine, theirs;
			if (!src.state.dict.TryGetValue(TEMP, out mine) || !dst.state.dict.TryGetValue(TEMP, out theirs) || mine == null || theirs == null) return null;
			if (!mine.valueEnabled || !theirs.valueEnabled || Math.Abs(mine.valueDouble - theirs.valueDouble) <= 0.005) return null;
			int there = Math.Max(1, dst.unitCount);
			return (mine.valueDouble * moving + theirs.valueDouble * there) / (moving + there);
		}

		const string TEMP = ChemicalHelper.CONTAINER_TEMP_TAG;

		public static void Stacked(Plan plan)
		{
			if (plan == null) return;
			if (plan.warmth != null) Identity.SetTag(plan.dst, TEMP, tag => tag.Enable().SetDouble(plan.warmth.Value));
			if (plan.dstEntries == null) return;
			if (plan.dst.unitCount == plan.dstEntries.Count) Set(plan.dst, plan.dstEntries);
			if (plan.src.unitCount > 0 && plan.src.unitCount == plan.srcEntries.Count) Set(plan.src, plan.srcEntries);
		}

		// After count units came off stack as part (GetSplitItem), or were used up (part null);
		// entries: the stack's before.
		public static void Split(GameItem stack, GameItem part, int count, List<string> entries)
		{
			if (entries == null || part == stack) return;
			int moving = Math.Min(count, entries.Count);
			int keep = entries.Count - moving;
			if (part != null) Set(part, entries.GetRange(keep, moving));
			Set(stack, entries.GetRange(0, keep));
		}

		static bool Alike(GameItem a, GameItem b)
		{
			foreach (string name in TAGS)
			{
				if (Read(a, name) != Read(b, name)) return false;
			}
			return true;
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

		// A tag's value as the game saves it (the item's own list; the other is refreshed only on a
		// redraw), "" if it has none. The game names its int tags _INT; the others here hold strings.
		static string Read(GameItem item, string name)
		{
			TagState tag;
			if (item.state == null || !item.state.dict.TryGetValue(name, out tag) || tag == null) return "";
			if (IsInt(name)) return tag.valueEnabled ? tag.GetInt().ToString(CultureInfo.InvariantCulture) : "";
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
			if (IsInt(name))
			{
				int number;
				if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out number)) Identity.SetTag(item, name, tag => tag.Enable().SetInt(number));
				return;
			}
			Identity.SetTag(item, name, tag => tag.Enable().SetString(value));
		}

		static bool IsInt(string name)
		{
			return name.EndsWith("_INT", StringComparison.Ordinal);
		}
	}
}
