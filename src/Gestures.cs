using System;
using UnityEngine;

namespace ItemDrawer
{
	// What the player does with the mouse: one item dropped on another, part of a stack
	// dragged out, Unload from the menu.
	internal static class Gestures
	{
		// ---- One item dropped on another ----
		// The game asks whether the dragged item may be used on the one under it (MayTarget,
		// then CanTarget) and, at the drop, uses it (Target). Where the game says no, the mod
		// may say yes for one of seven things: Pairs, Merges, Absorbs, Fed, Hoppers.Links, Receives, Applies.

		// Two loose identical items: they become a drawer.
		public static bool Pairs(GameItem source, GameItem target)
		{
			if (source == null || source == target || source.unitCount != 1 || source.parentInventory == null) return false;
			return Drawer.Holding(source) == null && !Drawer.IsDrawer(source) && !HopperHelper.IsHopper(source) && Twins(source, target, true);
		}

		// The target, a loose single item, and the source (or part of it) are alike; why not is
		// logged once. loose: the source lies loose too and is refused for itself.
		static bool Twins(GameItem source, GameItem target, bool loose)
		{
			if (!Drawer.enabled || target == null || target.unitCount != 1 || source.identifier != target.identifier) return false;
			if (!(target.parentInventory is GameGridInventory) || Drawer.Holding(target) != null || Drawer.IsDrawer(target) || HopperHelper.IsHopper(target)) return false;
			string reason = (loose ? Identity.Refusal(source) : null) ?? Identity.Refusal(target);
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
			GameItem moved = Drawer.Stored(from);
			return moved != null && Drawer.Fits(into, moved);
		}

		// A drawer dropped on a loose item of its kind takes it in (the drawer stays where it was).
		public static bool Absorbs(GameItem source, GameItem target)
		{
			if (!Drawer.enabled || source == target || target == null || Drawer.IsDrawer(target) || Drawer.Holding(target) != null) return false;
			Box box = Drawer.Of(source);
			return box != null && target.unitCount == 1 && Drawer.Fits(box, target);
		}

		// A drawer dropped on something that takes what is in it but not the drawer (seeds on a
		// hydroponics bay): what it unloads into, the item or the machine's open grid it lies in.
		static GraphNodeStorage Fed(GameItem source, GameItem target)
		{
			if (!Drawer.enabled || source == target || target == null || Drawer.IsDrawer(target) || HopperHelper.IsHopper(target)) return null;
			GameItem stored = Drawer.StoredIn(source);
			if (stored == null || Drawer.Holding(target) != null) return null;
			if (GeneralHelper.MayPlayerInsertInto(target) && !target.MayHaveValidInventorySlot(source) && target.MayHaveValidInventorySlot(stored)) return target;
			return GridOf(source, stored, target);
		}

		// The grid an item lies in, if it belongs to a machine or container that takes what is
		// in the drawer but not the drawer. (Not the store's own areas: they take the drawer.)
		static GameInventory GridOf(GameItem drawer, GameItem stored, GameItem target)
		{
			GameInventory grid = target.parentInventory;
			if (grid == null || grid.GetParentItem() == null || !GeneralHelper.MayPlayerInsertInto(grid)) return null;
			return !grid.MayHaveValidInventorySlot(drawer) && grid.MayHaveValidInventorySlot(stored) ? grid : null;
		}

		// The same for an open grid.
		public static bool Feeds(GameItem source, GameInventory target)
		{
			GameItem stored = Drawer.enabled ? Drawer.StoredIn(source) : null;
			if (stored == null || target == null || Drawer.Of(target) != null) return false;
			return !target.MayHaveValidInventorySlot(source) && target.MayHaveValidInventorySlot(stored);
		}

