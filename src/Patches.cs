using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;

namespace ItemDrawer
{
	// Every place the mod changes the game, in one list, put on one by one.
	//
	// None of them is declared with [HarmonyPatch]: the game applies those all at once before
	// the mod starts, and if a single one no longer fits (a method renamed by an update) it
	// drops the whole mod. Then the drawer item would not exist, saved drawers would load as
	// empty shells, and the next save would lose what was in them. Put on by hand, a patch
	// that does not fit costs only itself:
	//
	//   - a "soft" one costs one convenience and a line in the log;
	//   - a "core" one, which stacking is not safe without, freezes the drawers: they load
	//     with what they hold, show it, and take or give nothing until the mod is updated.
	//
	// The patch methods take the game's arguments by position (__0, __1, ...), not by name,
	// so that a renamed parameter changes nothing. Every body is guarded: a fault in one is
	// logged once and the game's own answer stands.
	internal static class Patches
	{
		const string ID = "item_drawer.patches";

		public sealed class Result
		{
			public string key, what, error;
			public bool core;
		}

		sealed class Entry
		{
			public string key, what;
			public bool core;
			public Action<Harmony> apply;
		}

		static readonly List<Entry> entries = Build();
		static readonly HashSet<string> applied = new HashSet<string>();
		static Harmony harmony;

		// Whether the patch with this key is in place.
		public static bool Has(string key)
		{
			return applied.Contains(key);
		}

