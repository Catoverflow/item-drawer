using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using HarmonyLib;

namespace ItemDrawer
{
	// What tells two items apart: which text explains it to the player (a why_ key of the
	// localization, or null when there is nothing to explain), the tag if it was a tag, the
	// two values in the order the items were given, and a line for the log.
	internal sealed class Diff
	{
		public string kind, tag, a, b, log;

		public Diff(string kind, string log, string a = null, string b = null, string tag = null)
		{
			this.kind = kind;
			this.log = log;
			this.a = a;
			this.b = b;
			this.tag = tag;
		}
	}

	// What can be stored, when two items are the same, and how a copy of one is made. The same:
	// everything the game saves for an item is equal (the fields below, types, tags), and the
	// price modifiers. Comparing, hashing, copying and writing down all go through `fields`.
	internal static class Identity
	{
		public static readonly CultureInfo plain = CultureInfo.InvariantCulture;

		// ---- What can be stored ----
		public static bool Storable(GameItem item)
		{
			return Refusal(item) == null;
		}

		// Why an item cannot go into a drawer: the text that says so (a why_ key; "" when there
		// is nothing to say), or null if it can.
		public static string Refusal(GameItem item)
		{
			if (item == null || string.IsNullOrEmpty(item.identifier) || item.identifier == Drawer.ITEM) return "";
			if (item is GameCharacterItem || HopperHelper.IsHopper(item)) return "why_kind";
			if (!GeneralHelper.IsItemOwned(item)) return "why_owned";
			// Animals, fish and eggs live: they eat, age, breed and die one by one.
			if (item.IsTag(HusbandryHelper.ANIMAL_ITEM_TAG) || item.IsTag(AquacultureHelper.FISH_ROE_TAG) || AquacultureHelper.IsFish(item)) return "why_alive";
			// What holds liquid or other things: only what the game lets into a container itself
			// (no machine, crate or backpack), and only empty unless the player chose otherwise.
			// In a drawer it stays as it went in (Drawer.Seal).
			// A liquid container by the game's own flag (taken off a bottle once wine ferments in it).
			List<GameInventory> grids = Contents.Grids(item);
			if (grids.Count > 0 || item.contentWindow != null || item.IsTag(LiquidContainerHelper.LIQUID_CONTAINER_TAG))
			{
				if (!Nests(item)) return "why_inventory";
				List<GameItem> inside = Contents.In(grids);
				if (inside.Count > 0 || !WaterHelper.IsEmpty(item))
				{
					// Experimental (Options.Filled): as they are, holding liquid and plain items only,
					// not a container that holds something itself.
					foreach (GameItem held in inside)
					{
						if (Refusal(held) != null || Contents.Any(held)) return Options.Filled ? "why_held" : "why_full";
					}
					if (!Options.Filled) return "why_full" + TRY;
				}
			}
			return null;
		}

		// After a reason: the experimental setting would let the item in (see Explain).
		public const string TRY = "+";

		// A reason in the player's language.
		public static string Explain(string reason)
		{
			if (!reason.EndsWith(TRY, StringComparison.Ordinal)) return Mod.Text(reason);
			return Mod.Text(reason.Substring(0, reason.Length - TRY.Length)) + "\n" + Mod.Text("why_try");
		}

		// The game's rule for what a container takes (ContainerHelper.CanContainerStoredItem,
		// and IsNestingAllowed for a package such as a seed packet), ownership aside.
		static bool Nests(GameItem item)
		{
			if (item.IsGameItemType("MACHINE")) return false;
			if (!item.IsTag(ContainerHelper.BACKPACK_TAG) && !item.IsTag(ContainerHelper.CONTAINER_TAG)) return true;
			return ContainerHelper.IsNestableDevice(item) || ContainerHelper.IsStorablePackage(item);
		}

		// ---- The scalar fields ----
		sealed class Field
		{
			public readonly string name, kind;
			readonly Func<GameItem, long> number;
			readonly Func<GameItem, string> text;
			// Puts back what Read gave; null for the sprite paths, which go on through SetSprite.
			public readonly Action<GameItem, string> write;

			public Field(string name, string kind, Func<GameItem, long> number, Func<GameItem, string> text, Action<GameItem, string> write)
			{
				this.name = name;
				this.kind = kind;
				this.number = number;
				this.text = text;
				this.write = write;
			}

