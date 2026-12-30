using System;
using System.Collections.Generic;
using System.Globalization;

namespace ItemDrawer
{
	// What may differ within a stack (Rule.Allow) is kept for each unit in TAG, which travels
	// with the stack, and a unit that leaves gets its own values back. The stack's own tags hold
	// the first unit's. What the units share by a rule (Rule.Average and the like) is worked out
	// when stacks meet.
	internal static class Units
	{
		// Kept by position in an entry, as they have been since before tags could be declared.
		// New ones are not added here: any other kept tag is written with its name (see Entry).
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

		// One entry per unit, separated by ';', the last leaves first; an entry's values by ','
		// (see Entry).
		public const string TAG = "ITEM_DRAWER_UNITS_STRING";

		// Not a difference between two items (Identity.Counts). Meat of an animal is one: an animal
		// that eats its own kind can fall ill. Of fish ("FISH" when bought, "FISH_EEL" and so on when
		// cut) the game only asks whether there is a source at all.
		public static bool Ignored(string name, TagState tag)
		{
			if (name == MEAT) return (tag.GetString() ?? "").StartsWith("FISH", StringComparison.Ordinal);
			return name == TAG;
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

		// An entry as Entry writes it, so equal units compare equal: a value for every tag kept
		// by position, then the named ones in order.
		static string Full(string entry)
		{
			if (entry.IndexOf('=') < 0)
			{
				int values = entry.Split(',').Length;
				return values >= TAGS.Length ? entry : entry + new string(',', TAGS.Length - values);
			}
			List<string> plain = new List<string>(), named = new List<string>();
			foreach (string part in entry.Split(',')) (part.IndexOf('=') < 0 ? plain : named).Add(part);
			while (plain.Count < TAGS.Length) plain.Add("");
			named.Sort(StringComparer.Ordinal);
			plain.AddRange(named);
			return string.Join(",", plain.ToArray());
		}

		// Before src gives amount units to dst (SlotMarker.StackItemUnchecked): who ends with what.
		// Null when nothing differs.
		public sealed class Plan
		{
			public GameItem src, dst;
			public List<string> srcEntries, dstEntries;
			public List<Merge> merges;   // the tags the units share by a rule, as they are to be afterwards
		}

		public struct Numbers
		{
			public int i;
			public long l;
			public float f;
			public double d;
		}

		public sealed class Merge
		{
			public string name;
			public Numbers dst, src;
			public bool both;   // a total, of which src keeps what it did not give
		}

		public static Plan Stacking(GameItem src, GameItem dst, int amount)
		{
			if (src == null || dst == null || src == dst || src.state == null || dst.state == null) return null;
			int moving = amount < 0 ? src.unitCount : Math.Min(amount, src.unitCount);
			if (moving <= 0) return null;
			List<string> from = Of(src), into = Of(dst);
			// Every stack in the game passes here: nothing is built unless units differ.
			Rules.Scope scope = Rules.For(src);
			List<Merge> merges = Merging(scope, src, dst, moving);
			if (from == null && into == null && Alike(scope, src, dst)) return merges != null ? new Plan { src = src, dst = dst, merges = merges } : null;
			if (from == null) from = Alike(src);
			if (into == null) into = Alike(dst);
			int keep = from.Count - moving;
			into.AddRange(from.GetRange(keep, moving));
			return new Plan { src = src, dst = dst, srcEntries = from.GetRange(0, keep), dstEntries = into, merges = merges };
		}

		// The tags a rule makes one for the whole stack. Null when nothing changes. A side
		// without the tag brings nothing: the other's value stands; of a total it brings zero.
		static List<Merge> Merging(Rules.Scope scope, GameItem src, GameItem dst, int moving)
		{
			List<Merge> merges = null;
			foreach (string name in scope.merged)
			{
				TagState mine, theirs;
				src.state.dict.TryGetValue(name, out mine);
				dst.state.dict.TryGetValue(name, out theirs);
				if (mine == null && theirs == null) continue;
				Rule rule = scope.Of(name);
				Numbers a = Read(mine), b = Read(theirs);
				Merge merge = new Merge { name = name };
				int there = Math.Max(1, dst.unitCount);
				if (rule == Rule.Sum)
				{
					// The stack's tag is the total of its units: src gives its share of it.
					double part = (double)moving / Math.Max(moving, src.unitCount);
					Numbers share = Combine(a, a, (x, y) => Math.Round(x * part), (x, y) => x * part);
					merge.dst = Combine(b, share, (x, y) => x + y, (x, y) => x + y);
					merge.src = Combine(a, share, (x, y) => x - y, (x, y) => x - y);
					merge.both = moving < src.unitCount;
				}
				else if (mine == null) continue;
				else if (theirs == null) merge.dst = a;
				else if (rule == Rule.Average) merge.dst = Combine(a, b, (x, y) => Math.Round((x * moving + y * there) / (moving + there)), (x, y) => (x * moving + y * there) / (moving + there));
				else if (rule == Rule.Lowest) merge.dst = Combine(a, b, Math.Min, Math.Min);
				else merge.dst = Combine(a, b, Math.Max, Math.Max);
				if (!merge.both && theirs != null && Near(merge.dst, b)) continue;
				if (merges == null) merges = new List<Merge>();
				merges.Add(merge);
			}
			return merges;
		}

		static Numbers Read(TagState tag)
		{
			return tag == null ? new Numbers() : new Numbers { i = tag.valueInt, l = tag.valueLong, f = tag.valueFloat, d = tag.valueDouble };
		}

		// whole: for the fields that hold whole numbers; real: for the fractions.
		static Numbers Combine(Numbers a, Numbers b, Func<double, double, double> whole, Func<double, double, double> real)
		{
			return new Numbers { i = (int)whole(a.i, b.i), l = (long)whole(a.l, b.l), f = (float)real(a.f, b.f), d = real(a.d, b.d) };
		}

		// As near as two fractions count as the same (Identity.Close).
		static bool Near(Numbers a, Numbers b)
		{
			return a.i == b.i && a.l == b.l && Math.Abs(a.f - b.f) <= 0.005 && Math.Abs(a.d - b.d) <= 0.005;
		}

		static void Put(GameItem item, string name, Numbers n)
		{
			Identity.SetTag(item, name, tag => { tag.Enable(); tag.valueInt = n.i; tag.valueLong = n.l; tag.valueFloat = n.f; tag.valueDouble = n.d; });
		}

		public static void Stacked(Plan plan)
		{
			if (plan == null) return;
			if (plan.merges != null)
			{
				foreach (Merge merge in plan.merges)
				{
					Put(plan.dst, merge.name, merge.dst);
					if (merge.both && plan.src.unitCount > 0) Put(plan.src, merge.name, merge.src);
				}
			}
			if (plan.dstEntries == null) return;
			if (plan.dst.unitCount == plan.dstEntries.Count) Set(plan.dst, plan.dstEntries);
			if (plan.src.unitCount > 0 && plan.src.unitCount == plan.srcEntries.Count) Set(plan.src, plan.srcEntries);
		}

		// After count units came off stack as part (GetSplitItem), or were used up (part null);
		// entries: the stack's before.
		public static void Split(GameItem stack, GameItem part, int count, List<string> entries)
		{
			if (part == stack) return;
			Rules.Scope scope = Rules.For(stack);
			if (scope.sums) Share(scope, stack, part, count);
			if (entries == null) return;
			int moving = Math.Min(count, entries.Count);
			int keep = entries.Count - moving;
			if (part != null) Set(part, entries.GetRange(keep, moving));
			Set(stack, entries.GetRange(0, keep));
		}

		// Of a total, the units that left take their share (the copy the game made of the stack
		// carries all of it) and the stack keeps the rest.
		static void Share(Rules.Scope scope, GameItem stack, GameItem part, int count)
		{
			double left = (double)count / Math.Max(1, stack.unitCount + count);
			foreach (string name in scope.merged)
			{
				TagState tag;
				if (scope.Of(name) != Rule.Sum || !stack.state.dict.TryGetValue(name, out tag) || tag == null) continue;
				Numbers all = Read(tag);
				Numbers share = Combine(all, all, (x, y) => Math.Round(x * left), (x, y) => x * left);
				if (part != null) Put(part, name, share);
				Put(stack, name, Combine(all, share, (x, y) => x - y, (x, y) => x - y));
			}
		}

		static bool Alike(Rules.Scope scope, GameItem a, GameItem b)
		{
			foreach (string name in TAGS)
			{
				if (Read(a, name) != Read(b, name)) return false;
			}
			foreach (string name in Named(scope))
			{
				if (Value(a, name) != Value(b, name)) return false;
			}
			return true;
		}

		// The kept tags that are written with their name: all but those kept by position.
		static string[] Named(Rules.Scope scope)
		{
			if (scope.named == null) scope.named = Array.FindAll(scope.kept, name => Array.IndexOf(TAGS, name) < 0);
			return scope.named;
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

		// One unit's values: those kept by position, then "name=value" for each named one the
		// item has, in order. Names and values are escaped, so ',', ';' and '=' only separate.
		static string Entry(GameItem item)
		{
			string[] values = new string[TAGS.Length];
			for (int i = 0; i < TAGS.Length; i++) values[i] = Uri.EscapeDataString(Read(item, TAGS[i]));
			string entry = string.Join(",", values);
			string[] names = Named(Rules.For(item));
			if (names.Length == 0) return entry;
			List<string> named = new List<string>();
			foreach (string name in names)
			{
				string value = Value(item, name);
				if (value != null) named.Add(Uri.EscapeDataString(name) + "=" + Uri.EscapeDataString(value));
			}
			if (named.Count == 0) return entry;
			named.Sort(StringComparer.Ordinal);
			return entry + "," + string.Join(",", named.ToArray());
		}

		// A named tag an entry does not mention is one the unit never had. One it mentions is
		// given back even if no rule names it any more (its mod is gone).
		static void Apply(GameItem item, string entry)
		{
			string[] parts = entry.Split(',');
			HashSet<string> given = null;
			int at = 0;
			foreach (string part in parts)
			{
				int sign = part.IndexOf('=');
				if (sign < 0)
				{
					if (at < TAGS.Length) Write(item, TAGS[at], Uri.UnescapeDataString(part));
					at++;
					continue;
				}
				string name = Uri.UnescapeDataString(part.Substring(0, sign));
				Give(item, name, Uri.UnescapeDataString(part.Substring(sign + 1)));
				if (given == null) given = new HashSet<string>();
				given.Add(name);
			}
			for (; at < TAGS.Length; at++) Write(item, TAGS[at], "");
			foreach (string name in Named(Rules.For(item)))
			{
				if (given == null || !given.Contains(name)) Drop(item, name);
			}
		}

		// ---- A named tag, whatever it holds ----
		// Only what is not the default, each with a letter, separated by '|': "e0" switched off,
		// i, l, f, d the numbers, "b1" the flag, and last "s" with the text to the end.
		// Null: the item has no such tag.
		static string Value(GameItem item, string name)
		{
			TagState tag;
			if (item.state == null || !item.state.dict.TryGetValue(name, out tag) || tag == null) return null;
			string text = tag.GetString();
			bool empty = tag.valueInt == 0 && tag.valueLong == 0L && tag.valueFloat == 0f && tag.valueDouble == 0.0 && !tag.valueBool && string.IsNullOrEmpty(text);
			if (empty) return tag.valueEnabled ? "" : null;
			System.Text.StringBuilder value = new System.Text.StringBuilder();
			if (!tag.valueEnabled) value.Append("e0|");
			if (tag.valueInt != 0) value.Append('i').Append(tag.valueInt.ToString(Identity.plain)).Append('|');
			if (tag.valueLong != 0L) value.Append('l').Append(tag.valueLong.ToString(Identity.plain)).Append('|');
			if (tag.valueFloat != 0f) value.Append('f').Append(tag.valueFloat.ToString("R", Identity.plain)).Append('|');
			if (tag.valueDouble != 0.0) value.Append('d').Append(tag.valueDouble.ToString("R", Identity.plain)).Append('|');
			if (tag.valueBool) value.Append("b1|");
			if (!string.IsNullOrEmpty(text)) value.Append('s').Append(text);
			return value.ToString();
		}

		static void Give(GameItem item, string name, string value)
		{
			bool on = true, flag = false;
			int i = 0;
			long l = 0L;
			float f = 0f;
			double d = 0.0;
			string text = "";
			int at = 0;
			while (at < value.Length)
			{
				if (value[at] == 's')
				{
					text = value.Substring(at + 1);
					break;
				}
				int end = value.IndexOf('|', at);
				if (end < 0) end = value.Length;
				string number = value.Substring(at + 1, end - at - 1);
				switch (value[at])
				{
					case 'e': on = number != "0"; break;
					case 'i': int.TryParse(number, NumberStyles.Integer, Identity.plain, out i); break;
					case 'l': long.TryParse(number, NumberStyles.Integer, Identity.plain, out l); break;
					case 'f': float.TryParse(number, NumberStyles.Float, Identity.plain, out f); break;
					case 'd': double.TryParse(number, NumberStyles.Float, Identity.plain, out d); break;
					case 'b': flag = number != "0"; break;
				}
				at = end + 1;
			}
			Identity.SetTag(item, name, tag =>
			{
				tag.valueEnabled = on;
				tag.valueInt = i;
				tag.valueLong = l;
				tag.valueFloat = f;
				tag.valueDouble = d;
				tag.valueBool = flag;
				tag.SetString(text);
			});
		}

		static void Drop(GameItem item, string name)
		{
			item.state.dict.Remove(name);
			if (item.modifiedState != null && item.modifiedState != item.state) item.modifiedState.dict.Remove(name);
		}

		// ---- A tag kept by position ----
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
				Drop(item, name);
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