		static List<Entry> Build()
		{
			List<Entry> list = new List<Entry>();
			Action<bool, string, string, Action<Harmony>> add = (core, key, what, apply) => list.Add(new Entry { core = core, key = key, what = what, apply = apply });

			// Stacking itself.
			add(true, "stack", "stacking onto a drawer's item", h => h.Patch(Need(AccessTools.Method(typeof(GameItem), nameof(GameItem.MayStack)), "GameItem.MayStack"),
				null, Use(typeof(StackPatch), "Postfix")));
			add(true, "split", "taking items off a stack", h => h.Patch(Need(AccessTools.Method(typeof(GameItem), nameof(GameItem.GetSplitItem)), "GameItem.GetSplitItem"),
				null, Use(typeof(SplitPatch), "Postfix")));
			add(true, "spent", "clearing away what was stacked", h => h.Patch(Need(AccessTools.Method(typeof(SlotMarker), nameof(SlotMarker.StackItemUnchecked)), "SlotMarker.StackItemUnchecked"),
				Use(typeof(SpentPatch), "Prefix"), Use(typeof(SpentPatch), "Postfix")));
			add(true, "value", "the price of a drawer", h => h.Patch(Need(AccessTools.Method(typeof(GameItem), nameof(GameItem.GetCurrentValue)), "GameItem.GetCurrentValue"),
				null, Use(typeof(ValuePatch), "Postfix")));
			add(true, "destroy", "using up one item of a stack", h => h.Patch(Need(AccessTools.Method(typeof(GameItemElement), nameof(GameItemElement.Destroy)), "GameItemElement.Destroy"),
				Use(typeof(DestroyPatch), "Prefix")));
			// Keeping clicks off the stack.
			add(true, "activate", "keeping clicks off a stack", h => h.Patch(Need(AccessTools.Method(typeof(GameItem), nameof(GameItem.MayActivateSlotItem)), "GameItem.MayActivateSlotItem"),
				null, Use(typeof(HandsOffPatch), "Postfix")));
			add(true, "toggle", "keeping clicks off a stack", h => h.Patch(Need(AccessTools.Method(typeof(GameItem), nameof(GameItem.MayToggleSlotItem)), "GameItem.MayToggleSlotItem"),
				null, Use(typeof(HandsOffPatch), "Postfix")));
			add(true, "configure", "keeping clicks off a stack", h => h.Patch(Need(AccessTools.Method(typeof(GameItem), nameof(GameItem.MayConfigureSlotItem)), "GameItem.MayConfigureSlotItem"),
				null, Use(typeof(HandsOffPatch), "Postfix")));
			add(true, "select", "keeping clicks off a stack", h => h.Patch(Need(AccessTools.Method(typeof(GameItem), nameof(GameItem.MaySelectSlotItem)), "GameItem.MaySelectSlotItem"),
				null, Use(typeof(HandsOffPatch), "Postfix")));
			// One item dropped on another.
			add(true, "may target", "dropping one item on another", h => h.Patch(Need(AccessTools.Method(typeof(GameItem), nameof(GameItem.MayTarget)), "GameItem.MayTarget"),
				null, Use(typeof(MayTargetPatch), "Postfix")));
			add(true, "can target", "dropping one item on another", h => h.Patch(Need(AccessTools.Method(typeof(GameItem), nameof(GameItem.CanTarget)), "GameItem.CanTarget"),
				null, Use(typeof(CanTargetPatch), "Postfix")));
			add(true, "target", "dropping one item on another", h => h.Patch(Need(AccessTools.Method(typeof(GameItem), nameof(GameItem.Target), new Type[] { typeof(GameItem) }), "GameItem.Target"),
				Use(typeof(TargetPatch), "Prefix")));

			// Everything else.
			add(false, "accept all", "sending on from a drawer and unloading more than forty", h => h.Patch(Need(AccessTools.Method(typeof(GraphUtils), nameof(GraphUtils.TryAcceptAll), new Type[] { typeof(GraphNodeStorage), typeof(GameItem), typeof(int) }), "GraphUtils.TryAcceptAll"),
				Use(typeof(AcceptAllPatch), "Prefix"), Use(typeof(AcceptAllPatch), "Postfix")));
			add(false, "arrive", "adding to and making drawers automatically", h => h.Patch(Need(AccessTools.Method(typeof(GameGridInventory), nameof(GameGridInventory.UncheckedAccept)), "GameGridInventory.UncheckedAccept"),
				null, Use(typeof(ArrivedPatch), "Postfix")));
			add(false, "buying", "customers buying drawers", h => h.Patch(Need(AccessTools.Method(typeof(StoreClient), nameof(StoreClient.IsClientBuyingThisItem), new Type[] { typeof(GameItem), typeof(bool) }), "StoreClient.IsClientBuyingThisItem"),
				null, Use(typeof(BuyingPatch), "Postfix")));
			add(false, "refusing", "customers refusing drawers", h => h.Patch(Need(AccessTools.Method(typeof(StoreClient), nameof(StoreClient.IsClientRefusingItem)), "StoreClient.IsClientRefusingItem"),
				null, Use(typeof(RefusingPatch), "Postfix")));
			add(false, "contraband", "contraband in a displayed drawer", h => h.Patch(Need(AccessTools.Method(typeof(ShowcaseHelper), nameof(ShowcaseHelper.IsShowCaseContainSeriousContraband)), "ShowcaseHelper.IsShowCaseContainSeriousContraband"),
				null, Use(typeof(ContrabandPatch), "Postfix")));
			add(false, "stolen", "stolen goods in a displayed drawer", h => h.Patch(Need(AccessTools.Method(typeof(ShowcaseHelper), nameof(ShowcaseHelper.IsShowCaseContainSeriousStolen)), "ShowcaseHelper.IsShowCaseContainSeriousStolen"),
				null, Use(typeof(StolenPatch), "Postfix")));
			add(false, "pin", "keeping pins off a stack", h => h.Patch(Need(AccessTools.Method(typeof(ItemPinHelper), nameof(ItemPinHelper.MayPin)), "ItemPinHelper.MayPin"),
				null, Use(typeof(NoPinPatch), "Postfix")));
			add(false, "barter", "a drawer's barter value", h => h.Patch(Need(AccessTools.Method(typeof(GameItem), nameof(GameItem.GetValue)), "GameItem.GetValue"),
				null, Use(typeof(BarterValuePatch), "Postfix")));
			add(false, "link", "noticing new hopper links", h => h.Patch(Need(AccessTools.Method(typeof(HopperHelper), nameof(HopperHelper.Link)), "HopperHelper.Link"),
				Use(typeof(LinkPatch), "Prefix"), Use(typeof(LinkPatch), "Postfix")));
			add(false, "unlink", "noticing removed hopper links", h => h.Patch(Need(AccessTools.Method(typeof(HopperHelper), nameof(HopperHelper.Unlink)), "HopperHelper.Unlink"),
				Use(typeof(UnlinkPatch), "Prefix"), Use(typeof(UnlinkPatch), "Postfix")));
			add(false, "drop", "splitting and unpacking by drag", h => h.Patch(Need(AccessTools.Method(typeof(ItemMouseDragHandler), "EndDrag"), "ItemMouseDragHandler.EndDrag"),
				Use(typeof(DropPatch), "Prefix"), Use(typeof(DropPatch), "Postfix")));
			add(false, "pick", "Alt and Shift on a drawer", h => h.Patch(Need(AccessTools.Method(typeof(ItemMouseDragHandler), "StartDrag"), "ItemMouseDragHandler.StartDrag"),
				null, Use(typeof(PickPatch), "Postfix")));
			add(false, "counts", "the counts while part of a drawer is dragged", h => h.Patch(Need(AccessTools.Method(typeof(GameItemElement), nameof(GameItemElement.UpdateFakeReal)), "GameItemElement.UpdateFakeReal"),
				null, Use(typeof(PartialCountPatch), "Postfix")));
			add(false, "tooltip", "the stored item's tooltip", h => h.Patch(Need(AccessTools.Method(typeof(GameItemElement), "GetTooltipBasic"), "GameItemElement.GetTooltipBasic"),
				Use(typeof(TooltipPatch), "Prefix"), null, null, Use(typeof(TooltipPatch), "Finalizer")));
			add(false, "backdrop", "the drawer's backdrop", h => h.Patch(Need(AccessTools.Method(typeof(GameItemElement), "ValidateSelectLocked"), "GameItemElement.ValidateSelectLocked"),
				null, Use(typeof(BackdropPatch), "Postfix")));
			add(false, "why", "the reason for a refused drop", h => h.Patch(Need(AccessTools.Method(typeof(MachineDnaManipulator), nameof(MachineDnaManipulator.GetIncompatibleDragTarget)), "MachineDnaManipulator.GetIncompatibleDragTarget"),
				null, Use(typeof(WhyPatch), "Postfix")));

			add(false, "exchange", "offering a drawer's items in the black market", h => h.Patch(Need(AccessTools.Method(typeof(ExchangeBarter), nameof(ExchangeBarter.GetRequiredItems)), "ExchangeBarter.GetRequiredItems"),
				Use(typeof(ExchangePatch), "Prefix")));

			// TEMPORARY, for one report (a customer paid and the drawer stayed on the counter).
			add(false, "sale log", "the sale log", h => h.Patch(Need(AccessTools.Method(typeof(NegociationUIManager), nameof(NegociationUIManager.SellMultiple)), "NegociationUIManager.SellMultiple"),
				Use(typeof(SaleLog), "Before"), Use(typeof(SaleLog), "After")));
			add(false, "sale log 2", "the sale log", h => h.Patch(Need(AccessTools.Method(typeof(PlayerStore), nameof(PlayerStore.RemoveNotOwnedItemFromTable)), "PlayerStore.RemoveNotOwnedItemFromTable"),
				Use(typeof(SaleLog), "Leaving")));
			return list;
		}