			public bool Equal(GameItem a, GameItem b)
			{
				return number != null ? number(a) == number(b) : text(a) == text(b);
			}

			public int Hash(GameItem item)
			{
				return number != null ? number(item).GetHashCode() : (text(item) ?? "").GetHashCode();
			}

			public string Read(GameItem item)
			{
				return number != null ? number(item).ToString(plain) : text(item);
			}
		}

		static readonly Field[] fields =
		{
			new Field("unitValue", "why_value", i => i.unitValue, null, (i, v) => i.unitValue = long.Parse(v, plain)),
			new Field("unitBaseValue", "why_value", i => i.unitBaseValue, null, (i, v) => i.unitBaseValue = long.Parse(v, plain)),
			new Field("lateUnitValue", "why_value", i => i.lateUnitValue, null, (i, v) => i.lateUnitValue = long.Parse(v, plain)),
			new Field("backupUnitValue", "why_value", i => i.backupUnitValue, null, (i, v) => i.backupUnitValue = long.Parse(v, plain)),
			new Field("name", "why_name", null, i => i.name, (i, v) => i.name = v),
			new Field("shortDescription", "why_description", null, i => i.shortDescription, (i, v) => i.shortDescription = v),
			new Field("flavorText", "why_description", null, i => i.flavorText, (i, v) => i.flavorText = v),
			new Field("spritePath", "why_look", null, i => i.spritePath, null),
			new Field("spriteAtlasPath", "why_look", null, i => i.spriteAtlasPath, null),
		};

		// For writing an item down and reading it back (see Kind): name and value of each field
		// that can be put back.
		public static IEnumerable<KeyValuePair<string, string>> Values(GameItem item)
		{
			foreach (Field field in fields)
			{
				if (field.write != null) yield return new KeyValuePair<string, string>(field.name, field.Read(item));
			}
		}

		// A name this version does not know (written by a later one) is skipped.
		public static void Write(GameItem item, string name, string value)
		{
			foreach (Field field in fields)
			{
				if (field.name == name && field.write != null) field.write(item, value);
			}
		}

		// ---- The same, or not ----
		// Shape aside: version 0.1.0 took items out of a drawer with the wrong shape, and such an
		// item is put right by going back into a drawer of its kind.
		public static bool Same(GameItem a, GameItem b)
		{
			return Difference(a, b, false) == null;
		}

		// A picture's path as shown to the player: the file's name, where that tells the two apart.
		static string Tail(string path)
		{
			return string.IsNullOrEmpty(path) ? path : path.Substring(path.LastIndexOfAny(new[] { '/', '\\' }) + 1);
		}

		const int BRIEF = 40, LEAD = 12;

		static string Brief(string text, int from = 0)
		{
			if (string.IsNullOrEmpty(text)) return null;
			if (from > text.Length) from = text.Length;
			return (from > 0 ? "…" : "") + (text.Length - from <= BRIEF ? text.Substring(from) : text.Substring(from, BRIEF) + "…");
		}

		// Two values cut short for the player. Long ones that begin alike (another mod's record
		// of what a pack holds) are shown from a little before where they first differ.
		static void Apart(ref string a, ref string b)
		{
			int from = 0;
			if (a != null && b != null && (a.Length > BRIEF || b.Length > BRIEF))
			{
				int most = Math.Min(a.Length, b.Length);
				while (from < most && a[from] == b[from]) from++;
				from = Math.Max(0, from - LEAD);
			}
			a = Brief(a, from);
			b = Brief(b, from);
		}

		// What tells two items apart, or null if nothing does.
		public static Diff Difference(GameItem a, GameItem b, bool shape)
		{
			if (a == null || b == null || a == b) return new Diff(null, "same object");
			if (a.identifier != b.identifier) return new Diff(null, "id");
			foreach (Field field in fields)
			{
				if (field.Equal(a, b)) continue;
				// Shown with both values, but for the descriptions: too long for a line by the mouse.
				if (field.kind == "why_description") return new Diff(field.kind, field.name);
				string mine = field.Read(a), other = field.Read(b);
				if (field.kind == "why_look" && Tail(mine) != Tail(other)) { mine = Tail(mine); other = Tail(other); }
				Apart(ref mine, ref other);
				return new Diff(field.kind, field.name, mine, other);
			}
			if (shape && (a.shape.width != b.shape.width || a.shape.height != b.shape.height)) return new Diff("why_shape", "shape");
			if (Count(a.itemFeatures) > 0 || Count(b.itemFeatures) > 0)
			{
				string mine = Features(a), other = Features(b);
				if (mine != other) return new Diff("why_features", "features [" + mine + "] against [" + other + "]", Modifiers(a), Modifiers(b));
			}
			int types = Count(a.itemTypes);
			if (types != Count(b.itemTypes)) return new Diff("why_types", "types");
			for (int i = 0; i < types; i++)
			{
				if (!b.itemTypes.Contains(a.itemTypes[i])) return new Diff("why_types", "types");
			}
			return Uncovered(a.state, b.state, false) ?? Uncovered(b.state, a.state, true) ?? Contents.Difference(a, b);
		}

