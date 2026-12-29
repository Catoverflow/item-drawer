using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;

namespace ItemDrawer
{
	// ---- Stacking ----
	// GameItem.MayStack(otherItem). An item fits on the stack in a drawer when it is identical to
	// it, whatever another mod says that stacks the item by looser rules (可叠钥匙卡: by its kind).
	internal static class StackPatch
	{
		static void Postfix(GameItem __instance, GameItem __0, ref bool __result)
		{
			try
			{
				if (__0 == null || __instance == __0 || __instance.identifier != __0.identifier) return;
				bool mine = Drawer.Holding(__instance) != null, theirs = Drawer.Holding(__0) != null;
				if (!mine && !theirs) return;
				// The stored one comes first; one that is not in a drawer yet must be storable.
				if (!(mine && theirs) && !Identity.Storable(mine ? __0 : __instance)) __result = false;
				else __result = mine ? Identity.Same(__instance, __0) : Identity.Same(__0, __instance);
			}
			catch (Exception e) { Mod.Fail("stack", e); }
		}
	}

	// GameItem.MaxNumAdd(slot). The game takes the smaller of what the inventory allows in a slot
	// and what the item itself allows; an item another mod stacks (可叠钥匙卡: five) would fill a
	// drawer at once. In a drawer the drawer's limit counts. First: a mod that puts its own limit
	// on here (Item Stacking) still does, and also checks it when the items move.
	internal static class RoomPatch
	{
		[HarmonyPriority(Priority.First)]
		static void Postfix(GameItem __instance, SlotMarker __0, ref int __result)
		{
			try
			{
				if (__0 == null || __instance.maxSlotAmountItemFunc == null || Drawer.Of(__0.inventory) == null || HopperHelper.IsHopper(__instance)) return;
				__result = Options.Cap - (__0.targetItem != null ? __0.targetItem.unitCount : 0);
			}
			catch (Exception e) { Mod.Fail("room", e); }
		}
	}

	// ChemicalHelper.HandleTemperatureReaction(container): the reactions of the liquid in a
	// container, run by the container's own once-a-second function. In a stored container
	// they are every unit's (Drawer.Reacts).
	internal static class ReactPatch
	{
		static void Prefix(GameItem __0, out Box __state)
		{
			__state = null;
			try { if (Drawer.enabled) __state = Drawer.Reacts(__0); }
			catch (Exception e) { Mod.Fail("react", e); }
		}

		static void Postfix(GameItem __0, Box __state)
		{
			try { if (__state != null) Drawer.Reacted(__state, __0); }
			catch (Exception e) { Mod.Fail("react", e); }
		}
	}

	// GameItem.GetSplitItem(requestedAmount). What comes off the stack is a copy of the stored
	// item, not a fresh one built from its id.
	internal static class SplitPatch
	{
		// Each unit's values (see Units), read while the stack still has them all.
		static void Prefix(GameItem __instance, out List<string> __state)
		{
			__state = null;
			try { __state = Units.Of(__instance); }
			catch (Exception e) { Mod.Fail("split", e); }
		}

		static void Postfix(GameItem __instance, GameItem __result, int __0, List<string> __state)
		{
			try
			{
				if (__result == null || __result == __instance) return;
				Box box = Drawer.Holding(__instance);
				if (box == null)
				{
					// A stack that left a drawer whole and is split elsewhere. Not the game's own stacks
					// (not bought yet) nor another mod's (those have a stacking rule of their own).
					if (__instance.mayStackItemFunc == null && GeneralHelper.IsItemOwned(__instance) && !__instance.IsTag(GameCharacterItem.TAG_NOT_PURCHASED))
					{
						Identity.Copy(__instance, __result);
						Contents.Fill(__instance, __result);
					}
				}
				else
				{
					Identity.Copy(__instance, __result);
					Drawer.Restore(box, __instance, __result);
					Bought.Add(box, -(long)Bought.Of(__instance) * __0);
					Auto.Released(__result);
				}
				Units.Split(__instance, __result, __0, __state);
			}
			catch (Exception e) { Mod.Fail("split", e); }
		}
	}

	// SlotMarker.StackItemUnchecked(item, targetItem, amount). Keeps the purchase sums right,
	// and remembers the emptied item: the game drops it without destroying it.
	internal static class SpentPatch
	{
		internal sealed class Move
		{
			public Box from;
			public long paid;
			public Units.Plan units;
		}

