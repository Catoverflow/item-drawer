using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using HarmonyLib;

namespace ItemDrawer
{
	// Several items leaving a drawer for ordinary slots, one per slot. The game would look for
	// each one's place from the first cell on, comparing it with everything there, and redraw
	// every item around it each time; with hundreds of items that takes seconds. Here the search
	// goes on from the last place, and what is around is redrawn once at the end (Still).
	internal static class Unpack
	{
		// As GraphUtils.TryAcceptAll: sets down up to that many, returns how many did not go.
		public static int Run(GraphNodeStorage into, GameItem item, int amount)
		{
			Box from = Drawer.Holding(item);
			string id = item.identifier;
			int left = amount;
			Stopwatch watch = Stopwatch.StartNew();
			Still.Begin();
			try
			{
				SlotMarker last = null;
				while (left > 0 && Drawer.Holding(item) == from)
				{
					// The game's own search decides where the first two go: into a container
					// there, onto a stack, or into free cells.
					SlotMarker slot = into.TryFindOneValidInventorySlot(item);
					if (slot == null || slot.numTransfer <= 0) break;
					int moved = Place(slot, left);
					if (moved == 0) break;
					left -= moved;
					// Two in free cells, one after the other: so will the rest.
					if (Follows(last, slot)) left -= Along(slot, item, left, from);
					last = slot;
				}
			}
			catch (Exception e) { Mod.Fail("unpack", e); }
			finally { Still.End(); }
			if (amount - left >= 40) Mod.log.Log(amount - left + " x " + id + " out of a drawer in " + watch.ElapsedMilliseconds + " ms");
			return left;
		}

		static int Place(SlotMarker slot, int amount)
		{
			if (slot.targetItem == null) Still.Hold(slot.inventory);
			int moved = slot.TryAcceptOnce(amount);
			// slot.item is now the item that was set down.
			if (moved > 0 && slot.targetItem == null) Still.Hold(slot.item);
			return moved;
		}

		// The game goes through a grid's cells row by row, for each way to turn the item.
		static bool Follows(SlotMarker one, SlotMarker next)
		{
			if (one == null || one.targetItem != null || next.targetItem != null || one.inventory != next.inventory) return false;
			GridShape a = one.itemGridShape, b = next.itemGridShape;
			return a != null && b != null && a.flipped == b.flipped && a.orientation == b.orientation && (b.minY > a.minY || (b.minY == a.minY && b.minX > a.minX));
		}

		// The cells after the last one filled, the item turned the same way. Every free place is
		// still put to the game (TryInventorySlot); the cells before were refused already.
		static int Along(SlotMarker last, GameItem item, int amount, Box from)
		{
			GameInventory grid = last.inventory;
			GridShape floor = null;
			int width, height;
			if (grid is GameGridInventory)
			{
				floor = ((GameGridInventory)grid).inventoryShape;
				width = floor.width;
				height = floor.height;
			}
			else if (grid is GameGridScrollableInventory)
			{
				width = ((GameGridScrollableInventory)grid).width;
				height = ((GameGridScrollableInventory)grid).height;
			}
			else return 0;

			bool[,] taken = new bool[width, height];
			if (floor != null)
			{
				for (int y = 0; y < height; y++)
				{
					for (int x = 0; x < width; x++) taken[x, y] = floor.Get(x, y) != 0;
				}
			}
			foreach (GameItem other in grid.childItems) Take(other.modifiedShape, taken);

			int moved = 0, start = last.itemGridShape.minX + 1;
			GridShapeBuilder shape = new GridShapeBuilder(item.modifiedShape);
			for (int y = last.itemGridShape.minY; y < height; y++, start = 0)
			{
				for (int x = start; x < width; x++)
				{
					if (moved >= amount || Drawer.Holding(item) != from) return moved;
					shape.SetTransform(x, y, last.itemGridShape.flipped, last.itemGridShape.orientation);
					if (!Free(shape, taken)) continue;
					SlotMarker slot = grid.TryInventorySlot(item, item.MaxNumRemove(), shape);
					if (slot == null || slot.numTransfer <= 0) continue;
					int count = Place(slot, amount - moved);
					if (count == 0) return moved;
					moved += count;
					Take(shape, taken);
				}
			}
			return moved;
		}

		static void Take(GridShape shape, bool[,] taken)
		{
			for (int y = Math.Max(0, shape.minY); y <= shape.maxY && y < taken.GetLength(1); y++)
			{
				for (int x = Math.Max(0, shape.minX); x <= shape.maxX && x < taken.GetLength(0); x++)
				{
					if (shape.Get(x, y) == 1) taken[x, y] = true;
				}
			}
		}

		static bool Free(GridShape shape, bool[,] taken)
		{
			for (int y = shape.minY; y <= shape.maxY; y++)
			{
				for (int x = shape.minX; x <= shape.maxX; x++)
				{
					if (shape.Get(x, y) != 1) continue;
					if (x < 0 || y < 0 || x >= taken.GetLength(0) || y >= taken.GetLength(1) || taken[x, y]) return false;
				}
			}
			return true;
		}
	}
}