		static int Count<T>(List<T> list)
		{
			return list != null ? list.Count : 0;
		}

		// One number from everything Difference compares, shape and fractions aside. Fractions are
		// equal within TOLERANCE, which no rounding can follow, so items that differ only in them
		// share a number and Difference tells them apart.
		public static int Fingerprint(GameItem item)
		{
			return Fingerprint(item, true);
		}

		// What a fridge leaves on an item: its price modifiers, and the marks of the night it sets.
		static readonly HashSet<string> coldFeatures = new HashSet<string>
		{
			MachineFridge.CHILLED_FEATURE_ID, MachineFridge.FROZEN_FEATURE_ID, MachineFridge.ICE_COLD_FEATURE_ID, MachineFridge.LEGACY_FROZEN_DESSERT_FEATURE_ID,
		};
		static readonly HashSet<string> coldMarks = new HashSet<string>
		{
			MachineFridge.CHILLED_KEPT_COLD_TAG, MachineFridge.FROZEN_KEPT_FROZEN_TAG, MachineFridge.ICE_COLD_KEPT_TAG,
		};

		// cold: with what a fridge leaves on it. Without, for what a stored container holds
		// (Drawer.Differs): chilled or not, it is the same thing in there.
		public static int Fingerprint(GameItem item, bool cold)
		{
			unchecked
			{
				int number = item.identifier.GetHashCode();
				foreach (Field field in fields) number = number * 31 + field.Hash(item);
				int types = Count(item.itemTypes), hash = types;
				for (int i = 0; i < types; i++) hash += item.itemTypes[i].GetHashCode();
				number = number * 31 + hash;
				int tags = 0;
				foreach (KeyValuePair<string, TagState> pair in item.state.dict)
				{
					TagState tag = pair.Value;
					bool value;
					// A tag that holds only fractions may be absent from an equal item (near 0).
					if (!Counts(pair.Key, tag, out value) || !Whole(tag, value) || (!cold && coldMarks.Contains(pair.Key))) continue;
					int one = pair.Key.GetHashCode();
					one = one * 31 + (value ? 0 : (tag.valueEnabled ? 1 : 2));
					one = one * 31 + tag.valueInt;
					one = one * 31 + tag.valueLong.GetHashCode();
					one = one * 31 + (tag.valueBool ? 1 : 0);
					one = one * 31 + (tag.GetString() ?? "").GetHashCode();
					tags += one;
				}
				number = number * 31 + tags;
				string features = Count(item.itemFeatures) > 0 ? Features(item, cold) : "";
				return number * 31 + features.GetHashCode();
			}
		}

		// ---- Tags ----
		// The first tag of one that says something the other does not, or null.
		static Diff Uncovered(TagSystem one, TagSystem other, bool swapped)
		{
			foreach (KeyValuePair<string, TagState> pair in one.dict)
			{
				TagState tag = pair.Value;
				bool value;
				if (!Counts(pair.Key, tag, out value)) continue;
				TagState match;
				other.dict.TryGetValue(pair.Key, out match);
				if (match == null || (!value && tag.valueEnabled != match.valueEnabled) || tag.valueInt != match.valueInt || tag.valueLong != match.valueLong
					|| !Close(tag.valueFloat, match.valueFloat) || !Close(tag.valueDouble, match.valueDouble) || tag.valueBool != match.valueBool
					|| (tag.GetString() ?? "") != (match.GetString() ?? ""))
				{
					string mine = Short(swapped ? match : tag), theirs = Short(swapped ? tag : match);
					Apart(ref mine, ref theirs);
					return new Diff("why_tag", "tag " + pair.Key + " (" + Dump(tag) + " against " + Dump(match) + ")", mine, theirs, pair.Key);
				}
			}
			return null;
		}

