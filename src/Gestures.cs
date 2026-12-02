using System;
using UnityEngine;

namespace ItemDrawer
{
	// What the player does with the mouse: one item dropped on another, part of a stack
	// dragged out, Unload from the menu.
	internal static class Gestures
	{
		// ------------------------------------------------------------------------------
		// One item dropped on another
		// ------------------------------------------------------------------------------
		//
		// The game asks whether the dragged item may be used on the one under it (MayTarget,
		// then CanTarget) and, at the drop, uses it (Target). Where the game says no, the mod
		// may say yes for one of five things: Pairs, Merges, Absorbs, Feeds, Hoppers.Links.

		// Two loose identical items: they become a drawer.
		public static bool Pairs(GameItem source, GameItem target)
		{
			if (!Drawer.enabled || source == null || target == null || source == target) return false;
			if (source.identifier != target.identifier) return false;
			if (source.unitCount != 1 || target.unitCount != 1) return false;
			if (source.parentInventory == null || !(target.parentInventory is GameGridInventory)) return false;
			if (Drawer.Holding(source) != null || Drawer.Holding(target) != null) return false;
			if (Drawer.IsDrawer(source) || HopperHelper.IsHopper(source)) return false;
			string reason = Identity.Refusal(source) ?? Identity.Refusal(target);
			if (reason == null)
			{
				Diff diff = Identity.Difference(source, target, true);
				if (diff == null) return true;
				reason = diff.log;
			}
			Identity.Tell(source, reason);
			return false;
		}

		// A drawer dropped on a drawer of the same item empties into it.
		public static bool Merges(GameItem source, GameItem target)
		{
			if (!Drawer.enabled || source == target || !Drawer.IsDrawer(source) || !Drawer.IsDrawer(target)) return false;
			Box from = Drawer.Of(source), into = Drawer.Of(target);
			if (from == null || into == null) return false;
			// The other drawer may be an empty one that is kept for its links: then what it
			// remembers of its item is what counts.
			GameItem moved = Drawer.Stored(from), kept = Drawer.Stored(into) ?? Kind.Template(into);
			return moved != null && kept != null && Identity.Same(kept, moved);
		}

		// A drawer dropped on a loose item of its kind takes it in (the drawer stays where it was).
		public static bool Absorbs(GameItem source, GameItem target)
		{
			if (!Drawer.enabled || source == target || target == null || Drawer.IsDrawer(target) || Drawer.Holding(target) != null) return false;
			Box box = Drawer.Of(source);
			if (box == null || target.unitCount != 1) return false;
			GameItem kind = Drawer.Stored(box) ?? Kind.Template(box);
			return kind != null && kind.identifier == target.identifier && Identity.Storable(target) && Identity.Same(kind, target);
		}

		// A drawer dropped on something that takes what is in it but not the drawer: a stack of
		// seeds on a hydroponics bay, of fillerweed on a blender. As much as fits goes in.
		public static bool Feeds(GameItem source, GameItem target)
		{
			if (!Drawer.enabled || source == target || target == null || Drawer.IsDrawer(target) || HopperHelper.IsHopper(target)) return false;
			Box box = Drawer.Of(source);
			GameItem stored = box != null ? Drawer.Stored(box) : null;
			if (stored == null || Drawer.Holding(target) != null) return false;
			return GeneralHelper.MayPlayerInsertInto(target) && !target.MayHaveValidInventorySlot(source) && target.MayHaveValidInventorySlot(stored);
		}

		// The same for a drop on an open grid. True if anything went in.
		public static bool Feed(GameItem source, GameInventory target)
		{
			Box box = Drawer.enabled ? Drawer.Of(source) : null;
			GameItem stored = box != null ? Drawer.Stored(box) : null;
			if (stored == null || target == null || Drawer.Of(target) != null) return false;
			if (target.MayHaveValidInventorySlot(source) || !target.MayHaveValidInventorySlot(stored)) return false;
			int before = stored.unitCount;
			GraphUtils.TryAcceptAll(target, stored);
			return Drawer.Gone(stored) || stored.parentInventory != box.grid || stored.unitCount < before;
		}

		public static bool Wants(GameItem source, GameItem target)
		{
			return Pairs(source, target) || Merges(source, target) || Hoppers.Links(source, target) || Absorbs(source, target) || Feeds(source, target);
		}

		// The pair the mod last said yes to. The game's question and its use of the answer are
		// separate calls; this is how the second knows the yes was the mod's.
		static GameItem askedSource, askedTarget;