		static void Prefix(GameItem __0, GameItem __1, int __2, out Move __state)
		{
			__state = null;
			try
			{
				if (__0 == null) return;
				__state = new Move { from = Drawer.Holding(__0), paid = (long)Bought.Of(__0) * (__2 == -1 ? __0.unitCount : __2), units = Units.Stacking(__0, __1, __2) };
			}
			catch (Exception e) { Mod.Fail("spent", e); }
		}

		static void Postfix(GameItem __0, GameItem __1, Move __state)
		{
			try
			{
				if (__state != null) Units.Stacked(__state.units);
				Box into = Drawer.Holding(__1);
				if (__state != null && !SaveManager.IsDecoding)
				{
					if (into != null) Bought.Add(into, __state.paid);
					if (__state.from != null) Bought.Add(__state.from, -__state.paid);
				}
				// Emptied into a drawer, or out of one onto a stack elsewhere (one waiting in a
				// blender): either way the game leaves the empty item lying about.
				if (__0 == null || __0.unitCount > 0 || (into == null && (__state == null || __state.from == null))) return;
				Drawer.Spent(__0);
			}
			catch (Exception e) { Mod.Fail("spent", e); }
		}
	}

	// GameItem.GetCurrentValue. The stored item is worth all of its units; the built-in
	// hoppers are worth nothing.
	internal static class ValuePatch
	{
		// Set while the game asks for an item's price and then uses up that item: of a drawer's stack
		// it uses up one unit, so the price is for one (ExchangeAcceptPatch, RepoPatch).
		internal static bool one;

		// Worked out for one item and then multiplied: a mod that stacks the item itself
		// (可叠钥匙卡, Item Stacking) multiplies by the count too, and the drawer was worth its square.
		// __state: for Units.All; zero is no stored item.
		static void Prefix(GameItem __instance, out int __state)
		{
			__state = 0;
			try { if (Drawer.Holding(__instance) != null) __state = Units.One(__instance); }
			catch (Exception e) { Mod.Fail("value", e); }
		}

		// A finalizer: the count has to come back whatever happens.
		// __1: withChild. The sum over a container's contents asks without, and is for all of them.
		static void Finalizer(GameItem __instance, int __state, bool __1, ref long __result)
		{
			if (__state == 0) return;
			Units.All(__instance, __state);
			try
			{
				if (HopperHelper.IsHopper(__instance)) __result = 0L;
				else if (!one || !__1) __result *= __instance.unitCount;
			}
			catch (Exception e) { Mod.Fail("value", e); }
		}
	}

	// GameItem.GetNegociatedValue. Asked for a stored item, it is for one of them: an inspection
	// lists a stack once per unit (InspectedPatch) and adds these up. The mods above multiply here too.
	internal static class NegotiatedPatch
	{
		static void Prefix(GameItem __instance, out int __state)
		{
			__state = 0;
			try { if (Drawer.Inert(__instance)) __state = Units.One(__instance); }
			catch (Exception e) { Mod.Fail("negotiated", e); }
		}

		static void Finalizer(GameItem __instance, int __state)
		{
			Units.All(__instance, __state);
		}
	}

	// GameItemElement.Destroy. Whatever destroys the stored item uses up one of them, not the
	// whole stack.
	internal static class DestroyPatch
	{
		static bool Prefix(GameItemElement __instance)
		{
			try { return Handed.Whole(__instance) || !Drawer.TakeOne(__instance); }
			catch (Exception e) { Mod.Fail("destroy", e); return true; }
		}
	}

	// GameItem.MayActivateSlotItem, MayToggleSlotItem, MayConfigureSlotItem, MaySelectSlotItem.
	// A click on the stack would act on all of it at once: the stored item answers no.
	internal static class HandsOffPatch
	{
		static void Postfix(GameItem __instance, ref bool __result)
		{
			try { if (__result && !Gestures.Loose && Drawer.Inert(__instance)) __result = false; }
			catch (Exception e) { Mod.Fail("hands off", e); }
		}
	}