		// Tags that are no difference, the one list of them. A pin: pinned items merged by hand lose
		// it (Drawer.Around); the automatic settings leave pinned items alone (Auto). Other mods' tags
		// that only repeat what is compared anyway, written on some items and not others.
		static readonly HashSet<string> ignored = new HashSet<string>
		{
			ItemPinHelper.PINNED_TAG,
			// A container's temperature: an emptied one keeps that of what was poured out, and a
			// full one drifts towards the room's. In a drawer all are as warm as their mean (Units.Warmth).
			ChemicalHelper.CONTAINER_TEMP_TAG,
			// Set on a container by what heats or cools it, for the second that follows.
			ChemicalHelper.HEATING_TAG,
			// What the water scanner last read off a container, shown on it: of equal liquids it
			// reads the same, so one that was scanned says it for all (Drawer.Return).
			WaterHelper.LAST_SCAN_RESULT_TAG,
			// Wine Berry Quality Badges: the grade of BERRY_CONDITION_INT, written when a berry is inspected.
			"WINE_BERRY_QUALITY_BADGES_GRADE_V1", "WINE_BERRY_QUALITY_BADGES_GRADE_V2",
		};

		// Whether a tag takes part in telling items apart, and whether it is one read for its
		// value. What an item was bought for is no difference (see Bought), nor what Units keeps per unit.
		public static bool Counts(string name, TagState tag, out bool value)
		{
			value = false;
			if (tag == null || name == Bought.TAG || ignored.Contains(name) || ItemDrawer.Units.Ignored(name, tag)) return false;
			value = IsValueTag(name);
			return HasContent(tag, value);
		}

		// Writes a tag into both of an item's tag lists without the game's ModifyTag, which
		// validates the item and redraws the grid around it.
		public static void SetTag(GameItem item, string name, Action<TagState> write)
		{
			write(item.state.GetTag(name));
			if (item.modifiedState != item.state) write(item.modifiedState.GetTag(name));
		}

		// Tags named by a value type (..._INT, ..._STRING) are read through GetTagReadonly, which
		// gives zero for a tag never written: for those only the values count, not the switch.
		// So it is with the amount of one liquid: the game writes a zero for every liquid it
		// knows onto each chemical item, and an item made before a mod added a liquid lacks that
		// tag and is still the same item.
		static bool IsValueTag(string name)
		{
			return Ends(name, "_INT") || Ends(name, "_LONG") || Ends(name, "_FLOAT") || Ends(name, "_DOUBLE") || Ends(name, "_STRING") || Ends(name, "_BOOL")
				|| IsLiquidAmount(name);
		}

		// Ordinal: EndsWith by the player's language made one comparison of two items cost 0.2 ms.
		static bool Ends(string name, string with)
		{
			return name.EndsWith(with, StringComparison.Ordinal);
		}

		// The tags that hold the amount of one liquid, as the game's list of liquids names them
		// (Liquid.currentPart). Mods add to that list, some only while a save is open, so the
		// names are read again when its length changes.
		static HashSet<string> amounts = new HashSet<string>();
		static int liquids = -1;
		static bool listed = true;

		public static bool IsLiquidAmount(string name)
		{
			if (listed)
			{
				try { ReadLiquids(); }
				// No list of liquids (outside the game): the names below still hold.
				catch (TypeInitializationException) { listed = false; }
			}
			// A liquid whose mod is switched off is no longer listed and its zeros stay on the
			// items made meanwhile: those go by the name the game gives every liquid's tag
			// (Liquid.SetIdentifier).
			return amounts.Contains(name) || name.StartsWith("CURRENT_PART_", StringComparison.Ordinal);
		}