		// A drop on it. True if anything went in.
		public static bool Feed(GameItem source, GameInventory target)
		{
			if (!Feeds(source, target)) return false;
			Box box = Drawer.Of(source);
			GameItem stored = Drawer.Stored(box);
			int before = stored.unitCount;
			GraphUtils.TryAcceptAll(target, stored);
			return Drawer.Gone(stored) || stored.parentInventory != box.grid || stored.unitCount < before;
		}

		// A drawer used on something its item can be used on (scrap metal on a toolbox), by a
		// drop or with the drawer equipped: one item comes out and is used on it, as if dragged
		// out of the drawer and dropped there.
		static bool Applies(GameItem source, GameItem target)
		{
			if (!Drawer.enabled || source == target || target == null || Drawer.IsDrawer(target) || Drawer.Holding(target) != null) return false;
			GameItem stored = Drawer.StoredIn(source);
			if (stored == null) return false;
			// Asked as the one item that would come out (Apply): what takes single items only, such
			// as an Artisan Workshop pack counted by cells, refuses the whole stack.
			int count = stored.unitCount;
			loose++;
			stored.unitCount = 1;
			try { return stored.MayTarget(target) && stored.CanTarget(target); }
			finally { stored.unitCount = count; loose--; }
		}

		// An item used on a drawer whose item it can be used on (a gun part on a drawer of gun
		// frames): one comes out next to the drawer, and the item is used on that one. The item
		// may itself come out of a drawer.
		static bool Receives(GameItem source, GameItem target)
		{
			if (!Drawer.enabled || source == null || source == target || !Drawer.IsDrawer(target) || Drawer.Holding(source) != null || HopperHelper.IsHopper(source)) return false;
			GameItem inside = Drawer.StoredIn(target);
			GameItem used = Drawer.IsDrawer(source) ? Drawer.StoredIn(source) : source;
			// One of its own kind goes into the drawer.
			if (inside == null || used == null || !inside.MayRemove() || Drawer.Fits(Drawer.Of(target), used)) return false;
			// Both asked as single items (see Applies).
			int count = inside.unitCount, uses = used.unitCount;
			loose++;
			inside.unitCount = 1;
			if (used != source) used.unitCount = 1;
			try { return used.MayTarget(inside) && used.CanTarget(inside); }
			finally
			{
				inside.unitCount = count;
				used.unitCount = uses;
				loose--;
			}
		}

		static void Receive(GameItem source, GameItem drawer)
		{
			Box box = Drawer.Of(drawer);
			GameItem one = Drawer.Take(drawer, 1);
			if (one == null) return;
			// Not to be taken in again before it is used.
			Auto.Released(one);
			// It has to lie somewhere: what is made of it (a gun of its frame) is put there.
			if (SetDown(one, drawer.parentInventory))
			{
				if (Drawer.IsDrawer(source)) Apply(source, one);
				else
				{
					ItemBehaviourManager.current?.Target(source, one);
					if (!Drawer.Gone(source) && !Drawer.Gone(one) && Allowed(source, one)) source.Target(one);
				}
				Auto.Used(one);
				if (Drawer.Gone(one) || one.unitCount < 1) return;
			}
			// No room, or nothing came of it: back in. Changed: it stays out, as any arrival.
			if (!Drawer.Gone(drawer) && Drawer.Fits(box, one)) GraphUtils.TryAcceptAll(box.grid, one);
			if (Left(one)) GraphUtils.EmporiumTryAdd(one);
			else if (!Drawer.Gone(one) && one.parentInventory is GameGridInventory) Auto.Arrived((GameGridInventory)one.parentInventory, one);
		}

		static bool Allowed(GameItem source, GameItem target)
		{
			loose++;
			try { return source.MayTarget(target) && source.CanTarget(target); }
			finally { loose--; }
		}

