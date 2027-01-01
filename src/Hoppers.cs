using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace ItemDrawer
{
	// A drawer's built-in hoppers: the game's own intake and outlet items, lying in the
	// drawer's grid outside the visible cells and switched off. Made the first time the drawer
	// is linked that way round. A hopper dropped on a drawer, or a drawer on a hopper, links
	// to the built-in counterpart; the same drop again unlinks.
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
		public static int LinkOf(GameItem intake)
		{
			return intake.GetTagReadonly(HopperHelper.LINK_INT).GetInt();
		}

		// ---- The two items ----
		// The built-in hopper that pairs with this one: an outlet for an intake, an intake for
		// an outlet. Made now if the drawer has none yet.
		static GameItem End(Box box, GameItem other)
		{
			Refresh(box);
			if (HopperHelper.IsIntake(other))
			{
				if (box.outlet == null) box.outlet = BuiltIn(box, HopperHelper.OUTLET_ID, 1);
				return box.outlet;
			}
			if (!HopperHelper.IsOutlet(other)) return null;
			if (box.intake == null)
			{
				box.intake = BuiltIn(box, HopperHelper.INTAKE_ID, 0);
				Settings(box.intake);
			}
			return box.intake;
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

		// The built-in intake has no settings for the player: no filter, and it sends on arrival.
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

		// ---- Linking by drop ----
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
			GameItem own = End(box, hopper);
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

		// The game links or unlinks hoppers the player placed in two places: one dropped on
		// another, and the Unlink button of an intake's window. Either may take away what fed a
		// drawer: the empty ones that were kept for their links are looked at again after the
		// move, and go if nothing is left. Links made some other way are noticed within STALE.
		public static void Relinked()
		{
			Changed();
			Drawer.Unfed();
		}

		// ---- What a drawer is linked to ----
		// The game finds the other end of a link by walking every item in the store. The answer
		// is kept until a link is known to have changed, and for two seconds at most.

		// The outlet the drawer sends to, or null.
		public static GameItem Target(Box box)
		{
			GameItem intake = box.intake;
			int link = intake == null || Drawer.Gone(intake) ? 0 : LinkOf(intake);
			if (link == 0) return null;
			// Its own link is a number on the intake: read each time, so a change is seen at once.
			if (box.onwardStamp != stamp || box.onwardLink != link || Time.unscaledTime - box.onwardTime > STALE || (box.onward != null && Drawer.Gone(box.onward)))
			{
				box.onwardStamp = stamp;
				box.onwardLink = link;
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
			return (box.intake != null && !Drawer.Gone(box.intake) && LinkOf(box.intake) != 0) || Feeders(box).Count > 0;
		}

		// ---- Sending on ----
		// Where something arriving at this drawer may go straight on to, or null: the place the
		// drawer's intake is linked to is offered it first, so that it is not stacked in and
		// split off again.
		public static GameInventory Onward(Box box, GameItem arriving)
		{
			GameItem outlet = Target(box);
			GameInventory to = outlet != null ? outlet.parentInventory : null;
			if (to == null || to == box.grid) return null;
			// A place that takes several units in one slot is served whole by the built-in intake.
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
			catch (Exception e) { Mod.Fail("slot rule", e); }
			return false;
		}

		// As the game's hoppers do before a delivery.
		public static void Flush(GameInventory to)
		{
			MachineFeedDispenser.FlushPendingAutoBlend(to);
			MachineBlender.FlushPendingAutoBlend(to);
		}

		// The drawer got more this frame: its intake runs.
		public static void Send(Box box)
		{
			if (Drawer.Gone(box.drawer)) return;
			GameItem intake = box.intake;
			if (intake != null && !Drawer.Gone(intake) && intake.parentInventory == box.grid) HopperHelper.RunAndRecord(intake);
			if (box.count >= Options.Cap) Beside(box);
		}

		// The drawer is full now, and says so in its tag (Drawer.FULL). An intake lying beside
		// it that sends on what arrives runs when something is set down in its container; what
		// filled the drawer went into the drawer. So such an intake runs now: one that lists
		// the tag sends the full drawer on at once, not at the next arrival or at night.
		static void Beside(Box box)
		{
			GameInventory home = Drawer.Gone(box.drawer) ? null : box.drawer.parentInventory;
			if (home == null) return;
			foreach (GameItem other in home.childItems)
			{
				if (!HopperHelper.IsIntake(other) || !HopperHelper.IsOnAdd(other) || LinkOf(other) == 0 || !GeneralHelper.IsItemOwned(other)) continue;
				HopperHelper.RunAndRecord(other);
				if (Drawer.Gone(box.drawer) || box.drawer.parentInventory != home) return;
			}
		}
	}
}
