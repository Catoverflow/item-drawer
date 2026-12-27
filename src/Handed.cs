using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;

namespace ItemDrawer
{
	// Stacks shown to a mod's own collection. Such a mod counts a stack by its amount, then lowers
	// the amount or destroys the item for all of it, where a Destroy otherwise uses up one unit.
	// Holds for the choice in the dialogue, which does both at once: over at the next Tidy.
	internal static class Handed
	{
		sealed class Lot { public Box box; public GameItem stored; public int count; public List<string> units; }
		static readonly List<Lot> lots = new List<Lot>();

		public static bool Give(GameItem stored)
		{
			if (Whole(stored)) return true;
			Box box = Drawer.Holding(stored);
			if (box == null) return false;
			lots.Add(new Lot { box = box, stored = stored, count = stored.unitCount, units = Units.Of(stored) });
			return true;
		}

		public static bool Whole(GameItem item)
		{
			return lots.Count > 0 && lots.Exists(lot => lot.stored == item);
		}

		// The drawer follows an amount that was lowered.
		public static void Settle()
		{
			if (lots.Count == 0) return;
			List<Lot> done = new List<Lot>(lots);
			lots.Clear();
			foreach (Lot lot in done)
			{
				if (!Drawer.Gone(lot.stored) && Drawer.Holding(lot.stored) == lot.box) Drawer.Lowered(lot.box, lot.stored, lot.count - lot.stored.unitCount, lot.units);
			}
		}
	}
}