		public static void Ask(GameItem source, GameItem target, bool yes)
		{
			askedSource = yes ? source : null;
			askedTarget = yes ? target : null;
		}

		public static bool Asked(GameItem source, GameItem target)
		{
			return source != null && askedSource == source && askedTarget == target;
		}

		public static void Use(GameItem source, GameItem target)
		{
			Ask(null, null, false);
			if (Absorbs(source, target))
			{
				GraphUtils.TryAcceptAll(source, target);
				Sound(target);
			}
			else if (Feeds(source, target))
			{
				GameItem stored = Drawer.Stored(Drawer.Of(source));
				GraphUtils.TryAcceptAll(target, stored);
				Sound(stored);
			}
			else if (Hoppers.Links(source, target)) Hoppers.Link(source, target);
			else if (Merges(source, target))
			{
				GameItem moved = Drawer.Stored(Drawer.Of(source));
				// Onto the stack there, or into the empty drawer. The emptied drawer goes in Tidy.
				GraphUtils.TryAcceptAll(target, moved);
				Sound(moved);
			}
			else Make(source, target);
		}

		static void Sound(GameItem item)
		{
			AudioManager.Instance.TryPlayOne(item.soundDragEnd, item.soundDragStart);
		}

		// The drawer takes the target's place and holds both.
		public static void Make(GameItem source, GameItem target, bool quiet = false)
		{
			if (!Pairs(source, target)) return;
			GameGridInventory home = (GameGridInventory)target.parentInventory;
			GridShape place = target.modifiedShape.Clone();
			GridShape shape = target.shape.Clone();

			GameItem drawer = DirectoryMaster.Item(Drawer.ITEM);
			Box box = Drawer.Of(drawer);
			if (box == null || !home.MayHaveValidInventorySlot(drawer))
			{
				drawer.Destroy();
				return;
			}
			drawer.SetSprite(target.spriteAtlasPath, target.spritePath);
			Drawer.Size(box, shape.width, shape.height);

			GraphUtils.TryAcceptAll(box.grid, target);
			if (target.parentInventory != box.grid)
			{
				// Put it back where it was.
				if (target.parentInventory == null)
				{
					target.modifiedShape = place;
					home.UncheckedAccept(target);
				}
				drawer.Destroy();
				return;
			}

			drawer.shape = shape;
			drawer.modifiedShape = place;
			home.UncheckedAccept(drawer);
			GraphUtils.TryAcceptAll(drawer, source);
			if (!quiet) Sound(target);
		}

		// ------------------------------------------------------------------------------
		// Part of a stack
		// ------------------------------------------------------------------------------
		//
		// The game's own keys choose how much of a stack is dragged: Alt one, Shift half, neither
		// all of it. That works on the stack in a drawer's window as the game does it. Dropped
		// on a grid, though, the game would set down a single unit whatever was dragged, so the
		// drop is the mod's (Drop): one unit is set down, several become a drawer of their own
		// at that spot, all of it is unpacked into that grid as loose items.
		//
		// With the "Alt and Shift on the drawer" setting the keys also work on a drawer itself,
		// without opening it: the drag carries one item, or half, out of it and the drawer stays
		// where it is. Decided when the drag starts (Picked), as the game does for its own
		// stacks, and carried out at the drop (Dropped).

		public static GameItem partialOf;
		public static int partialCount;

		public static void Picked(GameItemElement dragged)
		{
			partialOf = null;
			partialCount = 0;
			if (!Drawer.enabled || !Patches.Has("drop") || !Options.Direct || !Drawer.IsDrawer(dragged)) return;
			// As the game reads them: Shift wins over Alt.
			bool half = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
			bool one = !half && (Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt));
			if (!one && !half) return;
			Box box = Drawer.Of(dragged);
			GameItem stored = box != null ? Drawer.Stored(box) : null;
			if (stored == null) return;
			partialOf = dragged;
			partialCount = one ? 1 : Math.Max(1, (stored.unitCount + 1) / 2);
			// Redraw the two counts: what stays in the cell, what is on the mouse.
			dragged.UpdateFakeReal(1);
		}

