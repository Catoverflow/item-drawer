using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace ItemDrawer
{
	// A drawer's built-in hoppers.
	//
	// A hopper works on the inventory it lies in, so for a drawer to send and receive, an
	// intake and an outlet have to lie in its grid. They are the game's own items, with the
	// game's own behaviour, settings and saving, placed outside the visible cells and switched
	// off so they are neither drawn nor clickable. A drawer gets one the first time it is
	// linked that way round, not before: most drawers are never linked, and every hopper in
	// the store is one more item for everything that walks the store's items.
	//
	// Towards the player the drawer stands in for them: a hopper dropped on a drawer, or a
	// drawer on a hopper, links the hopper to the built-in counterpart. The same drop again
	// takes the link away.
	internal static class Hoppers
	{
		const int HIDDEN_X = 100;
		const float STALE = 2f;     // links also change without anyone telling (a hopper sold, settings pasted)

		static readonly List<GameItem> none = new List<GameItem>();

		static int stamp;

		// Some link in the store was made or removed.
		public static void Changed()
		{
			stamp++;
		}

		// The id of the outlet an intake is linked to, 0 for none.
		static int LinkOf(GameItem intake)
		{
			return intake.GetTagReadonly(HopperHelper.LINK_INT).GetInt();
		}

		// ------------------------------------------------------------------------------
		// The two items
		// ------------------------------------------------------------------------------

		// The built-in hopper that pairs with this one: an outlet for an intake, an intake for
		// an outlet. Made now if the drawer has none yet and make is set.
		static GameItem End(Box box, GameItem other, bool make)
		{
			Refresh(box);
			if (HopperHelper.IsIntake(other))
			{
				if (box.outlet == null && make) box.outlet = BuiltIn(box, HopperHelper.OUTLET_ID, 1);
				return box.outlet;
			}
			if (HopperHelper.IsOutlet(other))
			{
				if (box.intake == null && make)
				{
					box.intake = BuiltIn(box, HopperHelper.INTAKE_ID, 0);
					Settings(box.intake);
				}
				return box.intake;
			}
			return null;
		}

		static GameItem BuiltIn(Box box, string identifier, int row)
		{
			GameItem hopper = DirectoryMaster.Item(identifier);
			// Named before it goes in, or the game numbers it like a hopper the player placed.
			GeneralHelper.SetCustomName(hopper, box.shownTitle ?? box.drawer.name);
			hopper.modifiedShape = new GridShapeBuilder(hopper.modifiedShape).SetPosition(HIDDEN_X, row);
			box.grid.UncheckedAccept(hopper);
			return hopper;
		}

		// A hopper that arrived in the drawer's grid: one just made, or one from a save.
		public static void Adopt(Box box, GameItem hopper)
		{
			if (HopperHelper.IsIntake(hopper) && box.intake == null) box.intake = hopper;
			else if (HopperHelper.IsOutlet(hopper) && box.outlet == null) box.outlet = hopper;
			GameItemElement element = hopper as GameItemElement;
			if (element != null && element.handler != null) element.handler.gameObject.SetActive(false);
		}

		// Forget hoppers that are gone, and keep the intake's settings as the mod's.
		public static void Refresh(Box box)
		{
			if (box.intake != null && Drawer.Gone(box.intake)) box.intake = null;
			if (box.outlet != null && Drawer.Gone(box.outlet)) box.outlet = null;
			if (box.intake != null) Settings(box.intake);
		}

		// The built-in intake has no settings of its own for the player: a drawer holds one kind
		// of item, so there is nothing to filter, and it sends as soon as something arrives. Kept as the game's tags because the game's own hopper code reads them.
		static void Settings(GameItem intake)
		{
			Flag(intake, HopperHelper.ON_ADD_BOOL, true);
			Flag(intake, HopperHelper.ON_MOVE_BOOL, false);
			Number(intake, HopperHelper.FILTER_MODE_INT, 0);
			Number(intake, HopperHelper.KEEP_INT, 0);
			if (!string.IsNullOrEmpty(intake.GetTagReadonly(HopperHelper.FILTER_STRING).GetString())) HopperHelper.SetFilterList(intake, new List<string>());
		}

		static void Flag(GameItem item, string tag, bool value)
		{
			if (item.GetTagReadonly(tag).GetBool() != value) item.ModifyTag(tag, state => state.Enable().SetBool(value));
		}

		static void Number(GameItem item, string tag, int value)
		{
			if (item.GetTagReadonly(tag).GetInt() != value) item.ModifyTag(tag, state => state.Enable().SetInt(value));
		}

		// What other hoppers show as the place they are linked to.
		public static void Name(Box box, string name)
		{
			if (box.intake != null && GeneralHelper.GetCustomName(box.intake) != name) GeneralHelper.SetCustomName(box.intake, name);
			if (box.outlet != null && GeneralHelper.GetCustomName(box.outlet) != name) GeneralHelper.SetCustomName(box.outlet, name);
		}

		// ------------------------------------------------------------------------------
		// Linking by drop
		// ------------------------------------------------------------------------------

		// A drawer dropped on a hopper the player placed, or such a hopper dropped on a drawer.
		public static bool Links(GameItem source, GameItem target)
		{
			if (!Drawer.enabled || source == null || target == null) return false;
			GameItem drawer = Drawer.IsDrawer(source) ? source : (Drawer.IsDrawer(target) ? target : null);
			if (drawer == null) return false;
			GameItem hopper = drawer == source ? target : source;
			if (!HopperHelper.IsHopper(hopper) || Drawer.Holding(hopper) != null || Drawer.Of(drawer) == null) return false;
			return GeneralHelper.IsItemOwned(drawer, hopper);
		}

		public static void Link(GameItem source, GameItem target)
		{
			GameItem drawer = Drawer.IsDrawer(source) ? source : target;
			GameItem hopper = drawer == source ? target : source;
			Box box = Drawer.Of(drawer);
			GameItem own = End(box, hopper, true);
			if (own == null) return;
			GameItem intake = HopperHelper.IsIntake(hopper) ? hopper : own;
			GameItem outlet = intake == hopper ? own : hopper;
			// Linked to each other already: the same drop again unlinks.
			if (LinkOf(intake) == outlet.GetUniqueID()) HopperHelper.Unlink(intake);
			else HopperHelper.Link(intake, outlet);
			Changed();
			Drawer.Recheck(box);
			AudioManager.Instance.Play3("scanner_activate");
		}

		// A link to or from this hopper has just gone. If it was a drawer's, the drawer is
		// looked at again after the move: empty and no longer linked, it has no reason to stay.
		public static void Recheck(GameItem hopper)
		{
			if (hopper != null && HopperHelper.IsHopper(hopper)) Drawer.Recheck(Drawer.Holding(hopper));
		}

		// ------------------------------------------------------------------------------
		// What a drawer is linked to
		// ------------------------------------------------------------------------------
		//
		// The game finds the other end of a link by walking every item in the store. The answer
		// is kept until a link changes, and for two seconds at most.

		// The outlet the drawer sends to, or null.
		public static GameItem Target(Box box)
		{
			GameItem intake = box.intake;
			if (intake == null || Drawer.Gone(intake) || LinkOf(intake) == 0) return null;
			if (box.onwardStamp != stamp || Time.unscaledTime - box.onwardTime > STALE || (box.onward != null && Drawer.Gone(box.onward)))
			{
				box.onwardStamp = stamp;
				box.onwardTime = Time.unscaledTime;
				box.onward = HopperHelper.FindOutlet(intake);
			}
			return box.onward;
		}

		// The intakes that send to the drawer.
		public static List<GameItem> Feeders(Box box)
		{
			if (box.outlet == null || Drawer.Gone(box.outlet)) return none;
			if (box.feeders == null || box.feedersStamp != stamp || Time.unscaledTime - box.feedersTime > STALE)
			{
				box.feedersStamp = stamp;
				box.feedersTime = Time.unscaledTime;
				box.feeders = HopperHelper.FindIntakesOf(box.outlet);
			}
			return box.feeders;
		}

		// Part of a chain: it sends somewhere, or something sends to it.
		public static bool Linked(Box box)
		{
			if (box.intake != null && !Drawer.Gone(box.intake) && LinkOf(box.intake) != 0) return true;
			return Feeders(box).Count > 0;
		}

		// ------------------------------------------------------------------------------
		// Sending on
		// ------------------------------------------------------------------------------

		// Where something arriving at this drawer may go straight on to, or null.
		//
		// A drawer between a farm and a blender would otherwise take every item twice: stacked
		// in (the item is destroyed), then split off again (a new item is built) for the
		// blender. So an arriving item is offered to the place the drawer's intake is linked to
		// first, and only what that place does not take enters the drawer.
		public static GameInventory Onward(Box box, GameItem arriving)
		{
			GameItem outlet = Target(box);
			GameInventory to = outlet != null ? outlet.parentInventory : null;
			if (to == null || to == box.grid) return null;
			// A place that takes several units in one slot (another drawer; a blender that blends
			// a stack in one go) is better served whole: let the item in, and the built-in
			// intake sends the stack once this frame's arrivals are all here.
			return TakesStacks(to, arriving) ? null : to;
		}

		// The game's own question to an inventory: how many of this item does one slot hold?
		// Without an answer, one.
		static bool TakesStacks(GameInventory inventory, GameItem item)
		{
			Func<GameItem, GameInventory, SlotMarker, int> ask = inventory.maxSlotAmountItemFunc;
			if (ask == null || item == null) return false;
			SlotMarker slot = new SlotMarker { item = item, inventory = inventory };
			try
			{
				foreach (Delegate one in ask.GetInvocationList())
				{
					if (((Func<GameItem, GameInventory, SlotMarker, int>)one)(item, inventory, slot) > 1) return true;
				}
			}
			catch (Exception)
			{
			}
			return false;
		}

		// The beta's hoppers blend what is waiting in a feed dispenser before they deliver to
		// it. The release build (0.46D) has no such call and its hoppers do without, so it is
		// looked up rather than called by name.
		static Func<GameInventory, bool> flush;
		static bool flushSought;

		public static void Flush(GameInventory to)
		{
			if (!flushSought)
			{
				flushSought = true;
				try
				{
					MethodInfo found = AccessTools.Method(typeof(MachineFeedDispenser), "FlushPendingAutoBlend", new Type[] { typeof(GameInventory) });
					if (found != null) flush = (Func<GameInventory, bool>)Delegate.CreateDelegate(typeof(Func<GameInventory, bool>), found);
				}
				catch (Exception)
				{
				}
			}
			if (flush != null) flush(to);
		}

		// The drawer got more this frame: its intake runs.
		public static void Send(Box box)
		{
			if (Drawer.Gone(box.drawer)) return;
			GameItem intake = box.intake;
			if (intake != null && !Drawer.Gone(intake) && intake.parentInventory == box.grid) HopperHelper.RunAndRecord(intake);
		}
	}
}
