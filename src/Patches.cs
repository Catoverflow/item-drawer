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

		// One change to one method of the game. error: why it could not be put on, after Apply.
		public sealed class Entry
		{
			public string key, what, error;
			public bool core;
			internal Func<MethodBase> target;   // the game's method; null if this game version has none
			internal Type patch;                // the class below that holds the change
			internal string[] parts;            // which of Prefix, Postfix and Finalizer it has for this method
		}

		static readonly List<Entry> entries = new List<Entry>();
		static readonly HashSet<string> applied = new HashSet<string>();
		static Harmony harmony;

		static void Core(string key, string what, Func<MethodBase> target, Type patch, params string[] parts)
		{
			entries.Add(new Entry { core = true, key = key, what = what, target = target, patch = patch, parts = parts });
		}

		static void Soft(string key, string what, Func<MethodBase> target, Type patch, params string[] parts)
		{
			entries.Add(new Entry { core = false, key = key, what = what, target = target, patch = patch, parts = parts });
		}

		static Patches()
		{
			// Stacking itself.
			Core("stack", "stacking onto a drawer's item", () => AccessTools.Method(typeof(GameItem), nameof(GameItem.MayStack)), typeof(StackPatch), "Postfix");
			Core("split", "taking items off a stack", () => AccessTools.Method(typeof(GameItem), nameof(GameItem.GetSplitItem)), typeof(SplitPatch), "Postfix");
			Core("spent", "clearing away what was stacked", () => AccessTools.Method(typeof(SlotMarker), nameof(SlotMarker.StackItemUnchecked)), typeof(SpentPatch), "Prefix", "Postfix");
			Core("value", "the price of a drawer", () => AccessTools.Method(typeof(GameItem), nameof(GameItem.GetCurrentValue)), typeof(ValuePatch), "Postfix");
			Core("destroy", "using up one item of a stack", () => AccessTools.Method(typeof(GameItemElement), nameof(GameItemElement.Destroy)), typeof(DestroyPatch), "Prefix");
			// Keeping clicks off the stack.
			Core("activate", "keeping clicks off a stack", () => AccessTools.Method(typeof(GameItem), nameof(GameItem.MayActivateSlotItem)), typeof(HandsOffPatch), "Postfix");
			Core("toggle", "keeping clicks off a stack", () => AccessTools.Method(typeof(GameItem), nameof(GameItem.MayToggleSlotItem)), typeof(HandsOffPatch), "Postfix");
			Core("configure", "keeping clicks off a stack", () => AccessTools.Method(typeof(GameItem), nameof(GameItem.MayConfigureSlotItem)), typeof(HandsOffPatch), "Postfix");
			Core("select", "keeping clicks off a stack", () => AccessTools.Method(typeof(GameItem), nameof(GameItem.MaySelectSlotItem)), typeof(HandsOffPatch), "Postfix");
			// One item dropped on another.
			Core("may target", "dropping one item on another", () => AccessTools.Method(typeof(GameItem), nameof(GameItem.MayTarget)), typeof(MayTargetPatch), "Postfix");
			Core("can target", "dropping one item on another", () => AccessTools.Method(typeof(GameItem), nameof(GameItem.CanTarget)), typeof(CanTargetPatch), "Postfix");
			Core("target", "dropping one item on another", () => AccessTools.Method(typeof(GameItem), nameof(GameItem.Target), new Type[] { typeof(GameItem) }), typeof(TargetPatch), "Prefix");

			// Everything else.
			Soft("accept all", "sending on from a drawer and unloading more than forty", () => AccessTools.Method(typeof(GraphUtils), nameof(GraphUtils.TryAcceptAll), new Type[] { typeof(GraphNodeStorage), typeof(GameItem), typeof(int) }), typeof(AcceptAllPatch), "Prefix", "Postfix");
			Soft("arrive", "adding to and making drawers automatically", () => AccessTools.Method(typeof(GameGridInventory), nameof(GameGridInventory.UncheckedAccept)), typeof(ArrivedPatch), "Postfix");
			Soft("buying", "customers buying drawers", () => AccessTools.Method(typeof(StoreClient), nameof(StoreClient.IsClientBuyingThisItem), new Type[] { typeof(GameItem), typeof(bool) }), typeof(BuyingPatch), "Postfix");
			Soft("refusing", "customers refusing drawers", () => AccessTools.Method(typeof(StoreClient), nameof(StoreClient.IsClientRefusingItem)), typeof(RefusingPatch), "Postfix");
			Soft("contraband", "contraband in a displayed drawer", () => AccessTools.Method(typeof(ShowcaseHelper), nameof(ShowcaseHelper.IsShowCaseContainSeriousContraband)), typeof(ContrabandPatch), "Postfix");
			Soft("stolen", "stolen goods in a displayed drawer", () => AccessTools.Method(typeof(ShowcaseHelper), nameof(ShowcaseHelper.IsShowCaseContainSeriousStolen)), typeof(StolenPatch), "Postfix");
			Soft("pin", "keeping pins off a stack", () => AccessTools.Method(typeof(ItemPinHelper), nameof(ItemPinHelper.MayPin)), typeof(NoPinPatch), "Postfix");
			Soft("barter", "a drawer's barter value", () => AccessTools.Method(typeof(GameItem), nameof(GameItem.GetValue)), typeof(BarterValuePatch), "Postfix");
			Soft("link", "noticing new hopper links", () => AccessTools.Method(typeof(HopperHelper), nameof(HopperHelper.Link)), typeof(LinkPatch), "Prefix", "Postfix");
			Soft("unlink", "noticing removed hopper links", () => AccessTools.Method(typeof(HopperHelper), nameof(HopperHelper.Unlink)), typeof(LinkPatch), "Prefix", "Postfix");
			Soft("drop", "splitting and unpacking by drag", () => AccessTools.Method(typeof(ItemMouseDragHandler), "EndDrag"), typeof(DropPatch), "Prefix", "Postfix");
			Soft("pick", "Alt and Shift on a drawer", () => AccessTools.Method(typeof(ItemMouseDragHandler), "StartDrag"), typeof(PickPatch), "Postfix");
			Soft("counts", "the counts while part of a drawer is dragged", () => AccessTools.Method(typeof(GameItemElement), nameof(GameItemElement.UpdateFakeReal)), typeof(PartialCountPatch), "Postfix");
			Soft("tooltip", "the stored item's tooltip", () => AccessTools.Method(typeof(GameItemElement), "GetTooltipBasic"), typeof(TooltipPatch), "Prefix", "Finalizer");
			Soft("picture", "pictures that other mods give the stored item", () => AccessTools.Method(typeof(GameItemElement), "ResolveItemSprite"), typeof(PicturePatch), "Postfix");
			Soft("backdrop", "the drawer's backdrop", () => AccessTools.Method(typeof(GameItemElement), "ValidateSelectLocked"), typeof(BackdropPatch), "Postfix");
			Soft("why", "the reason for a refused drop", () => AccessTools.Method(typeof(MachineDnaManipulator), nameof(MachineDnaManipulator.GetIncompatibleDragTarget)), typeof(WhyPatch), "Postfix");
			Soft("exchange", "offering a drawer's items in the black market", () => AccessTools.Method(typeof(ExchangeBarter), nameof(ExchangeBarter.GetRequiredItems)), typeof(ExchangePatch), "Prefix");
			Soft("sold", "what selling a drawer's items counts for", () => AccessTools.Method(typeof(PlayerStore), nameof(PlayerStore.PerformOnSoldCheck)), typeof(SoldPatch), "Postfix");
			Soft("inspected", "an inspection finding all of a drawer's items", () => AccessTools.Method(typeof(ContrabandHelper), nameof(ContrabandHelper.RecursiveInspect)), typeof(InspectedPatch), "Postfix");
			Soft("variety", "a drawer for a customer who buys no item twice", () => AccessTools.Method(typeof(StoreClient), nameof(StoreClient.IsItemInVarietyList)), typeof(VarietyPatch), "Postfix");
			Soft("variety sold", "a drawer sold to a customer who buys no item twice", () => AccessTools.Method(typeof(StoreClient), nameof(StoreClient.TrackItemVariety)), typeof(VarietySoldPatch), "Prefix");
			Soft("handover", "the cartel counting what is in a drawer on the counter", () => HandoverPatch.Target(), typeof(HandoverPatch), "Prefix", "Finalizer");
			Soft("counters", "the cartel counting what is in a drawer on the counter", () => AccessTools.Method(typeof(EmporiumEntry), nameof(EmporiumEntry.GetCountersItems)), typeof(CountersPatch), "Postfix");

			// The settings window in the player's language.
			Soft("settings", "translated settings", () => AccessTools.Method(typeof(ModConfigWindow), nameof(ModConfigWindow.Open)), typeof(SettingsPatch), "Prefix", "Postfix");
			Soft("settings header", "translated settings", () => AccessTools.Method(typeof(CustomUIBuilder), nameof(CustomUIBuilder.AddHeader)), typeof(SettingsHeaderPatch), "Prefix");
			Soft("settings choices", "translated settings", () => AccessTools.Method(typeof(CustomUIBuilder), nameof(CustomUIBuilder.AddDropdown)), typeof(SettingsChoicesPatch), "Prefix");
		}

		// Whether the patch with this key is in place.
		public static bool Has(string key)
		{
			return applied.Contains(key);
		}

		// The named method of the patch class if the entry lists it, as Harmony wants it.
		static HarmonyMethod Part(Entry entry, string name)
		{
			if (Array.IndexOf(entry.parts, name) < 0) return null;
			HarmonyMethod method = new HarmonyMethod(entry.patch, name);
			if (method.method == null) throw new MissingMethodException(entry.patch.Name + " has no " + name);
			return method;
		}

		// Puts every patch on and notes on each entry how it went. Also what the offline check
		// runs (tools/Check.cs), against the game's assembly without the game.
		public static List<Entry> Apply(Harmony with)
		{
			applied.Clear();
			foreach (Entry entry in entries)
			{
				entry.error = null;
				try
				{
					MethodBase target = entry.target();
					if (target == null) throw new MissingMethodException("the game's method is gone or has other parameters");
					with.Patch(target, Part(entry, "Prefix"), Part(entry, "Postfix"), null, Part(entry, "Finalizer"));
					applied.Add(entry.key);
				}
				catch (Exception e)
				{
					entry.error = e.GetBaseException().Message;
				}
			}
			return entries;
		}

		// True if stacking is safe: every core patch is in place.
		public static bool On()
		{
			if (harmony != null) return true;
			harmony = new Harmony(ID);
			bool safe = true;
			foreach (Entry entry in Apply(harmony))
			{
				if (entry.error == null) continue;
				if (entry.core)
				{
					safe = false;
					Mod.log.Error("This game version does not fit the mod: " + entry.what + " [" + entry.key + "] (" + entry.error + ").");
				}
				else Mod.log.Warning("Not available in this game version: " + entry.what + " [" + entry.key + "] (" + entry.error + ").");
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

	// GameItemElement.ResolveItemSprite. Here the game asks an item which picture it has, and
	// here mods that give items other pictures answer (a berry shown by its quality), going by
	// the item's own tags. A drawer has its item's sprite paths and none of its tags, so left
	// alone it shows the plain picture. Instead it passes the question on to the item it holds
	// and shows what comes back, whoever answered.
	internal static class PicturePatch
	{
		static Func<GameItemElement, UnityEngine.Sprite> ask;
		static bool sought;

		static void Postfix(GameItemElement __instance, ref UnityEngine.Sprite __result)
		{
			try
			{
				if (__instance.identifier != Drawer.ITEM) return;
				Box box = Drawer.Of(__instance);
				if (box == null) return;
				GameItem shown = Drawer.Shown(box);
				UnityEngine.Sprite own = __result;
				box.pictureOwn = own;
				box.pictureOf = shown;
				GameItemElement held = shown as GameItemElement;
				if (held != null)
				{
					if (!sought)
					{
						sought = true;
						ask = (Func<GameItemElement, UnityEngine.Sprite>)Delegate.CreateDelegate(typeof(Func<GameItemElement, UnityEngine.Sprite>), AccessTools.Method(typeof(GameItemElement), "ResolveItemSprite"));
					}
					UnityEngine.Sprite theirs = ask != null ? ask(held) : null;
					if (theirs != null) __result = theirs;
				}
				// "I am ERROR": that picture, thrown in a heap (see Thrown).
				UnityEngine.Sprite heap = Thrown.Of(box, __instance, __result, own);
				if (heap != null) __result = heap;
			}
			catch (Exception e) { Mod.Fail("picture", e); }
		}
	}

	// GameItemElement.ValidateSelectLocked. Every redraw of an item ends here; the game's pin
	// mask is refreshed in the same place.
	internal static class BackdropPatch
	{
		static void Postfix(GameItemElement __instance, TreeNodeRender ___stackCountText, TreeNodeRender ___stackCountTextBackground, TreeNodeRender ___fakeStackCountText, TreeNodeRender ___fakeStackCountTextBackground)
		{
			try
			{
				if (__instance.identifier != Drawer.ITEM) return;
				Backdrop.Draw(__instance);
				Backdrop.Count(___stackCountText, ___stackCountTextBackground);
				Backdrop.Count(___fakeStackCountText, ___fakeStackCountTextBackground);
			}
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
				__result = stored != null && __instance.IsClientBuyingThisItem(stored, __1) && !Variety.Refuses(__instance, stored);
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
				__result = stored == null || __instance.IsClientRefusingItem(stored, __1) || Variety.Refuses(__instance, stored);
			}
			catch (Exception e) { Mod.Fail("refusing", e); }
		}
	}

	// A customer who buys no item twice (the game's "Variety"). The game keeps a list of the
	// ids such a customer has bought, and a drawer's id is the same for every drawer: left to
	// the game, the first drawer sold would stand for all drawers and its item for nothing.
	// So a drawer is listed, and looked up, as the item it holds. Whether such a customer takes
	// a drawer of several at all is the player's choice (Options.Whole): off, it has to be down
	// to one item.
	internal static class Variety
	{
		public static bool Refuses(StoreClient client, GameItem stored)
		{
			return client.isRequireVariety && !Options.Whole && stored.unitCount > 1;
		}
	}

	// StoreClient.IsItemInVarietyList(gameItem).
	internal static class VarietyPatch
	{
		static void Postfix(StoreClient __instance, GameItem __0, ref bool __result)
		{
			try
			{
				Box box = Drawer.Of(__0);
				if (box == null) return;
				GameItem stored = Drawer.Stored(box);
				__result = stored != null && (__instance.IsItemInVarietyList(stored) || Variety.Refuses(__instance, stored));
			}
			catch (Exception e) { Mod.Fail("variety", e); }
		}
	}

	// StoreClient.TrackItemVariety(gameItem).
	internal static class VarietySoldPatch
	{
		static void Prefix(ref GameItem __0)
		{
			try
			{
				Box box = Drawer.Of(__0);
				GameItem stored = box != null ? Drawer.Stored(box) : null;
				if (stored != null) __0 = stored;
			}
			catch (Exception e) { Mod.Fail("variety sold", e); }
		}
	}

	// PlayerStore.PerformOnSoldCheck(item, client). The game goes through what was sold and
	// everything inside it, and for each item once: evidence of trafficking and of fencing by
	// the item's price, the standing a free dose earns or costs, the tally of dangerous goods.
	// A drawer's stack is one item to it. The same checks, the game's own, are made again for
	// every further item of the stack, so that a hundred sold in a drawer count as a hundred.
	// (Bad water and mislabelled ammunition boxes are checked there too; neither goes in a drawer.)
	internal static class SoldPatch
	{
		static void Postfix(PlayerStore __instance, GameItem __0, StoreClient __1)
		{
			try
			{
				if (__0 == null || !Drawer.enabled) return;
				// The stacks of every drawer in what was sold, the sold drawer's own among them.
				foreach (GameItem stored in __0.FindAllChildItems())
				{
					if (!Drawer.Inert(stored) || stored.IsTag("ITEM_BEHIND_LOCK_TAG")) continue;
					for (int further = stored.unitCount - 1; further > 0; further--)
					{
						StoreReputation.CheckSoldNaloxgone(stored);
						__instance.secData.CheckSoldContraband(stored, __1);
						__instance.secData.CheckSoldEndangermentItem(stored, __1);
					}
				}
			}
			catch (Exception e) { Mod.Fail("sold", e); }
		}
	}

	// ContrabandHelper.RecursiveInspect(gameItem, contraband, concealed). An inspection lists
	// what it finds item by item, and the list is what the fine, the lost standing and the
	// seizure are worked out from: one entry, one item. A drawer's stack that was found is
	// entered once for every item in it. The seizure destroys each entry, and destroying the
	// stored item uses up one of them (DestroyPatch): so all of them go, as loose ones would.
	internal static class InspectedPatch
	{
		static void Postfix(GameItem __0, List<GameItem> __1)
		{
			try
			{
				if (__0 == null || __1 == null || __0.unitCount < 2 || !Drawer.enabled || !Drawer.Inert(__0)) return;
				if (__1.Count == 0 || __1[__1.Count - 1] != __0) return;
				for (int further = __0.unitCount - 1; further > 0; further--) __1.Add(__0);
			}
			catch (Exception e) { Mod.Fail("inspected", e); }
		}
	}

	// The cartel's weekly collection (the choice in StoreClientListCartel.CreateCartelHandlerWeekly
	// that hands the dust over). It takes the items lying on the two counters, and for each one
	// that is dream dust: counts it, reads its purity, and later destroys it. No dust at all
	// ends the game. Dust in a drawer on the counter is none to it: it sees the drawer.
	//
	// So for that one reading of the counters, what a drawer there holds is entered once for
	// every item in it (CountersPatch). The game's own code does the rest: the count and the
	// average purity come out per item, and each entry's Destroy uses up one of the stack
	// (DestroyPatch), so all of it is collected, as loose dust would be.
	//
	// Only for that reading: other mods read the counters too and count a stack by its amount.
	// The mark is put up when the choice is made and taken down by the first reading.
	internal static class HandoverPatch
	{
		internal static bool reading;

		// The choice is a nameless method of the game; it is found as the one, among those
		// CreateCartelHandlerWeekly refers to, that reads the counters.
		internal static MethodBase Target()
		{
			MethodInfo counters = AccessTools.Method(typeof(EmporiumEntry), nameof(EmporiumEntry.GetCountersItems));
			MethodInfo weekly = AccessTools.Method(typeof(StoreClientListCartel), nameof(StoreClientListCartel.CreateCartelHandlerWeekly));
			if (counters == null || weekly == null) return null;
			foreach (CodeInstruction made in PatchProcessor.GetOriginalInstructions(weekly))
			{
				MethodInfo choice = made.operand as MethodInfo;
				if (choice == null || choice.DeclaringType == null || choice.DeclaringType.DeclaringType != typeof(StoreClientListCartel)) continue;
				foreach (CodeInstruction step in PatchProcessor.GetOriginalInstructions(choice))
				{
					if (step.Calls(counters)) return choice;
				}
			}
			return null;
		}

		static void Prefix()
		{
			reading = true;
		}

		static void Finalizer()
		{
			reading = false;
		}
	}

	// EmporiumEntry.GetCountersItems(). See HandoverPatch.
	internal static class CountersPatch
	{
		static void Postfix(List<GameItem> __result)
		{
			if (!HandoverPatch.reading) return;
			HandoverPatch.reading = false;
			try
			{
				if (__result == null || !Drawer.enabled) return;
				int lying = __result.Count;
				for (int at = 0; at < lying; at++)
				{
					Box box = Drawer.Of(__result[at]);
					GameItem stored = box != null ? Drawer.Stored(box) : null;
					if (stored == null) continue;
					for (int unit = stored.unitCount; unit > 0; unit--) __result.Add(stored);
				}
			}
			catch (Exception e) { Mod.Fail("counters", e); }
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
							Hoppers.Flush(onward);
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

	// HopperHelper.Link(intake, outlet) and HopperHelper.Unlink(intake). The mod keeps what each
	// drawer is linked to (see Hoppers); a link made or removed anywhere makes those answers
	// stale, and a drawer that lost its last link may have no reason to stay.
	internal static class LinkPatch
	{
		// __state: the outlet this intake was linked to before, which may be a drawer's.
		static void Prefix(GameItem __0, out GameItem __state)
		{
			__state = null;
			try { if (__0 != null && HopperHelper.IsIntake(__0)) __state = HopperHelper.FindOutlet(__0); }
			catch (Exception e) { Mod.Fail("link", e); }
		}

		static void Postfix(GameItem __0, GameItem __state)
		{
			try
			{
				Hoppers.Changed();
				Hoppers.Recheck(__0);      // a drawer's own intake
				Hoppers.Recheck(__state);  // a drawer's outlet that this intake was feeding
			}
			catch (Exception e) { Mod.Fail("link", e); }
		}
	}

	// ------------------------------------------------------------------------------
	// The settings window
	// ------------------------------------------------------------------------------
	//
	// The game shows a setting's label through a function, so that follows the language. A
	// section's name and a setting's choices it shows as the text they were defined with, and
	// a choice is also stored as that text. So both are defined in English, stay that way in
	// the settings file, and are swapped for the player's language at the moment the game
	// puts them on the screen, while it builds this mod's window.

	// ModConfigWindow.Open(mod).
	internal static class SettingsPatch
	{
		public static bool ours;

		static void Prefix(LoadedMod __0)
		{
			try { ours = __0 != null && __0.Manifest != null && __0.Manifest.ID == Mod.ID; }
			catch (Exception e) { ours = false; Mod.Fail("settings", e); }
		}

		static void Postfix()
		{
			ours = false;
		}
	}

	// CustomUIBuilder.AddHeader(text, id). A section's header has the id "section_" + its name.
	internal static class SettingsHeaderPatch
	{
		static void Prefix(ref string __0, string __1)
		{
			try { if (SettingsPatch.ours && __1 != null && __1 == "section_" + __0) __0 = Options.Section(__0); }
			catch (Exception e) { Mod.Fail("settings", e); }
		}
	}

	// CustomUIBuilder.AddDropdown(options, initialIndex, onChanged, id). The game reads the
	// player's pick back by its place in the list, so only the words change.
	internal static class SettingsChoicesPatch
	{
		static void Prefix(ref IList<string> __0, string __3)
		{
			try
			{
				if (!SettingsPatch.ours || __0 == null || !Options.Chosen(__3)) return;
				List<string> shown = new List<string>(__0.Count);
				foreach (string choice in __0) shown.Add(Options.Shown(choice));
				__0 = shown;
			}
			catch (Exception e) { Mod.Fail("settings", e); }
		}
	}
}
