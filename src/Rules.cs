using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace ItemDrawer
{
	// What a tag means for stacking. In order of strictness: where two mods say different
	// things about one tag, the stricter holds.
	internal enum Rule
	{
		Differ,     // the default: items that differ in it do not share a drawer
		Ignore,     // no difference, and not kept: a unit that leaves has the stored item's
		Average,    // no difference: stacked, all units have the mean
		Allow,      // no difference: each unit keeps its own and has it back when it leaves (Units)
		Reject,     // an item with this tag does not go into a drawer
	}

	// The one list of what tags mean: the drawer's own rules for the game's tags, and what other
	// mods declare for theirs (Api, key "tag"). For an item, what its own mod declared comes
	// first, then what any mod declared, then the drawer's own.
	internal static class Rules
	{
		// The names a mod declares by.
		static readonly Dictionary<string, Rule> names = new Dictionary<string, Rule>
		{
			{ "allow", Rule.Allow }, { "ignore", Rule.Ignore }, { "reject", Rule.Reject },
			{ "merge_average", Rule.Average },
		};

		static readonly Dictionary<string, Rule> builtin = new Dictionary<string, Rule>
		{
			// A pin: pinned items merged by hand lose it (Drawer.Around); the automatic settings
			// leave pinned items alone (Auto).
			{ ItemPinHelper.PINNED_TAG, Rule.Ignore },
			// What an item was bought for, which the game reads for the run's figures when it is
			// sold. A sum shared out again among the units that leave gave them different prices
			// (whole numbers), and equal items stopped being equal: packs made of them differed.
			{ PlayerStore.BOUGHT_PRICE_TAG, Rule.Ignore },
			// A container's temperature: an emptied one keeps that of what was poured out, and a
			// full one drifts towards the room's. It is read while the container lies in the
			// drawer (the reactions of the stored one stand for every unit's), so the units share
			// one: the mean of what each brought, as liquids poured together do.
			{ ChemicalHelper.CONTAINER_TEMP_TAG, Rule.Average },
			// Set on a container by what heats or cools it, for the second that follows.
			{ ChemicalHelper.HEATING_TAG, Rule.Ignore },
			// What the water scanner last read off a container, shown on it: of equal liquids it
			// reads the same, so one that was scanned says it for all (Drawer.Rejoin).
			{ WaterHelper.LAST_SCAN_RESULT_TAG, Rule.Ignore },
			// Wine Berry Quality Badges: the grade of BERRY_CONDITION_INT, written when a berry is inspected.
			{ "WINE_BERRY_QUALITY_BADGES_GRADE_V1", Rule.Ignore }, { "WINE_BERRY_QUALITY_BADGES_GRADE_V2", Rule.Ignore },
			// Each matters only once the unit is out of the drawer.
			// PRINTED_MATERIALS_STRING (1.0.1): what a 3D print spent, read when it is taken apart.
			{ MachinePrinter.PRINTED_MATERIALS_STRING, Rule.Allow },
			// An injector's own number, shown on inspection; whether it is genuine is in the
			// ISSUE_ tags and the condition modifier, which are still compared.
			{ InsInjectorHelper.INJECTOR_SERIAL, Rule.Allow },
			// A berry's random picture (0-2); the quality is BERRY_CONDITION_INT.
			{ WineHelper.BERRY_VISUAL_VARIANT_INT, Rule.Allow },
			// Declared here for mods that do not declare for themselves, and taken out once they do.
			// Probably Personal: who put an item on the counter and what was paid for it, read
			// when a fake among them is found out; MC_FAKE_FOUND stays a difference.
			{ "MC_FAKE_SELLER", Rule.Allow }, { "MC_FAKE_PAID", Rule.Allow },
			// Wild's Network Expanded: what a seller it sends asks for an item, and the markup.
			// Read while the item is the seller's; switched off when it is bought, the numbers stay.
			{ "local.wilde_progression..market_asking_price", Rule.Ignore }, { "local.wilde_progression..market_price_multiplier", Rule.Ignore },
		};

		// The rules in force for the items of one mod, or (general) for all other items.
		public sealed class Scope
		{
			public readonly Dictionary<string, Rule> rules;
			public readonly string[] kept = none;      // Allow: what Units keeps per unit
			public readonly string[] merged = none;    // Average
			public readonly string[] rejected = none;
			readonly string[] rejecters = none;        // the mod that said so, for each of rejected
			public string[] named;   // of kept, those Units writes with their name (Units.Named)

			static readonly string[] none = new string[0];

			// by: the mod that declared a tag's rule, where one did.
			public Scope(Dictionary<string, Rule> rules, Dictionary<string, string> by = null)
			{
				this.rules = rules;
				List<string> keep = new List<string>(), merge = new List<string>(), reject = new List<string>();
				foreach (KeyValuePair<string, Rule> pair in rules)
				{
					if (pair.Value == Rule.Allow) keep.Add(pair.Key);
					else if (pair.Value == Rule.Reject) reject.Add(pair.Key);
					else if (pair.Value != Rule.Ignore && pair.Value != Rule.Differ) merge.Add(pair.Key);
				}
				// In one order always: Units writes them down in it.
				keep.Sort(StringComparer.Ordinal);
				merge.Sort(StringComparer.Ordinal);
				if (keep.Count > 0) kept = keep.ToArray();
				if (merge.Count > 0) merged = merge.ToArray();
				if (reject.Count == 0) return;
				rejected = reject.ToArray();
				rejecters = new string[rejected.Length];
				for (int i = 0; i < rejected.Length; i++)
				{
					string mod;
					rejecters[i] = by != null && by.TryGetValue(rejected[i], out mod) ? mod : "";
				}
			}

			public Rule Of(string name)
			{
				Rule rule;
				return rules.TryGetValue(name, out rule) ? rule : Rule.Differ;
			}

			// The mod that keeps the item out of drawers by a tag it carries, or null.
			public string Rejecter(GameItem item)
			{
				for (int i = 0; i < rejected.Length; i++)
				{
					TagState tag;
					if (item.state.dict.TryGetValue(rejected[i], out tag) && tag != null && tag.valueEnabled) return rejecters[i];
				}
				return null;
			}
		}

		static readonly Dictionary<string, Dictionary<string, Rule>> declared = new Dictionary<string, Dictionary<string, Rule>>();   // by mod
		static readonly Dictionary<string, Scope> scopes = new Dictionary<string, Scope>();   // by mod, for those that declared
		static readonly Dictionary<string, string> owners = new Dictionary<string, string>();   // the mod an item id is of, "" for none
		static Scope general = new Scope(builtin);

		// A mod as the player knows it: its name in the mod list, else its id.
		public static string Name(string mod)
		{
			string name = null;
			try { name = Named(mod); }
			catch (Exception) { }
			return string.IsNullOrEmpty(name) ? mod : System.Text.RegularExpressions.Regex.Replace(name, "<[^>]*>", "").Trim();
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static string Named(string mod)
		{
			return ModSourceHelper.GetModDisplayName(mod);
		}

		public static Scope For(GameItem item)
		{
			if (scopes.Count == 0 || item == null || item.identifier == null) return general;
			Scope scope;
			return scopes.TryGetValue(Owner(item.identifier), out scope) ? scope : general;
		}

		// The mod whose code makes this kind of item, as the game tells it for the item's tooltip.
		static string Owner(string id)
		{
			string mod;
			if (owners.TryGetValue(id, out mod)) return mod;
			mod = "";
			try { mod = Asked(id) ?? ""; }
			catch (Exception) { }
			owners[id] = mod;
			return mod;
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static string Asked(string id)
		{
			LoadedMod mod = ModSourceHelper.FindModByDelegate(DirectoryMaster.GetFactory<GameItem>(id));
			return mod != null && mod.Manifest != null ? mod.Manifest.ID : null;
		}

		// A mod says what one of its tags means. False: not taken (an unknown rule, or a tag the
		// drawer keeps for itself), and the log says why.
		public static bool Declare(string mod, string tag, string rule)
		{
			Rule asked;
			if (string.IsNullOrEmpty(mod) || string.IsNullOrEmpty(tag) || rule == null || !names.TryGetValue(rule, out asked))
			{
				Mod.log.Warning("tag rule not taken: mod '" + mod + "', tag '" + tag + "', rule '" + rule + "' (known rules: " + string.Join(", ", new List<string>(names.Keys).ToArray()) + ")");
				return false;
			}
			if (tag == PlayerStore.BOUGHT_PRICE_TAG || tag == ModHelper.MOD_ID_TAG || tag.StartsWith("ITEM_DRAWER_", StringComparison.Ordinal))
			{
				Mod.log.Warning("tag rule not taken: " + mod + " on " + tag + ", which the drawer keeps itself");
				return false;
			}
			Dictionary<string, Rule> table;
			if (!declared.TryGetValue(mod, out table)) declared[mod] = table = new Dictionary<string, Rule>();
			Rule before;
			if (table.TryGetValue(tag, out before) && before == asked) return true;
			table[tag] = asked;
			foreach (KeyValuePair<string, Dictionary<string, Rule>> other in declared)
			{
				Rule theirs;
				if (other.Key != mod && other.Value.TryGetValue(tag, out theirs) && theirs != asked)
					Mod.log.Warning("tag " + tag + ": " + mod + " says " + asked + ", " + other.Key + " says " + theirs + "; the stricter holds, and each mod's own items go by its own");
			}
			Build();
			Mod.log.Log("tag " + tag + ": " + rule + " (" + mod + ")");
			return true;
		}

		static void Build()
		{
			Dictionary<string, Rule> all = new Dictionary<string, Rule>(builtin);
			Dictionary<string, Rule> strictest = new Dictionary<string, Rule>();
			Dictionary<string, string> by = new Dictionary<string, string>();
			foreach (KeyValuePair<string, Dictionary<string, Rule>> mod in declared)
			{
				foreach (KeyValuePair<string, Rule> pair in mod.Value)
				{
					Rule have;
					if (strictest.TryGetValue(pair.Key, out have) && pair.Value <= have) continue;
					strictest[pair.Key] = pair.Value;
					by[pair.Key] = mod.Key;
				}
			}
			foreach (KeyValuePair<string, Rule> pair in strictest) all[pair.Key] = pair.Value;
			general = new Scope(all, by);
			scopes.Clear();
			foreach (KeyValuePair<string, Dictionary<string, Rule>> mod in declared)
			{
				Dictionary<string, Rule> own = new Dictionary<string, Rule>(all);
				Dictionary<string, string> said = new Dictionary<string, string>(by);
				foreach (KeyValuePair<string, Rule> pair in mod.Value)
				{
					own[pair.Key] = pair.Value;
					said[pair.Key] = mod.Key;
				}
				scopes[mod.Key] = new Scope(own, said);
			}
		}
	}
}