		// In this place, or else where the game puts what finds no room. False if there is none.
		static bool SetDown(GameItem item, GameInventory home)
		{
			// No drawer there takes it in.
			Auto.releasing = true;
			try
			{
				if (home != null) GraphUtils.TryAcceptAll(home, item);
				if (Left(item))
				{
					foreach (GraphNodeStorage place in GraphUtils.GetStoreSpillChain())
					{
						if (place != null && Left(item)) GraphUtils.TryAcceptAll(place, item);
					}
				}
			}
			finally { Auto.releasing = false; }
			return !Drawer.Gone(item) && item.parentInventory != null;
		}

		// Whether the drawer may be equipped or used (the menu's Equip and Use). An item that
		// says for itself whether it can be used (a tool, a bottle) answers. Any other item may:
		// what it can be used on is often known only to the target (a filter given to another
		// mod's filter), and a click on anything else does nothing (Applies).
		public static bool Usable(GameItem drawer, bool can)
		{
			GameItem stored = Drawer.enabled ? Drawer.StoredIn(drawer) : null;
			if (stored == null) return false;
			if (stored.maySelectSlotItemFunc != null || stored.canSelectSlotItemFunc != null)
			{
				loose++;
				try { return can ? stored.CanSelectSlotItem() : stored.MaySelectSlotItem(); }
				finally { loose--; }
			}
			// What the game asks of every item before it asks the item itself.
			if (drawer.parentInventory == null || drawer.forceDisableUse || stored.forceDisableUse) return false;
			if (GameMaster.current != null && GameMaster.current.InCombat()) return false;
			return GeneralHelper.IsItemEffectivelyOwned(stored);
		}

		// Above zero while the stored item is asked as if it lay loose: the patches that keep it
		// out of clicks and uses stay out of the answer.
		static int loose;
		public static bool Loose { get { return loose > 0; } }

		// What is left of the item after the use goes back into the drawer, or next to it.
		static void Apply(GameItem drawer, GameItem target)
		{
			GameItem one = Drawer.Take(drawer, 1);
			if (one == null) return;
			GameInventory home = drawer.parentInventory;
			Box box = Drawer.Of(drawer);
			// What the game does at a drop and at a click with an item equipped.
			ItemBehaviourManager.current?.Target(one, target);
			if (!Drawer.Gone(one) && one.MayTarget(target) && one.CanTarget(target)) one.Target(target);
			if (Left(one) && box != null && !Drawer.Gone(drawer)) GraphUtils.TryAcceptAll(box.grid, one);
			Auto.Used(one);
			if (Left(one) && home != null) GraphUtils.TryAcceptAll(home, one);
			if (Left(one)) GraphUtils.EmporiumTryAdd(one);
			// Used up by count rather than destroyed: nothing holds it any more.
			if (!Drawer.Gone(one) && one.parentInventory == null && one.unitCount < 1) one.Destroy();
		}

		static bool Left(GameItem item)
		{
			return !Drawer.Gone(item) && item.parentInventory == null && item.unitCount > 0;
		}

		enum Deed { None, Absorb, Feed, Link, Merge, Pair, Receive, Apply }

		static Deed Which(GameItem source, GameItem target)
		{
			if (!TargetQueries.Enter(source, target)) return Deed.None;
			try { return Choose(source, target); }
			finally { TargetQueries.Leave(source, target); }
		}

