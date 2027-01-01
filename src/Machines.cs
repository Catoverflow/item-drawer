using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace ItemDrawer
{
	// The grids of machines. A machine works on what lies in its grids item by item, and a drawer
	// is none of the items it knows. Where it takes its inputs the contents would not be seen; in
	// a module bay the modules would stop working; where it works on things in place (ageing,
	// cooling, charging) its cells are its capacity, and a drawer would be many items in the room
	// of one. So a drawer is made only where a machine sets down what it made. The game names
	// each panel of a machine's window for what it is (MachineryPanel.role), other mods' machines
	// included where their authors follow it.
	internal static class Machines
	{
		sealed class Known { public bool output; }

		static readonly ConditionalWeakTable<GameInventory, Known> known = new ConditionalWeakTable<GameInventory, Known>();
		static readonly List<GraphNodeStorage> found = new List<GraphNodeStorage>();

		// Whether the grid is in an output panel of a machine.
		static bool Output(GameInventory grid)
		{
			Known entry;
			if (known.TryGetValue(grid, out entry)) return entry.output;
			// Asked before the grid is part of its machine: no answer to keep yet.
			GameItem owner = grid.GetParentItem();
			if (owner == null || owner.contentWindow == null) return false;
			bool output = Read(grid, owner);
			known.Add(grid, new Known { output = output });
			return output;
		}

		static bool Read(GameInventory grid, GameItem owner)
		{
			if (!owner.IsGameItemType("MACHINE")) return false;
			MachineryPanelRow row = owner.contentWindow.childElement as MachineryPanelRow;
			if (row == null) return false;
			foreach (MachineryPanel panel in row.Panels)
			{
				found.Clear();
				panel.CollectStorage(found);
				if (found.Contains(grid)) return panel.role == "output" || panel.role == "clean_output";
			}
			return false;
		}

		// A drawer may be made here in the place of an item that lies here, whatever the grid
		// lets the player put in. Not in a single slot, and only where the player chose so
		// (Options.InMachines).
		public static bool Seats(GameInventory grid)
		{
			return Options.InMachines && grid is GameGridInventory && Drawer.Of(grid) == null && Output(grid);
		}

		// A machine that judges a press by what lies in its output afterwards: the chem finisher
		// (Pen's batch pressing counts the items there and refunds a press that added none).
		// Nothing is moved there while it works.
		public static bool Counts(GameInventory grid)
		{
			GameItem owner = grid != null ? grid.GetParentItem() : null;
			return owner != null && owner.identifier == "chem_finisher";
		}

		// A machine that looks at each product once more after setting it down: the deconstructor
		// asks whether it lies in the output, the auto butcher takes a piece that lies nowhere
		// for one that found no place and keeps the animal. Stacked straight into a drawer the
		// product is neither, so there it lands loose first.
		public static bool Looks(GameInventory grid)
		{
			GameItem owner = grid != null ? grid.GetParentItem() : null;
			return owner != null && (owner.identifier == "deconstructor" || owner.identifier == "auto_butcher");
		}
	}
}