		static MethodBase Need(MethodBase method, string name)
		{
			if (method == null) throw new MissingMethodException("the game has no " + name);
			return method;
		}

		static HarmonyMethod Use(Type type, string name)
		{
			HarmonyMethod method = new HarmonyMethod(type, name);
			if (method.method == null) throw new MissingMethodException(type.Name + " has no " + name);
			return method;
		}

		// Puts every patch on and says how each went. Also what the offline check runs
		// (tools/Check.cs), against the game's assembly without the game.
		public static List<Result> Apply(Harmony with)
		{
			List<Result> results = new List<Result>();
			applied.Clear();
			foreach (Entry entry in entries)
			{
				Result result = new Result { key = entry.key, what = entry.what, core = entry.core };
				try
				{
					entry.apply(with);
					applied.Add(entry.key);
				}
				catch (Exception e)
				{
					result.error = e.GetBaseException().Message;
				}
				results.Add(result);
			}
			return results;
		}

		// True if stacking is safe: every core patch is in place.
		public static bool On()
		{
			if (harmony != null) return true;
			harmony = new Harmony(ID);
			bool safe = true;
			foreach (Result result in Apply(harmony))
			{
				if (result.error == null) continue;
				if (result.core)
				{
					safe = false;
					Mod.log.Error("This game version does not fit the mod: " + result.what + " (" + result.error + ").");
				}
				else Mod.log.Warning("Not available in this game version: " + result.what + " (" + result.error + ").");
			}
			if (!safe)
			{
				Mod.log.Error("Drawers are frozen: they keep what they hold and take or give nothing. Update the mod.");
				Off();
			}
			return safe;
		}

		public static void Off()
		{
			try
			{
				if (harmony != null) harmony.UnpatchAll(ID);
			}
			catch (Exception e)
			{
				Mod.log.Error("unpatch: " + e);
			}
			harmony = null;
			applied.Clear();
		}
	}

	// ------------------------------------------------------------------------------
	// Stacking
	// ------------------------------------------------------------------------------

	// GameItem.MayStack(otherItem). An item fits on the stack in a drawer when it is identical to it.
	internal static class StackPatch
	{
		static void Postfix(GameItem __instance, GameItem __0, ref bool __result)
		{
			try
			{
				GameItem otherItem = __0;
				if (__result || otherItem == null || __instance == otherItem) return;
				if (__instance.identifier != otherItem.identifier) return;
				GameItem stored = Drawer.Holding(__instance) != null ? __instance : (Drawer.Holding(otherItem) != null ? otherItem : null);
				if (stored == null) return;
				GameItem other = stored == __instance ? otherItem : __instance;
				if (Drawer.Holding(other) == null && !Identity.Storable(other)) return;
				__result = Identity.Same(stored, other);
			}
			catch (Exception e) { Mod.Fail("stack", e); }
		}
	}