		static Deed Choose(GameItem source, GameItem target)
		{
			// A click with the drawer equipped (or picked to Use) only uses its item: the game's
			// click calls Target alone, where a drop first puts the item into what it lands on.
			if (Drawer.IsDrawer(source) && !Dragging()) return Applies(source, target) ? Deed.Apply : Receives(source, target) ? Deed.Receive : Deed.None;
			// Feed first: a drawer dropped on an item of its kind that lies in a machine fills
			// the machine and does not take the item out of it.
			if (Fed(source, target) != null) return Deed.Feed;
			if (Absorbs(source, target)) return Deed.Absorb;
			if (Hoppers.Links(source, target)) return Deed.Link;
			if (Merges(source, target)) return Deed.Merge;
			if (Pairs(source, target)) return Deed.Pair;
			if (Receives(source, target)) return Deed.Receive;
			// Last, as the game's drop uses an item only after trying to put it in; a target that
			// takes the drawer itself gets the drawer.
			// Only a drawer with an item can apply it. The observed cross-mod cycle was:
			// A = machine.MayHaveValidInventorySlot(pack), B = pack.MayTarget(machine).
			// Artisan's A postfix calls B when A was true, the target is its packaging
			// machine, and the source is a registered sealed pack (with no upgrade override).
			// If B is false, neither item is inert and Loose is false, our B postfix asks
			// Which. When no earlier gesture matches, Takes calls A again for a target the
			// player may insert into. Previously even an ordinary pack reached that call.
			// Check for contents first; TargetQueries also bounds re-entry by real drawers.
			if (Drawer.StoredIn(source) != null && !Takes(target, source) && Applies(source, target)) return Deed.Apply;
			return Deed.None;
		}

		// One item, or several selected with the box.
		static bool Dragging()
		{
			return (ItemMouseDragHandler.current != null && ItemMouseDragHandler.current.IsDraggingItem)
				|| (ItemMultiSelectHandler.current != null && ItemMultiSelectHandler.current.IsGroupDragging);
		}

		static bool Takes(GameItem target, GameItem item)
		{
			return GeneralHelper.MayPlayerInsertInto(target) && target.MayHaveValidInventorySlot(item);
		}

		public static bool Wants(GameItem source, GameItem target)
		{
			return Which(source, target) != Deed.None;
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
			switch (Which(source, target))
			{
				case Deed.Absorb:
					Move(target, source);
					break;
				case Deed.Feed:
					Move(Drawer.StoredIn(source), Fed(source, target));
					break;
				case Deed.Link:
					Hoppers.Link(source, target);
					break;
				case Deed.Merge:
					// Onto the stack there, or into the empty drawer. The emptied drawer goes in Tidy.
					Move(Drawer.StoredIn(source), target);
					break;
				case Deed.Pair:
					Make(source, target);
					break;
				case Deed.Receive:
					Receive(source, target);
					break;
				case Deed.Apply:
					Apply(source, target);
					break;
			}
		}

		// As much of the item as the place takes, with the item's own sound.
		static void Move(GameItem item, GraphNodeStorage into)
		{
			GraphUtils.TryAcceptAll(into, item);
			Sound(item);
		}

		static void Sound(GameItem item)
		{
			AudioManager.Instance.TryPlayOne(item.soundDragEnd, item.soundDragStart);
		}

		// The drawer takes the target's place and holds both.
		public static void Make(GameItem source, GameItem target, bool quiet = false)
		{
			if (Pairs(source, target)) Wrap(target, source, -1, quiet);
		}

		// A new drawer in the target's place, holding the target and count of the source (-1: all);
		// if there is no room, the target back in place.
		static void Wrap(GameItem target, GameItem source, int count, bool quiet)
		{
			GameGridInventory home = (GameGridInventory)target.parentInventory;
			GridShape place = target.modifiedShape.Clone();
			Box box = Drawer.Around(target, home);
			if (box == null)
			{
				if (target.parentInventory == null)
				{
					target.modifiedShape = place;
					home.UncheckedAccept(target);
				}
				return;
			}
			box.drawer.modifiedShape = place;
			// Made by hand: this drawer is where the player wants these items, not something for
			// the automatic setting to empty into another drawer of the kind a moment later.
			if (!quiet) Auto.Released(box.drawer);
			home.UncheckedAccept(box.drawer);
			GraphUtils.TryAcceptAll(box.drawer, source, count);
			if (!quiet) Sound(target);
		}