	// The stored item stands for all of its units, so nothing may change one of them where it
	// lies: whatever a click, Open or Unload did to it, it would do to the whole stack (a pack
	// of another mod that opens to its contents: one pill taken out was taken out of every
	// pack). To change one, take it out of the drawer first. These run first and skip the
	// game's code, which also keeps another mod's prefix on the same method from running.

	// ItemMouseDoubleClickHandler.ClickAction: for a stored item a click only examines it.
	internal static class ClickPatch
	{
		[HarmonyPriority(Priority.First)]
		static bool Prefix(ItemMouseDoubleClickHandler __instance, GameItem __0, UnityEngine.Vector2 __1, bool __2)
		{
			try
			{
				if (!Drawer.Inert(__0)) return true;
				if (__2) __instance.OpenExamineAction(__0, __1);
				return false;
			}
			catch (Exception e) { Mod.Fail("click", e); return true; }
		}
	}

	// ItemMouseDoubleClickHandler.OpenContentAction: the menu's Open.
	internal static class ClosedPatch
	{
		[HarmonyPriority(Priority.First)]
		static bool Prefix(GameItem __0)
		{
			try { return !Drawer.Inert(__0); }
			catch (Exception e) { Mod.Fail("open", e); return true; }
		}
	}

	// GameItem.TryUnloadAll: the menu's Unload.
	internal static class UnloadPatch
	{
		[HarmonyPriority(Priority.First)]
		static bool Prefix(GameItem __instance, ref GameItem __result)
		{
			try
			{
				if (!Drawer.Inert(__instance)) return true;
				__result = __instance;
				return false;
			}
			catch (Exception e) { Mod.Fail("unload", e); return true; }
		}
	}

	// ItemContextHandler.UpdateConditions: the menu of a stored item offers neither. Last, after
	// a mod that offers them for its own items.
	internal static class MenuPatch
	{
		[HarmonyPriority(Priority.Last)]
		static void Postfix(GameItem ___currentItem, ref bool ___canOpen, ref bool ___canUnload)
		{
			try { if (Drawer.Inert(___currentItem)) ___canOpen = ___canUnload = false; }
			catch (Exception e) { Mod.Fail("menu", e); }
		}
	}

	// GameItem.MaySelectSlotItem and CanSelectSlotItem: the menu's Use and Equip. A drawer
	// answers for its item; used on something, it uses one of them (Gestures.Applies).
	internal static class UsePatch
	{
		static void Postfix(GameItem __instance, ref bool __result)
		{
			try { if (!__result && !Gestures.Loose && Drawer.IsDrawer(__instance)) __result = Gestures.Usable(__instance, false); }
			catch (Exception e) { Mod.Fail("use", e); }
		}
	}

	// ItemSelectHandler.OnEventUpdate writes "use X on Y" by the mouse for the item in use. A
	// drawer in use uses one item at a time, so meanwhile its name is its item's, without the count.
	internal static class InHandPatch
	{
		public static GameItem drawer;

		static void Prefix(GameItem ___currentItem)
		{
			drawer = Drawer.IsDrawer(___currentItem) ? ___currentItem : null;
		}

		static void Finalizer()
		{
			drawer = null;
		}
	}

	// GameItem.GetDisplayName(preferCustomName).
	internal static class InHandNamePatch
	{
		static void Postfix(GameItem __instance, bool __0, ref string __result)
		{
			try
			{
				if (InHandPatch.drawer == null || __instance != InHandPatch.drawer) return;
				GameItem stored = Drawer.StoredIn(__instance);
				if (stored != null) __result = stored.GetDisplayName(__0);
			}
			catch (Exception e) { Mod.Fail("in hand name", e); }
		}
	}

	internal static class CanUsePatch
	{
		static void Postfix(GameItem __instance, ref bool __result)
		{
			try { if (!__result && !Gestures.Loose && Drawer.IsDrawer(__instance)) __result = Gestures.Usable(__instance, true); }
			catch (Exception e) { Mod.Fail("can use", e); }
		}
	}

	// ItemPinHelper.MayPin(item). A pin is a tag on the item: a pinned stack would no longer
	// be the same as what arrives.
	internal static class NoPinPatch
	{
		static void Postfix(GameItem __0, ref bool __result)
		{
			try { if (__result && Drawer.Inert(__0)) __result = false; }
			catch (Exception e) { Mod.Fail("pin", e); }
		}
	}
}
