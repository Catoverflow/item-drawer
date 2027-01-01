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
		// Part of a drawer dragged out with a split key goes through the same list (Choose).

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
			string what = reason;
			if (reason == null)
			{
				Diff diff = Identity.Difference(source, target, true);
				if (diff == null) return true;
				reason = diff.log;
				what = diff.kind + " " + diff.tag;
			}
			Identity.Tell(source, reason, what);
			return false;
		}

		// Two loose liquid containers that are a pair, both empty or both full. The game's own
		// answer to that drop is to pour, so the mod is never asked (MayTargetPatch); between
		// these a pour moves nothing, and they become a drawer (TargetPatch). Two that are
		// partly filled are poured, alike or not. (Full ones are a pair only where the player
		// has chosen to stack such: Identity.Refusal.)
		public static bool Bottles(GameItem source, GameItem target)
		{
			return Liquid(source, target) && Still(source, target) && Pairs(source, target);
		}

		// A pair that the drop pours all the same, being partly filled: said under the game's hint (HintPatch).
		public static bool Poured(GameItem source, GameItem target)
		{
			return Liquid(source, target) && !Still(source, target) && Pairs(source, target);
		}

		static bool Liquid(GameItem source, GameItem target)
		{
			return target != null && source.IsTag(LiquidContainerHelper.LIQUID_CONTAINER_TAG) && target.IsTag(LiquidContainerHelper.LIQUID_CONTAINER_TAG);
		}

		static bool Still(GameItem source, GameItem target)
		{
			return (WaterHelper.IsEmpty(source) && WaterHelper.IsEmpty(target)) || (WaterHelper.IsFull(source) && WaterHelper.IsFull(target));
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
			if (!Feeds(source, target))
			{
				if (target != null) Idle(source, target.GetParentItem(), target);
				return false;
			}
			Box box = Drawer.Of(source);
			GameItem stored = Drawer.Stored(box);
			int before = stored.unitCount;
			GraphUtils.TryAcceptAll(target, stored);
			bool fed = Drawer.Gone(stored) || stored.parentInventory != box.grid || stored.unitCount < before;
			if (!fed) Idle(source, target.GetParentItem(), target, true);
			return fed;
		}

		// For the log, once per pair of kinds: a drawer brought to a machine that got nothing of
		// it, with the answers that decided so.
		static void Idle(GameItem source, GameItem machine, GraphNodeStorage asked, bool offered = false)
		{
			GameItem stored = Drawer.enabled ? Drawer.StoredIn(source) : null;
			// Not where the drawer itself goes in: that is an ordinary drop.
			if (stored == null || machine == null || asked == null || !machine.IsGameItemType("MACHINE") || asked.MayHaveValidInventorySlot(source)) return;
			string where = asked == machine ? "" : " (a grid of it)";
			Identity.Note("idle " + stored.identifier + " " + machine.identifier + where + offered,
				"a drawer of " + stored.identifier + " on " + machine.identifier + where + ": " + (offered ? "offered, nothing went in" : "nothing to do")
				+ "; takes the item " + asked.MayHaveValidInventorySlot(stored)
				+ ", room for the item " + (asked.TryFindOneValidInventorySlot(stored) != null));
		}

		// A drawer used on something its item can be used on (scrap metal on a toolbox), by a
		// drop or with the drawer equipped: one item comes out and is used on it, as if dragged
		// out of the drawer and dropped there.
		static bool Applies(GameItem source, GameItem target)
		{
			if (!Drawer.enabled || source == target || target == null || Drawer.IsDrawer(target) || Drawer.Holding(target) != null) return false;
			return Fires(source, target);
		}

		// Asked as the one item that would come out (Apply): what takes single items only, such
		// as an Artisan Workshop pack counted by cells, refuses the whole stack.
		static bool Fires(GameItem source, GameItem target)
		{
			GameItem stored = Drawer.StoredIn(source);
			if (stored == null) return false;
			loose++;
			int count = Units.One(stored);
			try { return stored.MayTarget(target) && stored.CanTarget(target); }
			finally { Units.All(stored, count); loose--; }
		}

		// An item used on a drawer whose item it can be used on (a gun part on a drawer of gun
		// frames), or dropped or clicked (equipped) on a drawer of empty containers that take it
		// (berries on wine bottles): one comes out next to the drawer, and the item is used on
		// that one or put into it. The item may itself come out of a drawer.
		static bool Receives(GameItem source, GameItem target)
		{
			if (!Drawer.enabled || source == null || source == target || !Drawer.IsDrawer(target) || Drawer.Holding(source) != null || HopperHelper.IsHopper(source)) return false;
			GameItem inside = Drawer.StoredIn(target);
			GameItem used = Drawer.IsDrawer(source) ? Drawer.StoredIn(source) : source;
			// One of its own kind goes into the drawer.
			if (inside == null || used == null || !inside.MayRemove() || Drawer.Fits(Drawer.Of(target), used)) return false;
			if (Drawer.WouldTake(Drawer.Of(target), used)) return true;
			// Both asked as single items (see Applies).
			loose++;
			int count = Units.One(inside), uses = used != source ? Units.One(used) : 0;
			try { return used.MayTarget(inside) && used.CanTarget(inside); }
			finally
			{
				Units.All(used, uses);
				Units.All(inside, count);
				loose--;
			}
		}

		// only: of a drawer dragged with a split key, so many of its items go into the one that
		// comes out, and nothing is used on it.
		static void Fill(GameItem source, GameItem drawer, int only)
		{
			Box box = Drawer.Of(drawer);
			GameItem used = Drawer.IsDrawer(source) ? Drawer.StoredIn(source) : source;
			if (only == 0 && used != null && !Drawer.WouldTake(box, used))
			{
				Inside(source, box);
				return;
			}
			GameItem one = Drawer.Take(drawer, 1);
			if (one == null) return;
			// Not to be taken in again before it is used.
			Auto.Released(one);
			// It has to lie somewhere: what is made of it (a gun of its frame) is put there.
			if (SetDown(one, drawer.parentInventory))
			{
				if (only > 0) Insert(source, one, only);
				else
				{
					// As the game's drop on an item: first into it, then used on it. A click with
					// the item equipped puts one in as well, where the game's own click only uses.
					Insert(source, one, Dragging() ? -1 : 1);
					if (Drawer.IsDrawer(source))
					{
						if (Applies(source, one)) Apply(source, one);
					}
					else if (Allowed(source, one))
					{
						ItemBehaviourManager.current?.Target(source, one);
						if (!Drawer.Gone(source) && !Drawer.Gone(one) && Allowed(source, one)) source.Target(one);
					}
				}
				Auto.Used(one);
				if (Drawer.Gone(one) || one.unitCount < 1) return;
			}
			// No room, or nothing came of it: back in. Changed: it stays out, as any arrival.
			if (!Drawer.Gone(drawer) && Drawer.Fits(box, one)) GraphUtils.TryAcceptAll(box.grid, one);
			if (Left(one)) GraphUtils.EmporiumTryAdd(one);
			else Auto.Landed(one);
		}

		// Something used on a drawer whose item takes nothing in (a scanner on bottles, a gun
		// part on frames): on the stored item where it lies, the others split off and kept aside
		// meanwhile, so that nothing is seen to leave the drawer and come back. What becomes of
		// the two afterwards: Drawer.Rejoin.
		static void Inside(GameItem source, Box box)
		{
			GameItem one = Drawer.Stored(box);
			if (one == null || !one.MayRemove()) return;
			GameItem rest = one.unitCount > 1 ? one.GetSplitItem(one.unitCount - 1) : null;
			// Asked and used as if it lay loose, as the one outside the drawer was.
			loose++;
			try
			{
				if (Drawer.IsDrawer(source))
				{
					if (Fires(source, one)) Apply(source, one);
				}
				else if (source.MayTarget(one) && source.CanTarget(one))
				{
					ItemBehaviourManager.current?.Target(source, one);
					if (!Drawer.Gone(source) && !Drawer.Gone(one) && source.MayTarget(one) && source.CanTarget(one)) source.Target(one);
				}
			}
			finally
			{
				loose--;
				if (rest != null) Drawer.Rejoin(box, one, rest);
			}
		}

		// As much of the dragged item as is on the mouse and fits; of a drawer, of what it holds,
		// or so many (a split key, or the one of a click with the item equipped).
		static void Insert(GameItem source, GameItem into, int count)
		{
			GameItem item = Drawer.IsDrawer(source) ? Drawer.StoredIn(source) : source;
			if (item != null && Takes(into, item)) GraphUtils.TryAcceptAll(into, item, count > 0 ? count : Carried(item));
		}

		static readonly System.Reflection.FieldInfo carriedItem = HarmonyLib.AccessTools.Field(typeof(ItemMouseDragHandler), "currentItem");
		static readonly System.Reflection.FieldInfo carriedCount = HarmonyLib.AccessTools.Field(typeof(ItemMouseDragHandler), "currentRemove");

		// How many of a stack the game has on the mouse (its own keys: left Alt one, left Shift
		// half); else all of it.
		static int Carried(GameItem item)
		{
			ItemMouseDragHandler drag = ItemMouseDragHandler.current;
			if (drag == null || !drag.IsDraggingItem || carriedItem == null || carriedCount == null || carriedItem.GetValue(drag) != item) return item.unitCount;
			return Math.Min(item.unitCount, Math.Max(1, (int)carriedCount.GetValue(drag)));
		}

		static bool Allowed(GameItem source, GameItem target)
		{
			loose++;
			try { return source.MayTarget(target) && source.CanTarget(target); }
			finally { loose--; }
		}

		// Where what comes out of a drawer is set down: the grid the drawer lies in, else the
		// grid that one's owner lies in, and so on outwards, at last where the game puts what
		// finds no room in the store. False if there is none: the item is where it was.
		public static bool SetDown(GameItem item, GameInventory home)
		{
			GameInventory from = item.parentInventory;
			// No drawer on the way takes it in.
			Auto.releasing = true;
			try
			{
				GameInventory grid = home;
				for (int i = 0; i < 16 && grid != null && Waits(item, from); i++)
				{
					GraphUtils.TryAcceptAll(grid, item);
					GameItem owner = grid.GetParentItem();
					grid = owner != null ? owner.parentInventory : null;
				}
				if (Waits(item, from))
				{
					foreach (GraphNodeStorage place in GraphUtils.GetStoreSpillChain())
					{
						if (place != null && Waits(item, from)) GraphUtils.TryAcceptAll(place, item);
					}
				}
			}
			finally { Auto.releasing = false; }
			return !Drawer.Gone(item) && item.parentInventory != null && item.parentInventory != from;
		}

		static bool Waits(GameItem item, GameInventory from)
		{
			return !Drawer.Gone(item) && item.unitCount > 0 && item.parentInventory == from;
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
			if (Left(one) && !SetDown(one, home)) GraphUtils.EmporiumTryAdd(one);
			// Used up by count rather than destroyed: nothing holds it any more.
			if (!Drawer.Gone(one) && one.parentInventory == null && one.unitCount < 1) one.Destroy();
		}

		static bool Left(GameItem item)
		{
			return !Drawer.Gone(item) && item.parentInventory == null && item.unitCount > 0;
		}

		enum Deed { None, Absorb, Feed, Link, Merge, Pair, Receive, Apply, Join }

		// count: of a drawer dragged with a split key, how many of its items are on the mouse
		// (Picked); 0 for a whole item. One list for both, so that neither misses what the
		// other does.
		static Deed Which(GameItem source, GameItem target, int count)
		{
			if (!TargetQueries.Enter(source, target)) return Deed.None;
			try { return Choose(source, target, count); }
			finally { TargetQueries.Leave(source, target); }
		}

		static Deed Choose(GameItem source, GameItem target, int count)
		{
			// A click with the drawer equipped (or picked to Use) only uses its item: the game's
			// click calls Target alone, where a drop first puts the item into what it lands on.
			if (count == 0 && Drawer.IsDrawer(source) && !Dragging()) return Applies(source, target) ? Deed.Apply : Receives(source, target) ? Deed.Receive : Deed.None;
			// Feed first: a drawer dropped on an item of its kind that lies in a machine fills
			// the machine and does not take the item out of it.
			if (Into(source, target, count) != null) return Deed.Feed;
			if (count > 0)
			{
				// The drawer stays where it is: it takes nothing in and is not linked, and a
				// drawer of its kind was a place for the items above.
				if (Joins(source, target)) return Deed.Join;
			}
			else
			{
				if (Absorbs(source, target)) return Deed.Absorb;
				if (Hoppers.Links(source, target)) return Deed.Link;
				if (Merges(source, target)) return Deed.Merge;
				if (Pairs(source, target)) return Deed.Pair;
			}
			if (Receives(source, target)) return Deed.Receive;
			// Last, as the game's drop uses an item only after trying to put it in; a target that
			// takes the drawer itself gets the drawer. Contents first: Takes asks the target, and
			// another mod's answer there can ask MayTarget again (Artisan Workshop's packaging
			// machine did so for every pack). TargetQueries ends what is left of such a circle.
			if (Drawer.StoredIn(source) != null && (count > 0 || !Takes(target, source)) && Applies(source, target)) return Deed.Apply;
			Idle(source, target, target);
			return Deed.None;
		}

		// Where a drawer's items go when it is dropped on the target (Fed). With a count the
		// drawer itself stays behind, so whatever takes the item will do: a container that
		// would take the drawer, a drawer of the kind.
		static GraphNodeStorage Into(GameItem source, GameItem target, int count)
		{
			if (count == 0) return Fed(source, target);
			GameItem stored = Drawer.enabled ? Drawer.StoredIn(source) : null;
			if (stored == null || target == null || source == target) return null;
			return Takes(target, stored) ? target : (GraphNodeStorage)GridOf(source, stored, target);
		}

		// Part of a drawer dropped on a loose item of its kind: a drawer of both in that item's
		// place, as two loose items make.
		static bool Joins(GameItem source, GameItem target)
		{
			GameItem stored = Drawer.StoredIn(source);
			return stored != null && target != null && GeneralHelper.MayPlayerInsertInto(target.parentInventory) && Twins(stored, target, false);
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
			return Which(source, target, 0) != Deed.None;
		}

		// The pair the mod last said yes to. The game's question and its use of the answer are
		// separate calls; this is how the second knows the yes was the mod's.
		static GameItem askedSource, askedTarget;

		public static void Ask(GameItem source, GameItem target, bool yes)
		{
			askedSource = yes ? source : null;
			askedTarget = yes ? target : null;
		}

		// CanTarget's question, put only where the game's own answer is no (CanTargetPatch): the
		// mod's yes to the pair; or a pair the game keeps for a use of its own (MayTarget) that
		// cannot be done between the two as they are, one full compacted block on another. The
		// drop would do nothing: they become a drawer.
		public static bool Asked(GameItem source, GameItem target)
		{
			if (Mine(source, target)) return true;
			if (!Pairs(source, target)) return false;
			Ask(source, target, true);
			return true;
		}

		public static bool Mine(GameItem source, GameItem target)
		{
			return source != null && askedSource == source && askedTarget == target;
		}

		public static void Use(GameItem source, GameItem target)
		{
			Ask(null, null, false);
			Act(source, target, 0);
		}

		// count: as for Which.
		static void Act(GameItem source, GameItem target, int count)
		{
			switch (Which(source, target, count))
			{
				case Deed.Absorb:
					Move(target, source);
					break;
				case Deed.Feed:
					GameItem fed = Drawer.StoredIn(source);
					GraphNodeStorage into = Into(source, target, count);
					if (count > 0)
					{
						// Several into a closed container that takes drawers go in as a drawer of their own.
						if (into != target || !Pack(fed, count, target, source)) GraphUtils.TryAcceptAll(into, fed, count);
						break;
					}
					int had = fed.unitCount;
					Move(fed, into);
					if (!Drawer.Gone(fed) && Drawer.Holding(fed) != null && fed.unitCount == had) Idle(source, target, into, true);
					break;
				case Deed.Join:
					Wrap(target, Drawer.StoredIn(source), count, false);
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
					// With a count, into a container that comes out of the drawer go that many;
					// where the item is used on what the drawer holds, it is one as ever.
					Fill(source, target, count > 0 && Drawer.WouldTake(Drawer.Of(target), Drawer.StoredIn(source)) ? count : 0);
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
			Box box = Alone(target, quiet);
			if (box == null) return;
			GraphUtils.TryAcceptAll(box.drawer, source, count);
			if (!quiet) Sound(target);
		}

		// A new drawer in the item's place, holding it; null, and the item back in place, if a
		// drawer cannot lie there.
		public static Box Alone(GameItem item, bool quiet)
		{
			GameGridInventory home = (GameGridInventory)item.parentInventory;
			GridShape place = item.modifiedShape.Clone();
			Box box = Drawer.Around(item, home);
			if (box == null)
			{
				if (item.parentInventory == null)
				{
					item.modifiedShape = place;
					home.UncheckedAccept(item);
				}
				return null;
			}
			box.drawer.modifiedShape = place;
			// Made by hand: this drawer is where the player wants these items, not something for
			// the automatic setting to empty into another drawer of the kind a moment later.
			if (!quiet) Auto.Released(box.drawer);
			home.UncheckedAccept(box.drawer);
			return box;
		}

		// ---- Part of a stack ----
		// The game's keys choose how much of a stack is dragged: Alt one, Shift half. Dropped on
		// a grid the game would set down one unit whatever was dragged, so the drop is the mod's
		// (Drop). With "Split drawers by dragging" two keys do the same on a drawer itself:
		// decided when the drag starts (Picked), carried out at the drop (Dropped).

		public static GameItem partialOf;
		public static int partialCount;

		public static void Picked(GameItemElement dragged)
		{
			partialOf = null;
			partialCount = 0;
			if (!Drawer.enabled || !Patches.Has(Patches.DROP) || !Options.Direct || !Drawer.IsDrawer(dragged)) return;
			// Half wins over one, as in the game.
			bool half = Keys.HalfHeld, one = !half && Keys.OneHeld;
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
				Act(dragged, onItem, count);
				return;
			}
			if (onInventory == null || !GeneralHelper.MayPlayerInsertInto(onInventory)) return;
			// A machine's open grid that takes the items and no drawer: they go in loose, as a
			// whole drawer's do (Feed).
			if (count >= 2 && Feeds(dragged, onInventory))
			{
				GraphUtils.TryAcceptAll(onInventory, stored, count);
				Sound(stored);
				return;
			}
			GameGridInventory grid = onInventory as GameGridInventory;
			if (grid != null && count >= 2 && count < stored.unitCount && Drawer.Of(grid) == null)
			{
				Drop(stored as GameItemElement, count, grid, dragged);
				return;
			}
			// One unit, or into a drawer's window as many as were dragged; into a place that is
			// no grid (a machine's single slot, a shelf that scrolls), as many as it takes.
			SlotMarker slot = onInventory.TryInventorySlot(stored, count, dragged.GetFakeRotatorCenteredPosition(), dragged.tempShape, stored.modifiedState);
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
		// too. Not a linked one: it is emptied and stays for its links, as one a hopper drains
		// does. An empty one has only its hoppers for the game to hand over: unloaded again, it
		// goes, links and all.
		public static void Unload(Box box, GameItem child)
		{
			if (!Drawer.enabled) return;
			// Decided at the first of the calls: after it the drawer is empty.
			if (!box.closing && !box.emptying && Drawer.Stored(box) != null && Hoppers.Linked(box)) box.emptying = true;
			if (!box.emptying) box.closing = true;
			// Looked at again even if nothing moves: a last item with no room outside takes the
			// drawer's place, and an empty drawer has only its hoppers to be asked about.
			Drawer.Recheck(box);
			if (HopperHelper.IsHopper(child)) return;
			GameInventory home = box.drawer.parentInventory;
			if (home == null) return;
			// One call, however many there are (see Unpack).
			Auto.releasing = true;
			try { GraphUtils.TryAcceptAll(home, child); }
			finally { Auto.releasing = false; }
		}
	}
}
