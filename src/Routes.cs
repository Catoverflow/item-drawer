using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace ItemDrawer
{
	// Items a linked intake hopper in the same grid would send on are left to it: with no drawer of
	// their kind there, "Make drawers automatically" does not make one of them (Auto.Place).
	internal static class Routes
	{
		sealed class Rule
		{
			public int mode;
			public HashSet<string> list;
		}

		static readonly Dictionary<GameInventory, List<Rule>> rules = new Dictionary<GameInventory, List<Rule>>();
		static readonly List<Rule> none = new List<Rule>();

		// HopperHelper.Passes(mode, list, item) is private; tag-filter mods patch it.
		static Func<int, HashSet<string>, GameItem, bool> passes;
		static bool sought;

		// Hoppers and their filters are read once a frame.
		public static void Forget()
		{
			if (rules.Count > 0) rules.Clear();
		}

		public static bool Taken(GameInventory grid, GameItem item)
		{
			if (grid == null || item == null || string.IsNullOrEmpty(item.identifier) || !GeneralHelper.IsItemOwned(item)) return false;
			List<Rule> found = For(grid);
			if (found.Count == 0 || Passes() == null) return false;
			foreach (Rule rule in found)
			{
				if (passes(rule.mode, rule.list, item)) return true;
			}
			return false;
		}

		static List<Rule> For(GameInventory grid)
		{
			List<Rule> found;
			if (rules.TryGetValue(grid, out found)) return found;
			found = none;
			foreach (GameItem other in grid.childItems)
			{
				// Linked is enough: HopperHelper.FindOutlet walks the whole store each call.
				if (other == null || !HopperHelper.IsIntake(other) || !GeneralHelper.IsItemOwned(other) || Hoppers.LinkOf(other) == 0) continue;
				if (found == none) found = new List<Rule>();
				found.Add(new Rule { mode = HopperHelper.GetFilterMode(other), list = new HashSet<string>(HopperHelper.GetFilterList(other)) });
			}
			rules[grid] = found;
			return found;
		}

		static Func<int, HashSet<string>, GameItem, bool> Passes()
		{
			if (!sought)
			{
				sought = true;
				try
				{
					MethodInfo found = AccessTools.Method(typeof(HopperHelper), "Passes", new Type[] { typeof(int), typeof(HashSet<string>), typeof(GameItem) });
					if (found != null) passes = (Func<int, HashSet<string>, GameItem, bool>)Delegate.CreateDelegate(typeof(Func<int, HashSet<string>, GameItem, bool>), found);
				}
				catch (Exception e)
				{
					Mod.Fail("routes", e);
				}
			}
			return passes;
		}
	}
}