		// On its own, so that a failing list is caught by the caller and not where this is compiled in.
		[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
		static void ReadLiquids()
		{
			List<Liquid> list = Liquid.Liquids;
			if (list == null || list.Count == liquids) return;
			HashSet<string> names = new HashSet<string>();
			foreach (Liquid liquid in list)
			{
				if (liquid != null && !string.IsNullOrEmpty(liquid.currentPart)) names.Add(liquid.currentPart);
			}
			amounts = names;
			liquids = list.Count;
		}

		static bool HasContent(TagState tag, bool value)
		{
			return Whole(tag, value) || !Close(tag.valueFloat, 0.0) || !Close(tag.valueDouble, 0.0);
		}

		// What a tag holds besides fractions.
		static bool Whole(TagState tag, bool value)
		{
			return (tag.valueEnabled && !value) || tag.valueInt != 0 || tag.valueLong != 0L || tag.valueBool || !string.IsNullOrEmpty(tag.GetString());
		}

		// Fractions drift and lose precision: a bottle's temperature settles towards the room's
		// and never quite gets there. Two that are within 0.005 count as the same.
		const double TOLERANCE = 0.005;

		static bool Close(double a, double b)
		{
			return a == b || Math.Abs(a - b) <= TOLERANCE;
		}

		// A tag in full, for the log.
		static string Dump(TagState tag)
		{
			if (tag == null) return "none";
			return (tag.valueEnabled ? "on" : "off") + " " + tag.valueInt + " " + tag.valueLong + " " + tag.valueFloat + " " + tag.valueDouble + " " + (tag.valueBool ? "true" : "false") + " '" + tag.GetString() + "'";
		}

		// A tag's value, short, for the player: the numbers and text it holds, "0" for one that
		// is only switched on.
		static string Short(TagState tag)
		{
			if (tag == null) return null;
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

		// ---- Price modifiers ----
		// Which price modifiers are part of what the item is: type Normale or Special (the game
		// takes the others off again) and stage Innate (Market and Final are the deal's).
		static bool Lasting(ItemFeature feature)
		{
			if (feature == null) return false;
			if (feature.featureType != ItemFeature.FeatureType.Normale && feature.featureType != ItemFeature.FeatureType.Special) return false;
			return feature.GetValueStage() == ItemFeature.ValueStage.Innate;
		}

		static readonly StringBuilder text = new StringBuilder();

		// The stand-in of an empty drawer is built from the item's id and has a new item's
		// modifiers; what it stands for had these.
		static readonly ConditionalWeakTable<GameItem, string> standIn = new ConditionalWeakTable<GameItem, string>();

		public static void StandsFor(GameItem template, string features)
		{
			if (features != null) standIn.Add(template, features);
		}

		// An item's lasting modifiers as text: equal text, equal modifiers. Check warns when the
		// game's class has a field this does not know. Saved in an empty drawer's tag (Kind.Pack):
		// a change to this text needs a new version there, or such drawers no longer know their item.
		public static string Features(GameItem item)
		{
			return Features(item, true);
		}

		static string Features(GameItem item, bool cold)
		{
			string known;
			if (standIn.TryGetValue(item, out known)) return known;
			if (Count(item.itemFeatures) == 0) return "";
			List<string> parts = new List<string>();
			foreach (ItemFeature feature in item.itemFeatures)
			{
				if (!Lasting(feature) || (!cold && coldFeatures.Contains(feature.identifier))) continue;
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

		// ---- Telling the player and the log ----
		// One line per kind of item and reason, for when a pair that looks identical is refused.
		static readonly HashSet<string> told = new HashSet<string>();

		// what: the kind of reason, without the values that differ.
		public static void Tell(GameItem item, string reason, string what)
		{
			Note(item.identifier + ": " + what, item.identifier + " not paired: " + reason);
		}

		// A line the log gets once.
		public static void Note(string key, string line)
		{
			if (told.Add(key)) Mod.log.Log(line);
		}

		// Why this item will not go with that one, in the player's language; null when it would
		// (or when the two are not even the same kind of thing, which needs no explaining).
		// offered: the game has a use for the drop (one bottle poured into another) and the
		// reason goes under that. A container refused for what it holds is then explained only
		// to a player who stacks filled ones: to anyone else it is a pour and nothing more.
		public static string WhyNot(GameItem dragged, GameItem hovered, bool offered = false)
		{
			if (!Drawer.enabled || dragged == null || hovered == null || dragged == hovered) return null;
			if (Drawer.IsDrawer(dragged) || Drawer.Inert(dragged)) return null;
			GameItem kind;
			bool pairing = false;
			Box box = Drawer.Of(hovered);
			if (box != null) kind = Kind.Of(box);
			else if (Drawer.Inert(hovered)) kind = hovered;
			else
			{
				if (hovered.unitCount != 1 || dragged.unitCount != 1 || !(hovered.parentInventory is GameGridInventory)) return null;
				kind = hovered;
				pairing = true;
			}
			if (kind == null || kind.identifier != dragged.identifier) return null;

			string refusal = Refusal(dragged) ?? (pairing ? Refusal(kind) : null);
			// What is never stored for its kind (a machine, a crate, a hopper) needs no word: one
			// dropped on another was not meant for a drawer (a fridge on a fridge is put into it).
			if (refusal == "why_kind" || refusal == "why_inventory") return null;
			if (refusal != null) return refusal == "" || (offered && !Options.Filled && refusal.StartsWith("why_full", StringComparison.Ordinal)) ? null : Explain(refusal);
			Diff diff = Difference(dragged, kind, pairing);
			if (diff == null || diff.kind == null) return null;
			string none = Mod.Text("why_none");
			if (diff.tag != null) return Mod.Text(diff.kind, diff.tag, diff.a ?? none, diff.b ?? none);
			return Mod.Text(diff.kind, diff.a ?? none, diff.b ?? none);
		}

		// ---- Copying ----
		// A field-for-field copy of an object: the game's modifier class keeps half of itself private.
		static readonly Func<object, object> shallow = (Func<object, object>)Delegate.CreateDelegate(typeof(Func<object, object>), AccessTools.Method(typeof(object), "MemberwiseClone"));

		// A split builds a fresh item from the id. Make it the stored item's twin.
		public static void Copy(GameItem from, GameItem to)
		{
			Put(Take(from, false), to);
		}

		// What makes one item another's twin, taken off the item: all that Copy copies and
		// nothing else, so that whatever is kept of an item (Drawer.Model) is what a copy of it gets.
		public sealed class Cast
		{
			public string id;
			public TagSystem state;
			public string[] values;     // one for each of fields; null where it cannot be put back
			public List<string> types;
			public List<ItemFeature> features;
			public GridShape shape, modifiedShape;
			public bool modSprite;
			public string atlas, sprite;
		}

		// keep: the cast outlives what the item is now, so it gets copies of its own. Otherwise
		// it only points at the item's parts, for a Put right away.
		public static Cast Take(GameItem from, bool keep)
		{
			Cast cast = new Cast { id = from.identifier, values = new string[fields.Length], modSprite = from.useSpriteFromMod, atlas = from.spriteAtlasPath, sprite = from.spritePath };
			for (int i = 0; i < fields.Length; i++)
			{
				if (fields[i].write != null) cast.values[i] = fields[i].Read(from);
			}
			cast.state = keep ? Tags(from.state) : from.state;
			cast.types = from.itemTypes == null ? null : keep ? new List<string>(from.itemTypes) : from.itemTypes;
			cast.features = new List<ItemFeature>();
			if (from.itemFeatures != null)
			{
				foreach (ItemFeature feature in from.itemFeatures)
				{
					if (Lasting(feature)) cast.features.Add(keep ? Feature(feature) : feature);
				}
			}
			cast.shape = keep ? from.shape.Clone() : from.shape;
			cast.modifiedShape = keep ? from.modifiedShape.Clone() : from.modifiedShape;
			return cast;
		}

		// Everything written is a copy of its own: one cast serves many items.
		public static void Put(Cast from, GameItem to)
		{
			to.state = Tags(from.state);
			// An item's own two lists do share their tags, as in the game.
			to.modifiedState = to.state.Clone();
			for (int i = 0; i < fields.Length; i++)
			{
				if (fields[i].write != null) fields[i].write(to, from.values[i]);
			}
			to.itemTypes = from.types != null ? new List<string>(from.types) : new List<string>();
			// The modifiers too, each a copy of its own.
			if (to.itemFeatures == null) to.itemFeatures = new List<ItemFeature>();
			to.itemFeatures.Clear();
			foreach (ItemFeature feature in from.features)
			{
				ItemFeature copy = Feature(feature);
				copy.parentItemUniqueId = to.GetUniqueID();
				to.itemFeatures.Add(copy);
			}
			// Sized variants (a large dream cap) share an id and differ in sprite and shape.
			// The slot the copy goes to was measured with the stored item's shape.
			to.shape = from.shape.Clone();
			to.modifiedShape = from.modifiedShape.Clone();
			// Looked up again even with the same paths: the fresh item's picture was resolved while
			// its factory ran, perhaps from tags the factory rolled.
			to.useSpriteFromMod = from.modSprite;
			to.SetSprite(from.atlas, from.sprite);
			// What the factory put into a container. What a copy holds is the drawer's to say
			// (Drawer.Restore).
			Contents.Clear(to);
			Loaded(to);
		}

		// Tag by tag: TagSystem.Clone leaves both lists pointing at the same tags.
		static TagSystem Tags(TagSystem from)
		{
			TagSystem state = new TagSystem();
			foreach (KeyValuePair<string, TagState> pair in from.dict)
			{
				state.dict[pair.Key] = pair.Value != null ? pair.Value.Clone() : null;
			}
			return state;
		}

		static ItemFeature Feature(ItemFeature feature)
		{
			ItemFeature copy = (ItemFeature)shallow(feature);
			if (copy.fakeCondition != null) copy.fakeCondition = (ItemCondition)shallow(copy.fakeCondition);
			if (copy.realCondition != null) copy.realCondition = (ItemCondition)shallow(copy.realCondition);
			return copy;
		}

		// Gives one item the picture of another; true if that changed anything. useSpriteFromMod
		// is not saved and a drawer's factory cannot know it: taken from what it holds.
		public static bool Look(GameItem to, GameItem from)
		{
			if (to.spritePath == from.spritePath && to.spriteAtlasPath == from.spriteAtlasPath && to.useSpriteFromMod == from.useSpriteFromMod) return false;
			to.useSpriteFromMod = from.useSpriteFromMod;
			to.SetSprite(from.spriteAtlasPath, from.spritePath);
			return true;
		}

		// A fresh item with state put on it is a loaded item: the game then calls onLoaded (a
		// fermented wine bottle becomes a drink).
		public static void Loaded(GameItem item)
		{
			if (item.onLoaded == null) return;
			try { item.onLoaded(item); }
			catch (Exception e) { Mod.log.Error("loaded " + item.identifier + ": " + e); }
		}

		// ---- Has the game changed under this? ----
		// A field the game adds later is one this mod does not compare: logged at start.

		const string SAVED = "_keys,_values,backupUnitValue,childItemInventoryNode,childItems,flavorText,identifier,itemModifiedShape,itemShape,itemState,itemType,itemTypes,lateUnitValue,name,shortDescription,spriteAtlasPath,spritePath,tempLink,uniqueId,unitBaseValue,unitCount,unitValue,uuid";
		const string FEATURE = "<category>k__BackingField,<identifier>k__BackingField,<isFeatureMatch>k__BackingField,actualDisplay,customIntValue1,fakeCondition,featureType,initiallyShown,isDisabled,isExposable,isExposing,isFeatureDiscovered,isFeatureExposed,isPublicHidden,parentItemUniqueId,preExposeValueModifier,publicDisplay,realCondition,removedByTool,useCondition,usePreExposeValue,valueModifier,valueStage";
		const string CONDITION = "category,compareValue,customValue,display,hiddenAsPublic,identifier,isTransformative,modValue,modValueDisplay,onActivateActionId";
		const string TAG = "<identifier>k__BackingField,<identifierName>k__BackingField,internalValueString,valueBool,valueDouble,valueEnabled,valueFloat,valueInt,valueLong";

		const BindingFlags ALL = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

		public static void Check()
		{
			try
			{
				Check("SaveItemNode", typeof(SaveItemNode).GetFields(ALL), SAVED);
				Check("ItemFeature", typeof(ItemFeature).GetFields(ALL), FEATURE);
				Check("ItemCondition", typeof(ItemCondition).GetFields(ALL), CONDITION);
				Check("TagState", typeof(TagState).GetFields(ALL), TAG);
			}
			catch (Exception e)
			{
				Mod.Fail("check", e);
			}
		}

		static void Check(string type, FieldInfo[] found, string known)
		{
			HashSet<string> names = new HashSet<string>(known.Split(','));
			List<string> added = new List<string>();
			foreach (FieldInfo field in found)
			{
				if (!names.Contains(field.Name)) added.Add(field.Name);
			}
			if (added.Count > 0) Mod.log.Warning("The game's " + type + " has fields this version does not know (" + string.Join(", ", added.ToArray()) + "). Items that differ only in those would share a drawer.");
		}
	}
}