		// ---- Part of a stack ----
		// The game's keys choose how much of a stack is dragged: Alt one, Shift half. Dropped on
		// a grid the game would set down one unit whatever was dragged, so the drop is the mod's
		// (Drop). With "Alt and Shift on the drawer" the keys also work on a drawer itself:
		// decided when the drag starts (Picked), carried out at the drop (Dropped).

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
			GameItem stored = Drawer.StoredIn(dragged);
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
			GameItem stored = Drawer.StoredIn(dragged);
			if (cancelled || stored == null) return;
			count = Math.Min(count, stored.MaxNumRemove());
			if (count < 1) return;
			if (onItem != null && onItem != dragged)
			{
				// Whatever takes the item (a machine, a container, a drawer of the kind), or the machine's open grid it lies in.
				GraphNodeStorage into = GeneralHelper.MayPlayerInsertInto(onItem) && onItem.MayHaveValidInventorySlot(stored) ? onItem : (GraphNodeStorage)GridOf(dragged, stored, onItem);
				if (into != null)
				{
					if (into != onItem || !Pack(stored, count, onItem, dragged)) GraphUtils.TryAcceptAll(into, stored, count);
				}
				// On a loose item of the kind: a drawer of both at its place, as two loose items make.
				else if (GeneralHelper.MayPlayerInsertInto(onItem.parentInventory) && Twins(stored, onItem, false)) Wrap(onItem, stored, count, false);
				return;
			}
			GameGridInventory grid = onInventory as GameGridInventory;
			if (grid == null || !GeneralHelper.MayPlayerInsertInto(grid)) return;
			if (count >= 2 && count < stored.unitCount && Drawer.Of(grid) == null)
			{
				Drop(stored as GameItemElement, count, grid, dragged);
				return;
			}
			// One unit, or into a drawer's window as many as were dragged.
			SlotMarker slot = grid.TryInventorySlot(stored, count, dragged.GetFakeRotatorCenteredPosition(), dragged.tempShape, stored.modifiedState);
			if (slot != null && slot.IsValid()) slot.TryAcceptOnce(count);
		}

		// Several units dropped on a closed container that takes drawers (a backpack): they go in
		// as a drawer of their own, as on an open grid, not loose. False if nothing was moved.
		static bool Pack(GameItem stored, int count, GameItem target, GameItem from)
		{
			count = Math.Min(count, Options.Cap);
			if (count < 2 || count >= stored.unitCount || Drawer.IsDrawer(target) || !Takes(target, from) || target.TryFindOneValidInventorySlot(from) == null) return false;
			GameItem part = stored.GetSplitItem(count);
			Box box = Drawer.Around(part, target);
			if (box != null)
			{
				box.drawer.modifiedShape = box.drawer.shape.Clone();
				GraphUtils.TryAcceptAll(target, box.drawer);
				// In, or already emptied into a drawer of the kind there.
				if (Drawer.Gone(box.drawer) || box.drawer.parentInventory != null) return true;
				part = Drawer.Stored(box);
			}
			// No room after all: back onto the stack.
			if (part != null) SlotMarker.StackItemUnchecked(part, stored, part.unitCount);
			if (box != null && !Drawer.Gone(box.drawer)) box.drawer.Destroy();
			return false;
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

			// Several: they become a drawer of their own at that spot.
			// No more of them than a drawer may hold.
			count = Math.Min(count, Options.Cap);
			GameItem part = item.GetSplitItem(count);
			Box box = Drawer.Around(part, grid);
			if (box == null)
			{
				SlotMarker.StackItemUnchecked(part, item, part.unitCount);
				return true;
			}
			box.drawer.modifiedShape = new GridShapeBuilder(item.modifiedShape).SetTransform(slot.itemGridShape);
			// Split off on purpose: not to be merged straight back by the automatic setting.
			Auto.Released(box.drawer);
			grid.UncheckedAccept(box.drawer);
			return true;
		}

		// ---- Unload ----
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
			// One call, however many there are (see Unpack).
			Auto.releasing = true;
			try { GraphUtils.TryAcceptAll(home, child); }
			finally { Auto.releasing = false; }
		}
	}
}
