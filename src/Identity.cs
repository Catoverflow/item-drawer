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

	// What can be stored, when two items are the same, and how a copy of one is made.
	//
	// Two items are the same when everything the game saves for an item is equal, the item's
	// own ids and count aside. That is, per item (the game's SaveItemNode): the scalar fields
	// listed in `fields` below, the item types, the tags, and the shape; and the price
	// modifiers, which the game does not save but rebuilds, and which carry state of their own.
	// Comparing, hashing, copying and writing an item down all go through the same list, so a
	// field added to it is added to all four.
	internal static class Identity
	{
		public static readonly CultureInfo plain = CultureInfo.InvariantCulture;

		// ------------------------------------------------------------------------------
		// What can be stored
		// ------------------------------------------------------------------------------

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
			if (item.IsTag("ANIMAL_ITEM_TAG") || item.IsTag("FISH_ROE_TAG") || AquacultureHelper.IsFish(item)) return "why_alive";
			// Liquid containers keep their contents in tags and are refilled in place.
			// By the game's own flag, which it takes off a bottle once wine is fermenting in it:
			// wine, fermenting or finished, is goods, not a container, though it keeps its capacity tag.
			if (item.IsTag("LIQUID_CONTAINER_TAG")) return "why_liquid";
			// Nothing that holds other things: containers, machines, weapons with parts.
			if (item.contentWindow != null || GraphUtils.FindChildrenType<GameInventory>(item).Count > 0) return "why_inventory";
			return null;
		}

		// ------------------------------------------------------------------------------
		// The scalar fields
		// ------------------------------------------------------------------------------

		sealed class Field
		{
			public readonly string name, kind;
			readonly Func<GameItem, long> number;
			readonly Action<GameItem, long> setNumber;
			readonly Func<GameItem, string> text;
			readonly Action<GameItem, string> setText;

			public Field(string name, string kind, Func<GameItem, long> get, Action<GameItem, long> set)
			{
				this.name = name;
				this.kind = kind;
				number = get;
				setNumber = set;
			}

			public Field(string name, string kind, Func<GameItem, string> get, Action<GameItem, string> set)
			{
				this.name = name;
				this.kind = kind;
				text = get;
				setText = set;
			}

			// Without a setter: part of the item's look, which is put on through SetSprite.
			public bool Settable { get { return setNumber != null || setText != null; } }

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

			public void Write(GameItem item, string value)
			{
				if (setNumber != null) setNumber(item, long.Parse(value, plain));
				else if (setText != null) setText(item, value);
			}

			public void Copy(GameItem from, GameItem to)
			{
				if (setNumber != null) setNumber(to, number(from));
				else if (setText != null) setText(to, text(from));
			}
		}

		static readonly Field[] fields =
		{
			new Field("unitValue", "why_value", i => i.unitValue, (i, v) => i.unitValue = v),
			new Field("unitBaseValue", "why_value", i => i.unitBaseValue, (i, v) => i.unitBaseValue = v),
			new Field("lateUnitValue", "why_value", i => i.lateUnitValue, (i, v) => i.lateUnitValue = v),
			new Field("backupUnitValue", "why_value", i => i.backupUnitValue, (i, v) => i.backupUnitValue = v),
			new Field("name", "why_name", i => i.name, (i, v) => i.name = v),
			new Field("shortDescription", "why_description", i => i.shortDescription, (i, v) => i.shortDescription = v),
			new Field("flavorText", "why_description", i => i.flavorText, (i, v) => i.flavorText = v),
			new Field("spritePath", "why_name", i => i.spritePath, null),
			new Field("spriteAtlasPath", "why_name", i => i.spriteAtlasPath, null),
		};

		// For writing an item down and reading it back (see Kind): the fields by name.
		public static IEnumerable<string> Names()
		{
			foreach (Field field in fields)
			{
				if (field.Settable) yield return field.name;
			}
		}

		public static string Read(GameItem item, string name)
		{
			foreach (Field field in fields)
			{
				if (field.name == name) return field.Read(item);
			}
			return null;
		}

		// A name this version does not know (written by a later one) is skipped.
		public static void Write(GameItem item, string name, string value)
		{
			foreach (Field field in fields)
			{
				if (field.name == name) field.Write(item, value);
			}
		}

		// ------------------------------------------------------------------------------
		// The same, or not
		// ------------------------------------------------------------------------------

		// Shape aside: version 0.1.0 took items out of a drawer with the wrong shape, and such an
		// item is put right by going back into a drawer of its kind.
		public static bool Same(GameItem a, GameItem b)
		{
			return Difference(a, b, false) == null;
		}

		// What tells two items apart, or null if nothing does.
		public static Diff Difference(GameItem a, GameItem b, bool shape)
		{
			if (a == null || b == null || a == b) return new Diff(null, "same object");
			if (a.identifier != b.identifier) return new Diff(null, "id");
			foreach (Field field in fields)
			{
				if (field.Equal(a, b)) continue;
				bool value = field.kind == "why_value";
				return new Diff(field.kind, field.name, value ? field.Read(a) : null, value ? field.Read(b) : null);
			}
			if (shape && (a.shape.width != b.shape.width || a.shape.height != b.shape.height)) return new Diff("why_shape", "shape");
			if (Count(a.itemFeatures) > 0 || Count(b.itemFeatures) > 0)
			{
				string mine = Features(a), other = Features(b);
				if (mine != other) return new Diff("why_features", "features [" + mine + "] against [" + other + "]", Modifiers(a), Modifiers(b));
			}
			if (Count(a.itemTypes) != Count(b.itemTypes)) return new Diff("why_types", "types");
			if (a.itemTypes != null)
			{
				foreach (string type in a.itemTypes)
				{
					if (!b.itemTypes.Contains(type)) return new Diff("why_types", "types");
				}
			}
			return Uncovered(a.state, b.state, false) ?? Uncovered(b.state, a.state, true);
		}

		static int Count<T>(List<T> list)
		{
			return list != null ? list.Count : 0;
		}

		// One number from everything Difference compares, shape aside: items that are the
		// same have the same number. Fractions go in rounded to two places, a hundred times
		// coarser than the tolerance they are compared with, so two that count as equal almost
		// always round alike; the rare pair that straddles a rounding step is simply not found
		// as a twin.
		public static int Fingerprint(GameItem item)
		{
			unchecked
			{
				int number = item.identifier.GetHashCode();
				foreach (Field field in fields) number = number * 31 + field.Hash(item);
				int types = Count(item.itemTypes);
				if (item.itemTypes != null)
				{
					foreach (string type in item.itemTypes) types += type.GetHashCode();
				}
				number = number * 31 + types;
				int tags = 0;
				foreach (KeyValuePair<string, TagState> pair in item.state.dict)
				{
					TagState tag = pair.Value;
					bool value;
					if (!Counts(pair.Key, tag, out value)) continue;
					int one = pair.Key.GetHashCode();
					one = one * 31 + (value ? 0 : (tag.valueEnabled ? 1 : 2));
					one = one * 31 + tag.valueInt;
					one = one * 31 + tag.valueLong.GetHashCode();
					one = one * 31 + Math.Round((double)tag.valueFloat, 2).GetHashCode();
					one = one * 31 + Math.Round(tag.valueDouble, 2).GetHashCode();
					one = one * 31 + (tag.valueBool ? 1 : 0);
					one = one * 31 + (tag.GetString() ?? "").GetHashCode();
					tags += one;
				}
				number = number * 31 + tags;
				string features = Count(item.itemFeatures) > 0 ? Features(item) : "";
				return number * 31 + features.GetHashCode();
			}
		}

		// ------------------------------------------------------------------------------
		// Tags
		// ------------------------------------------------------------------------------

		// The first tag of one that says something the other does not, or null.
		static Diff Uncovered(TagSystem one, TagSystem other, bool swapped)
		{
			foreach (KeyValuePair<string, TagState> pair in one.dict)
			{
				TagState tag = pair.Value;
				bool value;
				if (!Counts(pair.Key, tag, out value)) continue;
				TagState match;
				if (!other.dict.TryGetValue(pair.Key, out match) || match == null)
				{
					return new Diff("why_tag", "tag " + pair.Key + " (" + Dump(tag) + " against none)", swapped ? null : Short(tag), swapped ? Short(tag) : null, pair.Key);
				}
				if ((!value && tag.valueEnabled != match.valueEnabled) || tag.valueInt != match.valueInt || tag.valueLong != match.valueLong
					|| !Close(tag.valueFloat, match.valueFloat) || !Close(tag.valueDouble, match.valueDouble) || tag.valueBool != match.valueBool
					|| (tag.GetString() ?? "") != (match.GetString() ?? ""))
				{
					return new Diff("why_tag", "tag " + pair.Key + " (" + Dump(tag) + " against " + Dump(match) + ")", Short(swapped ? match : tag), Short(swapped ? tag : match), pair.Key);
				}
			}
			return null;
		}

		// Whether a tag takes part in telling items apart, and whether it is one read for its
		// value. What an item was bought for is no difference (see Bought).
		public static bool Counts(string name, TagState tag, out bool value)
		{
			value = false;
			if (tag == null || name == Bought.TAG) return false;
			value = IsValueTag(name);
			return HasContent(tag, value);
		}

		// Writes a tag straight into both of an item's tag lists. The game's own ModifyTag
		// validates the item, which redraws the grid around it; for the mod's bookkeeping,
		// done on every item moved, that is the cost the mod exists to avoid.
		public static void SetTag(GameItem item, string name, Action<TagState> write)
		{
			write(item.state.GetTag(name));
			if (item.modifiedState != item.state) write(item.modifiedState.GetTag(name));
		}

		// A tag is a switch and a set of values in one. The game names the ones that are there
		// for their value by its type (..._INT, ..._STRING and so on) and reads them through
		// GetTagReadonly, which gives the same zero for a tag that was never written as for one
		// that was written with zero. So for those only the values count: one that is merely
		// switched on (a scratch value set to 0 at some point, as on a module node that was
		// once evaluated) says nothing. For every other tag the switch is the content.
		static bool IsValueTag(string name)
		{
			return name.EndsWith("_INT") || name.EndsWith("_LONG") || name.EndsWith("_FLOAT") || name.EndsWith("_DOUBLE") || name.EndsWith("_STRING") || name.EndsWith("_BOOL");
		}

		static bool HasContent(TagState tag, bool value)
		{
			return (tag.valueEnabled && !value) || tag.valueInt != 0 || tag.valueLong != 0L || !Close(tag.valueFloat, 0.0)
				|| !Close(tag.valueDouble, 0.0) || tag.valueBool || !string.IsNullOrEmpty(tag.GetString());
		}

		// Fractions drift: a bottle's temperature settles towards the room's and never quite
		// gets there. Two that are within a ten-thousandth count as the same.
		const double TOLERANCE = 0.0001;

		static bool Close(double a, double b)
		{
			return a == b || Math.Abs(a - b) <= TOLERANCE;
		}

		// A tag in full, for the log.
		static string Dump(TagState tag)
		{
			return (tag.valueEnabled ? "on" : "off") + " " + tag.valueInt + " " + tag.valueLong + " " + tag.valueFloat + " " + tag.valueDouble + " " + (tag.valueBool ? "true" : "false") + " '" + tag.GetString() + "'";
		}

		// A tag's value, short, for the player: the numbers and text it holds, "0" for one that
		// is only switched on.
		static string Short(TagState tag)
		{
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

		// ------------------------------------------------------------------------------
		// Price modifiers
		// ------------------------------------------------------------------------------

		// Which of an item's price modifiers are part of what the item is. No list of names: the
		// game marks every modifier twice, with a type and with the stage of the price it acts
		// on, and whoever adds a modifier (a mod too) sets both.
		//   stage Innate: a property of the item (durability, taste, purity, wine quality,
		//     genuine or counterfeit, chilled). Market and Final are the market's and the deal's:
		//     events, retail and contraband mark-ups, discounts, bargaining.
		//   type Normale or Special: stays. The other types are the ones the game itself takes
		//     off again when the item leaves the counter or the customer leaves.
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

		// An item's lasting modifiers as text: equal text, equal modifiers. Written out from the
		// modifier's fields by hand, because half of them are private and read through methods;
		// Check below warns when the game's class has grown a field this does not know.
		public static string Features(GameItem item)
		{
			string known;
			if (standIn.TryGetValue(item, out known)) return known;
			if (Count(item.itemFeatures) == 0) return "";
			List<string> parts = new List<string>();
			foreach (ItemFeature feature in item.itemFeatures)
			{
				if (!Lasting(feature)) continue;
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

		// ------------------------------------------------------------------------------
		// Telling the player and the log
		// ------------------------------------------------------------------------------

		// One line per kind of item and reason, for when a pair that looks identical is refused.
		static readonly HashSet<string> told = new HashSet<string>();

		public static void Tell(GameItem item, string reason)
		{
			if (told.Add(item.identifier + ": " + reason)) Mod.log.Log(item.identifier + " not paired: " + reason);
		}

		// Why this item will not go with that one, in the player's language; null when it would
		// (or when the two are not even the same kind of thing, which needs no explaining).
		public static string WhyNot(GameItem dragged, GameItem hovered)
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
			if (refusal != null) return refusal == "" ? null : Mod.Text(refusal);
			Diff diff = Difference(dragged, kind, pairing);
			if (diff == null || diff.kind == null) return null;
			string none = Mod.Text("why_none");
			if (diff.tag != null) return Mod.Text(diff.kind, diff.tag, diff.a ?? none, diff.b ?? none);
			return Mod.Text(diff.kind, diff.a ?? none, diff.b ?? none);
		}

		// ------------------------------------------------------------------------------
		// Copying
		// ------------------------------------------------------------------------------

		// A field-for-field copy of an object: the game's modifier class keeps half of itself private.
		static readonly Func<object, object> shallow = (Func<object, object>)Delegate.CreateDelegate(typeof(Func<object, object>), AccessTools.Method(typeof(object), "MemberwiseClone"));

		// A split builds a fresh item from the id. Make it the stored item's twin.
		public static void Copy(GameItem from, GameItem to)
		{
			// Tag by tag. The game's TagSystem.Clone copies the list and leaves both lists pointing
			// at the same tags, so that a change to one item (sold: no longer owned; used: less
			// durable) would change the stack it came from and everything else taken from it.
			TagSystem state = new TagSystem();
			foreach (KeyValuePair<string, TagState> pair in from.state.dict)
			{
				state.dict[pair.Key] = pair.Value != null ? pair.Value.Clone() : null;
			}
			to.state = state;
			// An item's own two lists do share their tags, as in the game.
			to.modifiedState = state.Clone();
			foreach (Field field in fields) field.Copy(from, to);
			to.itemTypes = from.itemTypes != null ? new List<string>(from.itemTypes) : new List<string>();
			// The modifiers too, each a copy of its own: a harvested plant's taste, say, is not
			// what a new item of that id is built with.
			if (to.itemFeatures == null) to.itemFeatures = new List<ItemFeature>();
			to.itemFeatures.Clear();
			if (from.itemFeatures != null)
			{
				foreach (ItemFeature feature in from.itemFeatures)
				{
					if (!Lasting(feature)) continue;
					ItemFeature copy = (ItemFeature)shallow(feature);
					if (copy.fakeCondition != null) copy.fakeCondition = (ItemCondition)shallow(copy.fakeCondition);
					if (copy.realCondition != null) copy.realCondition = (ItemCondition)shallow(copy.realCondition);
					copy.parentItemUniqueId = to.GetUniqueID();
					to.itemFeatures.Add(copy);
				}
			}
			// Sized variants (a large dream cap) share an id and differ in sprite and shape.
			// The slot the copy goes to was measured with the stored item's shape.
			to.shape = from.shape.Clone();
			to.modifiedShape = from.modifiedShape.Clone();
			// The picture is looked up again even when its paths are the same. The fresh item
			// already has one, resolved while its factory ran, and a mod may have chosen it by
			// the tags the factory rolled (a berry's condition) and not by the ones copied here.
			to.useSpriteFromMod = from.useSpriteFromMod;
			to.SetSprite(from.spriteAtlasPath, from.spritePath);
			Loaded(to);
		}

		// Gives one item the picture of another; true if that changed anything. A picture is the
		// two sprite paths and, for one that a mod supplies, the flag that says the atlas path is
		// that mod's id (GameItem.SetSpriteAndShapeFromMod). The game does not save the flag: the
		// item's own factory sets it again on load. A drawer comes from this mod's factory, so
		// it has to take the flag from what it holds, or the picture is looked for in an atlas
		// of that name and not found.
		public static bool Look(GameItem to, GameItem from)
		{
			if (to.spritePath == from.spritePath && to.spriteAtlasPath == from.spriteAtlasPath && to.useSpriteFromMod == from.useSpriteFromMod) return false;
			to.useSpriteFromMod = from.useSpriteFromMod;
			to.SetSprite(from.spriteAtlasPath, from.spritePath);
			return true;
		}

		// A fresh item with saved state put on it is what the game has after loading a save,
		// and there it lets the item finish itself: a wine bottle that finds itself fermented
		// drops its ingredient window and becomes a drink. The same hook, for the same reason.
		public static void Loaded(GameItem item)
		{
			if (item.onLoaded == null) return;
			try { item.onLoaded(item); }
			catch (Exception e) { Mod.log.Error("loaded " + item.identifier + ": " + e); }
		}

		// ------------------------------------------------------------------------------
		// Has the game changed under this?
		// ------------------------------------------------------------------------------
		//
		// The lists above are written against the game's classes as they were. A field the game
		// adds later is one this mod does not compare: two items that differ only there would
		// share a drawer and come out alike. That cannot be seen from outside, so at start the
		// classes are read and anything new is written to the log.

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
