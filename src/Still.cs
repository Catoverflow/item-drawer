using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using HarmonyLib;

namespace ItemDrawer
{
	// Items that are not redrawn for a while. The game redraws a whole grid whenever an item
	// arrives in it, and the grid its machine stands in when the machine changes. It also has a
	// lock on each item that keeps a redraw from starting another: held here, then every grid
	// concerned is redrawn once. Not a patch on the redraw: Pa's optimization (Traversal
	// Optimizer) drops its own savings there while another mod patches it.
	internal static class Still
	{
		static readonly FieldInfo drawing = AccessTools.Field(typeof(GameItemElement), "validateLock");
		static int depth;
		static List<GameInventory> grids = new List<GameInventory>();
		static List<GameItemElement> items = new List<GameItemElement>();

		public static bool On { get { return depth > 0; } }

		public static void Begin()
		{
			depth++;
		}

		// Everything in this grid, and in the grids its machine or container lies in.
		public static void Hold(GameInventory grid)
		{
			// A game without that lock redraws as it always did.
			while (drawing != null && grid != null && !grids.Contains(grid))
			{
				grids.Add(grid);
				foreach (GameItem item in grid.childItems) Hold(item);
				GameItem owner = GraphUtils.FindParentType<GameItem>(grid);
				grid = owner != null ? owner.parentInventory : null;
			}
		}

		public static void Hold(GameItem item)
		{
			GameItemElement element = item as GameItemElement;
			// Locked already: held, or the game is drawing it.
			if (drawing == null || element == null || (bool)drawing.GetValue(element)) return;
			drawing.SetValue(element, true);
			items.Add(element);
		}

		public static void End()
		{
			if (--depth > 0) return;
			List<GameInventory> redraw = grids;
			List<GameItemElement> held = items;
			grids = new List<GameInventory>();
			items = new List<GameItemElement>();
			foreach (GameItemElement item in held) drawing.SetValue(item, false);
			foreach (GameInventory grid in redraw) Draw(() => grid.Validate());
			// One that has moved on meanwhile.
			foreach (GameItemElement item in held)
			{
				if (!Drawer.Gone(item) && item.parentInventory != null && !redraw.Contains(item.parentInventory)) Draw(() => item.Validate());
			}
		}

		static void Draw(Action work)
		{
			try { work(); }
			catch (Exception e) { Mod.Fail("still", e); }
		}
	}
}