		// The drop of such a drag. Afterwards the game's own drop finds nothing left to do.
		public static void Dropped(GameItemElement dragged, GameItem onItem, GameInventory onInventory, bool cancelled)
		{
			int count = partialCount;
			partialOf = null;
			partialCount = 0;
			Box box = Drawer.Of(dragged);
			GameItem stored = box != null ? Drawer.Stored(box) : null;
			if (cancelled || stored == null) return;
			count = Math.Min(count, stored.MaxNumRemove());
			if (count < 1) return;
			if (onItem != null && onItem != dragged)
			{
				// Whatever takes the item: a machine, a container, another drawer of the kind.
				if (GeneralHelper.MayPlayerInsertInto(onItem) && onItem.MayHaveValidInventorySlot(stored)) GraphUtils.TryAcceptAll(onItem, stored, count);
				return;
			}
			GameGridInventory grid = onInventory as GameGridInventory;
			if (grid == null || !GeneralHelper.MayPlayerInsertInto(grid)) return;
			if (count >= 2 && count < stored.unitCount && Drawer.Of(grid) == null)
			{
				Drop(stored as GameItemElement, count, grid, dragged);
				return;
			}
			SlotMarker slot = grid.TryInventorySlot(stored, 1, dragged.GetFakeRotatorCenteredPosition(), dragged.tempShape, stored.modifiedState);
			if (slot != null && slot.IsValid()) slot.TryAcceptOnce(1);
		}

		// Several units of a stored stack dropped on a grid. True if the drop was dealt with
		// here, done or not. where: the element that is on the mouse, when that is not the item
		// itself (a drawer dragged with Shift).
		public static bool Drop(GameItemElement item, int count, GameInventory target, GameItemElement where = null)
		{
			if (where == null) where = item;
			if (!Drawer.enabled || item == null || count < 2 || !Drawer.Inert(item)) return false;
			GameGridInventory grid = target as GameGridInventory;
			if (grid == null || Drawer.Of(grid) != null) return false;
			Box from = Drawer.Holding(item);
			count = Math.Min(count, item.MaxNumRemove());
			if (count < 2) return false;

			SlotMarker slot = grid.TryInventorySlot(item, count, where.GetFakeRotatorCenteredPosition(), where.tempShape, item.modifiedState);
			if (slot == null || !slot.IsValid() || slot.itemGridShape == null) return true;

			if (count >= item.unitCount)
			{
				// Everything: unpack. One where it was dropped, the rest wherever there is room
				// in that grid; what does not fit stays in the drawer.
				slot.TryAcceptOnce(1);
				Auto.releasing = true;
				try { if (item.parentInventory == from.grid) GraphUtils.TryAcceptAll(grid, item); }
				finally { Auto.releasing = false; }
				return true;
			}

			GameItem drawer = DirectoryMaster.Item(Drawer.ITEM);
			Box box = Drawer.Of(drawer);
			if (box == null || !grid.MayHaveValidInventorySlot(drawer))
			{
				drawer.Destroy();
				return true;
			}
			GameItem part = item.GetSplitItem(count);
			drawer.SetSprite(item.spriteAtlasPath, item.spritePath);
			Drawer.Size(box, item.shape.width, item.shape.height);
			GraphUtils.TryAcceptAll(box.grid, part);
			if (part.parentInventory != box.grid)
			{
				SlotMarker.StackItemUnchecked(part, item, part.unitCount);
				drawer.Destroy();
				return true;
			}
			drawer.shape = item.shape.Clone();
			drawer.modifiedShape = new GridShapeBuilder(item.modifiedShape).SetTransform(slot.itemGridShape);
			// Split off on purpose: not to be merged straight back by the automatic setting.
			Auto.Released(drawer);
			grid.UncheckedAccept(drawer);
			return true;
		}

		// ------------------------------------------------------------------------------
		// Unload
		// ------------------------------------------------------------------------------

		// The game's Unload, called for each item in the drawer's window. The contents go out
		// into the place the drawer lies in, and a drawer the player has emptied this way goes
		// too, links and all (one that a hopper drains stays). An empty one has only its
		// hoppers for the game to hand over: that is how a drawer kept for its links is removed.
		public static void Unload(Box box, GameItem child)
		{
			if (!Drawer.enabled) return;
			box.closing = true;
			if (HopperHelper.IsHopper(child))
			{
				Drawer.Recheck(box);
				return;
			}
			GameInventory home = box.drawer.parentInventory;
			if (home == null) return;
			// One call: the forty-slot limit is lifted for stacks leaving a drawer (see AcceptAllPatch).
			Auto.releasing = true;
			try { GraphUtils.TryAcceptAll(home, child); }
			finally { Auto.releasing = false; }
		}
	}
}