	// GameItem.GetSplitItem(requestedAmount). What comes off the stack is a copy of the stored
	// item, not a fresh one built from its id.
	internal static class SplitPatch
	{
		static void Postfix(GameItem __instance, GameItem __result, int __0)
		{
			try
			{
				if (__result == null || __result == __instance) return;
				Box box = Drawer.Holding(__instance);
				if (box == null)
				{
					// A stack that left a drawer whole (a blender takes many units as one item) and
					// is split where it now lies. Not the game's own stacks, in the barter screen,
					// which are items not bought yet; and not an item that has a stacking rule of
					// its own (another mod's stackable items): whoever stacks those splits them.
					if (__instance.mayStackItemFunc == null && GeneralHelper.IsItemOwned(__instance) && !__instance.IsTag(GameCharacterItem.TAG_NOT_PURCHASED)) Identity.Copy(__instance, __result);
					return;
				}
				Identity.Copy(__instance, __result);
				Bought.Add(box, -(long)Bought.Of(__instance) * __0);
				Auto.Released(__result);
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
		}

		static void Prefix(GameItem __0, int __2, out Move __state)
		{
			__state = null;
			try
			{
				if (__0 == null) return;
				Box from = Drawer.Holding(__0);
				__state = new Move { from = from, paid = (long)Bought.Of(__0) * (__2 == -1 ? __0.unitCount : __2) };
			}
			catch (Exception e) { Mod.Fail("spent", e); }
		}

		static void Postfix(GameItem __0, GameItem __1, Move __state)
		{
			try
			{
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

	// GameItem.GetCurrentValue. The stored item is worth all of its units, so the drawer is
	// worth its contents. The built-in hoppers are part of the drawer, not something it is
	// worth more for.
	internal static class ValuePatch
	{
		static void Postfix(GameItem __instance, ref long __result)
		{
			try
			{
				if (Drawer.Holding(__instance) == null) return;
				if (HopperHelper.IsHopper(__instance)) __result = 0L;
				else __result *= __instance.unitCount;
			}
			catch (Exception e) { Mod.Fail("value", e); }
		}
	}

	// GameItemElement.Destroy. Whatever destroys the stored item uses up one of them, not the
	// whole stack.
	internal static class DestroyPatch
	{
		static bool Prefix(GameItemElement __instance)
		{
			try { return !Drawer.TakeOne(__instance); }
			catch (Exception e) { Mod.Fail("destroy", e); return true; }
		}
	}

	// GameItem.MayActivateSlotItem, MayToggleSlotItem, MayConfigureSlotItem, MaySelectSlotItem.
	// What lies in a drawer is a stack. Anything done to it by a click (switching a lamp on,
	// opening a crate that then destroys itself, equipping) would be done to all of it at once,
	// or to something the game takes for one item. So the stored item answers no to all of
	// that; take one out to use it.
	internal static class HandsOffPatch
	{
		static void Postfix(GameItem __instance, ref bool __result)
		{
			try { if (__result && Drawer.Inert(__instance)) __result = false; }
			catch (Exception e) { Mod.Fail("hands off", e); }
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

	// ------------------------------------------------------------------------------
	// One item dropped on another (see Gestures)
	// ------------------------------------------------------------------------------

	// GameItem.MayTarget(targetItem).
	internal static class MayTargetPatch
	{
		static void Postfix(GameItem __instance, GameItem __0, ref bool __result)
		{
			try
			{
				if (Drawer.Inert(__instance) || Drawer.Inert(__0))
				{
					Gestures.Ask(null, null, false);
					__result = false;
					return;
				}
				bool yes = !__result && Gestures.Wants(__instance, __0);
				Gestures.Ask(__instance, __0, yes);
				if (yes) __result = true;
			}
			catch (Exception e) { Mod.Fail("may target", e); }
		}
	}

	// GameItem.CanTarget(targetItem).
	internal static class CanTargetPatch
	{
		static void Postfix(GameItem __instance, GameItem __0, ref bool __result)
		{
			try
			{
				if (Drawer.Inert(__instance) || Drawer.Inert(__0)) __result = false;
				else if (!__result && Gestures.Asked(__instance, __0)) __result = true;
			}
			catch (Exception e) { Mod.Fail("can target", e); }
		}
	}

	// GameItem.Target(targetItem).
	internal static class TargetPatch
	{
		static bool Prefix(GameItem __instance, GameItem __0)
		{
			try
			{
				if (!Gestures.Asked(__instance, __0)) return true;
				Gestures.Use(__instance, __0);
				return false;
			}
			catch (Exception e) { Mod.Fail("target", e); return false; }
		}
	}

	// MachineDnaManipulator.GetIncompatibleDragTarget(dragged, hoveredItem, hoveredInventory, out reason).
	// While something is dragged over a target that takes it neither as contents nor as a tool,
	// the game asks this for a reason to show in red by the mouse (it has one case of its own,
	// seeds over the DNA machine). Here: the same kind of item that will not go into the drawer
	// or pair up, and what tells the two apart.
	internal static class WhyPatch
	{
		static void Postfix(GameItem __0, GameItem __1, ref string __3, ref GameItem __result)
		{
			try
			{
				if (__result != null || __1 == null) return;
				string why = Identity.WhyNot(__0, __1);
				if (why == null) return;
				__result = __1;
				__3 = why;
			}
			catch (Exception e) { Mod.Fail("why", e); }
		}
	}

	// ------------------------------------------------------------------------------
	// Part of a stack on the mouse (see Gestures)
	// ------------------------------------------------------------------------------

	// ItemMouseDragHandler.EndDrag(cancelled). Setting the dragged amount to nothing leaves the
	// game's own drop with nothing to place.
	internal static class DropPatch
	{
		// __state: the drawer whose window the dragged item was taken from.
		static void Prefix(bool __0, GameItemElement ___currentItem, ref GameItem ___lastItem, ref GameInventory ___lastInventory, ref int ___currentRemove, out Box __state)
		{
			__state = null;
			try
			{
				bool cancelled = __0;
				__state = Drawer.Inert(___currentItem) ? Drawer.Holding(___currentItem) : null;
				// An Alt or Shift drag of a drawer: part of its contents goes, the drawer does not.
				if (Gestures.partialOf != null)
				{
					bool mine = Gestures.partialOf == ___currentItem;
					try
					{
						if (mine) Gestures.Dropped(___currentItem, ___lastItem, ___lastInventory, cancelled);
					}
					finally
					{
						Gestures.partialOf = null;
					}
					if (mine)
					{
						___currentRemove = 0;
						___lastItem = null;
						___lastInventory = null;
						return;
					}
				}
				if (cancelled || ___lastItem != null || ___lastInventory == null) return;
				if (!GeneralHelper.MayPlayerInsertInto(___lastInventory)) return;
				// A drawer dropped on a grid that takes its contents but not the drawer.
				if (Drawer.IsDrawer(___currentItem))
				{
					if (Gestures.Feed(___currentItem, ___lastInventory)) ___currentRemove = 0;
					return;
				}
				if (___currentRemove < 2) return;
				if (Gestures.Drop(___currentItem, ___currentRemove, ___lastInventory)) ___currentRemove = 0;
			}
			catch (Exception e) { Mod.Fail("drop", e); }
		}

		// After a drop the game brings the window that was dropped on to the front. A drawer's
		// small window usually lies over the storage window its drawer is in, so a drop from
		// it into that storage buried it: it looked closed, and came back when the next window
		// was opened. Put it back on top.
		static void Postfix(Box __state)
		{
			try
			{
				if (__state == null || __state.window == null || Drawer.Gone(__state.drawer)) return;
				if (__state.window.IsVisible()) __state.window.ToFront();
			}
			catch (Exception e) { Mod.Fail("front", e); }
		}
	}

	// ItemMouseDragHandler.StartDrag.
	internal static class PickPatch
	{
		static void Postfix(GameItemElement ___currentItem, bool ___isDragging)
		{
			try
			{
				if (___isDragging) Gestures.Picked(___currentItem);
				else Gestures.partialOf = null;
			}
			catch (Exception e) { Mod.Fail("pick", e); }
		}
	}

	// GameItemElement.UpdateFakeReal. The two counts while part of a drawer is on the mouse.
	internal static class PartialCountPatch
	{
		static void Postfix(GameItemElement __instance, TreeNodeRender ___stackCountText, TreeNodeRender ___stackCountTextBackground, TreeNodeRender ___fakeStackCountText, TreeNodeRender ___fakeStackCountTextBackground)
		{
			try
			{
				if (Gestures.partialOf != __instance || Gestures.partialCount < 1) return;
				Box box = Drawer.Of(__instance);
				if (box == null) return;
				__instance.ToggleBackground(true);
				string stays = Math.Max(0, box.count - Gestures.partialCount).ToString(), goes = Gestures.partialCount.ToString();
				Set(___stackCountText, stays);
				Set(___stackCountTextBackground, stays);
				Set(___fakeStackCountText, goes);
				Set(___fakeStackCountTextBackground, goes);
			}
			catch (Exception e) { Mod.Fail("counts", e); }
		}

		static void Set(TreeNodeRender node, string text)
		{
			if (node == null || node.text == null) return;
			node.text.text = text;
			node.text.enabled = true;
		}
	}

	// ------------------------------------------------------------------------------
	// Looks
	// ------------------------------------------------------------------------------

	// GameItemElement.GetTooltipBasic. For anything with more than one unit the game's tooltip
	// swaps its price line for "unit / total barter value", and tooltip mods multiply values by
	// the count on their own, on top of this mod's doing so. So while its tooltip is being
	// built the stack counts as a single item: every line, the game's and other mods', is about
	// one of it. The drawer adds how many there are and what they are worth together.
	internal static class TooltipPatch
	{
		static void Prefix(GameItemElement __instance, out int __state)
		{
			__state = 0;
			try
			{
				if (__instance.unitCount < 2 || !Drawer.Inert(__instance)) return;
				__state = __instance.unitCount;
				__instance.unitCount = 1;
			}
			catch (Exception e) { Mod.Fail("tooltip count", e); }
		}

		static void Finalizer(GameItemElement __instance, int __state)
		{
			if (__state > 0) __instance.unitCount = __state;
		}
	}

	// GameItemElement.ValidateSelectLocked. Every redraw of an item ends here; the game's pin
	// mask is refreshed in the same place.
	internal static class BackdropPatch
	{
		static void Postfix(GameItemElement __instance)
		{
			try { if (__instance.identifier == Drawer.ITEM) Backdrop.Draw(__instance); }
			catch (Exception e) { Mod.Fail("backdrop", e); }
		}
	}

	// ------------------------------------------------------------------------------
	// Selling and showing
	// ------------------------------------------------------------------------------

	// StoreClient.IsClientBuyingThisItem(gameItem, ignoreContents). A customer takes a drawer
	// exactly when they would take what is in it. Left to the game, a drawer is a container
	// without any of the types customers look for.
	internal static class BuyingPatch
	{
		static void Postfix(StoreClient __instance, GameItem __0, bool __1, ref bool __result)
		{
			try
			{
				Box box = Drawer.Of(__0);
				if (box == null) return;
				GameItem stored = Drawer.Stored(box);
				__result = stored != null && __instance.IsClientBuyingThisItem(stored, __1);
			}
			catch (Exception e) { Mod.Fail("buying", e); }
		}
	}

	// StoreClient.IsClientRefusingItem(gameItem, ignoreContents).
	internal static class RefusingPatch
	{
		static void Postfix(StoreClient __instance, GameItem __0, bool __1, ref bool __result)
		{
			try
			{
				Box box = Drawer.Of(__0);
				if (box == null) return;
				GameItem stored = Drawer.Stored(box);
				__result = stored == null || __instance.IsClientRefusingItem(stored, __1);
			}
			catch (Exception e) { Mod.Fail("refusing", e); }
		}
	}

	// ShowcaseHelper.IsShowCaseContainSeriousContraband. The game's own check, for what lies
	// in a displayed drawer.
	internal static class ContrabandPatch
	{
		static void Postfix(ref bool __result)
		{
			try
			{
				if (__result) return;
				foreach (GameItem stored in Showcase.Stored())
				{
					if (stored.IsTag("CONTRABAND_ITEM_TAG")) { __result = true; return; }
				}
			}
			catch (Exception e) { Mod.Fail("contraband", e); }
		}
	}

	// ShowcaseHelper.IsShowCaseContainSeriousStolen. As the game does for each displayed item:
	// a roll against the item's chance of being recognised, and full heat if it is.
	internal static class StolenPatch
	{
		static void Postfix(ref bool __result)
		{
			try
			{
				if (__result) return;
				foreach (GameItem stored in Showcase.Stored())
				{
					if (stored.IsTag("STOLEN_TAG") && RNG.Roll(StolenHelper.GetFoundChance(stored)))
					{
						StolenHelper.SetHeat(stored, 100);
						__result = true;
						return;
					}
				}
			}
			catch (Exception e) { Mod.Fail("stolen", e); }
		}
	}

	// GameItem.GetValue. The barter screen adds up this value for everything inside what is
	// offered: a drawer's built-in hoppers are no part of what it is worth.
	internal static class BarterValuePatch
	{
		static void Postfix(GameItem __instance, ref long __result)
		{
			try { if (__result != 0L && HopperHelper.IsHopper(__instance) && Drawer.Holding(__instance) != null) __result = 0L; }
			catch (Exception e) { Mod.Fail("barter", e); }
		}
	}

	// ExchangeBarter.GetRequiredItems. A black market trade asks for a number of items and
	// looks through what was handed over for one item per item asked. A stack in a drawer is
	// one item to it, however many it holds. With a drawer handed over, the same search is
	// done here with a stack standing for as many items as it has units: it is listed once
	// for each one used, and the game, which then destroys every listed item, uses up one
	// unit each time (see DestroyPatch). Without a drawer the game's own search runs.
	internal static class ExchangePatch
	{
		static bool Prefix(ExchangeBarter __instance, ref List<GameItem> __result)
		{
			try
			{
				EmporiumEntry store = EmporiumEntry.Instance;
				if (store == null || store.trashcan == null || __instance.conditions == null) return true;
				List<GameItem> offered = GraphUtils.FindAllChildrenType<GameItem>(store.trashcan);
				if (offered == null || !offered.Exists(Drawer.IsDrawer)) return true;
				Dictionary<GameItem, int> used = new Dictionary<GameItem, int>();
				List<GameItem> found = new List<GameItem>();
				foreach (BarterCondition condition in __instance.conditions)
				{
					foreach (GameItem item in offered)
					{
						// A drawer's own hoppers are not on offer.
						if (HopperHelper.IsHopper(item) && Drawer.Holding(item) != null) continue;
						int taken;
						used.TryGetValue(item, out taken);
						if (taken >= (Drawer.Inert(item) ? item.unitCount : 1) || !condition.IsItemValid(item)) continue;
						found.Add(item);
						used[item] = taken + 1;
						break;
					}
				}
				__result = found;
				return false;
			}
			catch (Exception e) { Mod.Fail("exchange", e); return true; }
		}
	}

	// ------------------------------------------------------------------------------
	// Moving items
	// ------------------------------------------------------------------------------

	// GameGridInventory.UncheckedAccept(item). Every item set down in a grid, for the two
	// automatic settings.
	internal static class ArrivedPatch
	{
		static void Postfix(GameGridInventory __instance, GameItem __0, bool __result)
		{
			try { if (__result && !SaveManager.IsDecoding) Auto.Arrived(__instance, __0); }
			catch (Exception e) { Mod.Fail("arrived", e); }
		}
	}

	// GraphUtils.TryAcceptAll(currentNode, item, amount).
	internal static class AcceptAllPatch
	{
		const int LIMIT = 40;

		static bool again;
		static int passing;

		// First: a delivery to a drawer's grid (what a hopper or a farm's overflow does; the
		// player's drops address the drawer item instead) is offered to where the drawer sends
		// on to. See Hoppers.Onward.
		static bool Prefix(GraphNodeStorage __0, GameItem __1, ref int __2, ref int __result, out int __state)
		{
			__state = 0;
			try
			{
				GameItem item = __1;
				if (item == null) return true;
				if (Drawer.enabled && passing < 4 && __0 is GameInventory)
				{
					Box box = Drawer.Of((GameInventory)__0);
					GameInventory onward = (box != null && Drawer.Holding(item) != box) ? Hoppers.Onward(box, item) : null;
					if (onward != null)
					{
						int wanted = __2 < 0 ? item.unitCount : __2;
						passing++;
						try
						{
							MachineFeedDispenser.FlushPendingAutoBlend(onward);
							if (wanted > 0 && GraphUtils.CanAccept(onward, item))
							{
								int left = GraphUtils.TryAcceptAll(onward, item, wanted);
								if (left <= 0)
								{
									__result = 0;
									return false;
								}
								__2 = left;
							}
						}
						finally
						{
							passing--;
						}
					}
				}
				__state = __2 < 0 ? item.unitCount : __2;
			}
			catch (Exception e) { Mod.Fail("accept all", e); }
			return true;
		}

		// Then: the game moves a stack into ordinary slots one unit per slot and gives up after
		// forty. For a stack leaving a drawer, carry on until it is out or nothing more fits.
		static void Postfix(GraphNodeStorage __0, GameItem __1, ref int __result, int __state)
		{
			if (again || __result <= 0 || __state - __result < LIMIT) return;
			try
			{
				if (!Drawer.enabled || Drawer.Holding(__1) == null) return;
				again = true;
				for (int round = 0; round < 100000 && __result > 0 && Drawer.Holding(__1) != null; round++)
				{
					int left = GraphUtils.TryAcceptAll(__0, __1, __result);
					if (left >= __result) break;
					__result = left;
				}
			}
			catch (Exception e) { Mod.Fail("forty", e); }
			finally { again = false; }
		}
	}

	// HopperHelper.Link(intake, outlet). The mod keeps what each drawer is linked to (see
	// Hoppers); a link made or removed anywhere makes those answers stale, and a drawer that
	// lost its last link may have no reason to stay.
	internal static class LinkPatch
	{
		// __state: the outlet this intake was linked to before, which may be a drawer's.
		static void Prefix(GameItem __0, out GameItem __state)
		{
			__state = null;
			try { if (__0 != null && HopperHelper.IsIntake(__0)) __state = HopperHelper.FindOutlet(__0); }
			catch (Exception e) { Mod.Fail("link", e); }
		}

		static void Postfix(GameItem __state)
		{
			try
			{
				Hoppers.Changed();
				Hoppers.Recheck(__state);
			}
			catch (Exception e) { Mod.Fail("link", e); }
		}
	}

	// HopperHelper.Unlink(intake).
	internal static class UnlinkPatch
	{
		static void Prefix(GameItem __0, out GameItem __state)
		{
			__state = null;
			try { if (__0 != null && HopperHelper.IsIntake(__0)) __state = HopperHelper.FindOutlet(__0); }
			catch (Exception e) { Mod.Fail("unlink", e); }
		}

		static void Postfix(GameItem __0, GameItem __state)
		{
			try
			{
				Hoppers.Changed();
				Hoppers.Recheck(__0);      // a drawer's own intake
				Hoppers.Recheck(__state);  // a drawer's outlet that this intake was feeding
			}
			catch (Exception e) { Mod.Fail("unlink", e); }
		}
	}

	// ------------------------------------------------------------------------------
	// TEMPORARY: what happens to a drawer in a sale
	// ------------------------------------------------------------------------------
	//
	// For one report: a drawer of five and one loose item were sold together, the customer
	// paid and the drawer stayed on the counter. The game logs nothing about sales, so for
	// every drawer in a sale this writes down what the game was told and what it did.
	internal static class SaleLog
	{
		// NegociationUIManager.SellMultiple(items, ignoreBudget)
		static void Before(List<GameItem> __0, bool __1, out int __state)
		{
			__state = 0;
			try
			{
				PlayerStore store = PlayerStore.Instance;
				__state = store.playerCash;
				foreach (GameItem item in __0)
				{
					if (Drawer.IsDrawer(item)) Mod.log.Log("sale, before: " + Describe(item, __1));
				}
			}
			catch (Exception e) { Mod.Fail("sale log", e); }
		}

		static void After(List<GameItem> __0, bool __1, int __state)
		{
			try
			{
				bool any = false;
				foreach (GameItem item in __0)
				{
					if (!Drawer.IsDrawer(item)) continue;
					any = true;
					Mod.log.Log("sale, after: " + Describe(item, __1));
				}
				if (any) Mod.log.Log("sale: " + __0.Count + " item(s) offered, cash " + __state + " -> " + PlayerStore.Instance.playerCash);
			}
			catch (Exception e) { Mod.Fail("sale log", e); }
		}

		// PlayerStore.RemoveNotOwnedItemFromTable
		static void Leaving()
		{
			try
			{
				EmporiumEntry store = EmporiumEntry.Instance;
				if (store == null) return;
				foreach (GameGridInventory grid in new[] { store.frontInvinvElement, store.backInvinvElement })
				{
					if (grid == null) continue;
					foreach (GameItem item in grid.childItems)
					{
						if (Drawer.IsDrawer(item)) Mod.log.Log("customer leaving, drawer on the counter: " + Describe(item, false) + (GeneralHelper.IsItemOwned(item) ? " (stays)" : " (taken)"));
					}
				}
			}
			catch (Exception e) { Mod.Fail("sale log", e); }
		}

		static string Describe(GameItem drawer, bool ignoreBudget)
		{
			Box box = Drawer.Of(drawer);
			GameItem stored = box != null ? Drawer.Stored(box) : null;
			string text = "'" + drawer.name + "' owned " + GeneralHelper.IsItemOwned(drawer) + ", price " + drawer.GetNegociatedValue()
				+ ", holds " + (stored != null ? stored.identifier + " x" + stored.unitCount + " owned " + GeneralHelper.IsItemOwned(stored) : "nothing");
			PlayerStore store = PlayerStore.Instance;
			StoreClient client = store.currentClientInstance != null ? store.currentClientInstance.GetClientBlueprint() : null;
			if (client == null) return text + ", no customer";
			return text + ", customer buys it " + client.IsClientBuyingThisItem(drawer) + ", can still inspect " + client.CanClientExposeAnyFeatureDeep(drawer)
				+ ", budget " + (client.useClientBudget ? client.GetBudget().ToString() : "none") + ", may be sold " + store.CanSellThisItem(drawer, ignoreBudget);
		}
	}
}
