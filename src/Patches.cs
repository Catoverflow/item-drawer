using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;

namespace ItemDrawer
{
	// Every change to the game, in one list, applied one by one. Not [HarmonyPatch]: the game
	// applies those all at once and drops the whole mod if one no longer fits, and saved
	// drawers would then lose their contents. Here a "soft" patch that does not fit costs one
	// convenience and a "core" one freezes the drawers. Arguments are taken by position.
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
			internal Func<bool> when;           // a setting it is for: on only while this holds (Sync); null: always on
			internal bool guard;                // only keeps a stack whole: stays on while drawers are frozen
			internal string copy;               // not a change: this method of the class becomes the game's own code for the target
		}

		// Keys that are asked about elsewhere (Has).
		public const string PICTURE = "picture", DROP = "drop", DELIVERY = "request delivery", GAME_TRADE = "exchange game";

		static readonly List<Entry> entries = new List<Entry>();
		static readonly HashSet<string> applied = new HashSet<string>();
		static readonly HashSet<string> copied = new HashSet<string>();
		static Harmony harmony;
		static bool frozen;

		static void Core(string key, string what, Func<MethodBase> target, Type patch, params string[] parts)
		{
			entries.Add(new Entry { core = true, key = key, what = what, target = target, patch = patch, parts = parts });
		}

		static void Soft(string key, string what, Func<MethodBase> target, Type patch, params string[] parts)
		{
			entries.Add(new Entry { core = false, key = key, what = what, target = target, patch = patch, parts = parts });
		}

		// The game's own code for a method, without anyone's patches, put into the named method of the class.
		static void Copy(string key, string what, Func<MethodBase> target, Type patch, string into)
		{
			entries.Add(new Entry { key = key, what = what, target = target, patch = patch, parts = new string[0], copy = into });
		}

		static void Guards(params string[] keys)
		{
			foreach (Entry entry in entries) entry.guard = Array.IndexOf(keys, entry.key) >= 0;
		}

		// The entry before this is only for a setting. A patch that is there and does nothing still counts for
		// mods that look who has changed a method (Pa's optimizer then leaves the method as it is).
		static void When(Func<bool> wanted)
		{
			entries[entries.Count - 1].when = wanted;
		}

		static Patches()
		{
			// Stacking itself.
			Core("stack", "stacking onto a drawer's item", () => AccessTools.Method(typeof(GameItem), nameof(GameItem.MayStack)), typeof(StackPatch), "Postfix");
			Soft("room", "filling a drawer with items another mod stacks", () => AccessTools.Method(typeof(GameItem), nameof(GameItem.MaxNumAdd), new Type[] { typeof(SlotMarker) }), typeof(RoomPatch), "Postfix");
			Core("split", "taking items off a stack", () => AccessTools.Method(typeof(GameItem), nameof(GameItem.GetSplitItem)), typeof(SplitPatch), "Prefix", "Postfix");
			Core("spent", "clearing away what was stacked", () => AccessTools.Method(typeof(SlotMarker), nameof(SlotMarker.StackItemUnchecked)), typeof(SpentPatch), "Prefix", "Postfix");
			Core("value", "the price of a drawer", () => AccessTools.Method(typeof(GameItem), nameof(GameItem.GetCurrentValue)), typeof(ValuePatch), "Prefix", "Finalizer");
			Soft("negotiated", "the price of one item in a drawer", () => AccessTools.Method(typeof(GameItem), nameof(GameItem.GetNegociatedValue), Type.EmptyTypes), typeof(NegotiatedPatch), "Prefix", "Finalizer");
			Core("destroy", "using up one item of a stack", () => AccessTools.Method(typeof(GameItemElement), nameof(GameItemElement.Destroy)), typeof(DestroyPatch), "Prefix");
			// Keeping clicks off the stack.
			Core("activate", "keeping clicks off a stack", () => AccessTools.Method(typeof(GameItem), nameof(GameItem.MayActivateSlotItem)), typeof(HandsOffPatch), "Postfix");
			Core("toggle", "keeping clicks off a stack", () => AccessTools.Method(typeof(GameItem), nameof(GameItem.MayToggleSlotItem)), typeof(HandsOffPatch), "Postfix");
			Core("configure", "keeping clicks off a stack", () => AccessTools.Method(typeof(GameItem), nameof(GameItem.MayConfigureSlotItem)), typeof(HandsOffPatch), "Postfix");
			Core("select", "keeping clicks off a stack", () => AccessTools.Method(typeof(GameItem), nameof(GameItem.MaySelectSlotItem)), typeof(HandsOffPatch), "Postfix");
			Soft("click", "keeping a click from opening a stack", () => AccessTools.Method(typeof(ItemMouseDoubleClickHandler), "ClickAction"), typeof(ClickPatch), "Prefix");
			Soft("open", "keeping a stack closed", () => AccessTools.Method(typeof(ItemMouseDoubleClickHandler), nameof(ItemMouseDoubleClickHandler.OpenContentAction)), typeof(ClosedPatch), "Prefix");
			Soft("unload", "keeping a stack from being unloaded", () => AccessTools.Method(typeof(GameItem), nameof(GameItem.TryUnloadAll), new Type[] { typeof(bool) }), typeof(UnloadPatch), "Prefix");
			Soft("menu", "the menu of a stack", () => AccessTools.Method(typeof(ItemContextHandler), "UpdateConditions"), typeof(MenuPatch), "Postfix");
			Soft("use", "equipping a drawer as its item", () => AccessTools.Method(typeof(GameItem), nameof(GameItem.MaySelectSlotItem)), typeof(UsePatch), "Postfix");
			Soft("can use", "equipping a drawer as its item", () => AccessTools.Method(typeof(GameItem), nameof(GameItem.CanSelectSlotItem)), typeof(CanUsePatch), "Postfix");
			Soft("in hand", "the name of a drawer in use", () => AccessTools.Method(typeof(ItemSelectHandler), "OnEventUpdate"), typeof(InHandPatch), "Prefix", "Finalizer");
			Soft("in hand name", "the name of a drawer in use", () => AccessTools.Method(typeof(GameItem), nameof(GameItem.GetDisplayName), new Type[] { typeof(bool) }), typeof(InHandNamePatch), "Postfix");
			// One item dropped on another.
			Core("may target", "dropping one item on another", () => AccessTools.Method(typeof(GameItem), nameof(GameItem.MayTarget)), typeof(MayTargetPatch), "Postfix");
			Core("can target", "dropping one item on another", () => AccessTools.Method(typeof(GameItem), nameof(GameItem.CanTarget)), typeof(CanTargetPatch), "Postfix");
			Core("target", "dropping one item on another", () => AccessTools.Method(typeof(GameItem), nameof(GameItem.Target), new Type[] { typeof(GameItem) }), typeof(TargetPatch), "Prefix");

			// Everything else.
			Soft("accept all", "sending on from a drawer and unloading more than forty", () => AccessTools.Method(typeof(GraphUtils), nameof(GraphUtils.TryAcceptAll), new Type[] { typeof(GraphNodeStorage), typeof(GameItem), typeof(int) }), typeof(AcceptAllPatch), "Prefix");
			Soft("arrive", "adding to and making drawers automatically", () => AccessTools.Method(typeof(GameGridInventory), nameof(GameGridInventory.UncheckedAccept)), typeof(ArrivedPatch), "Postfix");
			When(() => Options.Join);
			Soft("buying", "customers buying drawers", () => AccessTools.Method(typeof(StoreClient), nameof(StoreClient.IsClientBuyingThisItem), new Type[] { typeof(GameItem), typeof(bool) }), typeof(BuyingPatch), "Postfix");
			Soft("refusing", "customers refusing drawers", () => AccessTools.Method(typeof(StoreClient), nameof(StoreClient.IsClientRefusingItem)), typeof(RefusingPatch), "Postfix");
			Soft("will accept", "what a customer says about a drawer set on the counter", () => AccessTools.PropertyGetter(typeof(StoreClient), nameof(StoreClient.willAcceptItem)), typeof(WillAcceptPatch), "Postfix");
			Soft("contraband", "contraband in a displayed drawer", () => AccessTools.Method(typeof(ShowcaseHelper), nameof(ShowcaseHelper.IsShowCaseContainSeriousContraband)), typeof(ContrabandPatch), "Postfix");
			Soft("stolen", "stolen goods in a displayed drawer", () => AccessTools.Method(typeof(ShowcaseHelper), nameof(ShowcaseHelper.IsShowCaseContainSeriousStolen)), typeof(StolenPatch), "Postfix");
			Soft("is stolen", "a drawer of stolen goods counting as stolen", () => AccessTools.Method(typeof(StolenHelper), nameof(StolenHelper.IsStolenItem)), typeof(IsStolenPatch), "Postfix");
			Soft("is contraband", "a drawer of contraband counting as contraband", () => AccessTools.Method(typeof(ContrabandHelper), nameof(ContrabandHelper.IsContraband)), typeof(IsContrabandPatch), "Postfix");
			Soft("repackage", "the Repackager working on what is in a drawer", () => AccessTools.Method(typeof(RepackagerHelper), nameof(RepackagerHelper.GetTargets)), typeof(RepackagePatch), "Postfix");
			Soft("pin", "keeping pins off a stack", () => AccessTools.Method(typeof(ItemPinHelper), nameof(ItemPinHelper.MayPin)), typeof(NoPinPatch), "Postfix");
			Soft("barter", "a drawer's barter value", () => AccessTools.Method(typeof(GameItem), nameof(GameItem.GetValue)), typeof(BarterValuePatch), "Postfix");
			Soft("link", "noticing new hopper links", () => AccessTools.Method(typeof(HopperHelper), nameof(HopperHelper.Link)), typeof(LinkPatch), "Prefix", "Postfix");
			Soft("unlink", "noticing removed hopper links", () => AccessTools.Method(typeof(HopperHelper), nameof(HopperHelper.Unlink)), typeof(LinkPatch), "Prefix", "Postfix");
			Soft(DROP, "splitting and unpacking by drag", () => AccessTools.Method(typeof(ItemMouseDragHandler), "EndDrag"), typeof(DropPatch), "Prefix", "Postfix");
			Soft("group drop", "unpacking several drawers in one drag", () => AccessTools.Method(typeof(ItemMultiSelectHandler), "EndGroupDrag"), typeof(GroupDropPatch), "Prefix", "Postfix");
			Soft("group hover", "the colour of a grid under several drawers", () => AccessTools.Method(typeof(ItemMultiSelectHandler), "UpdateDropTarget"), typeof(GroupHoverPatch), "Prefix", "Postfix");
			Soft("pick", "Alt and Shift on a drawer", () => AccessTools.Method(typeof(ItemMouseDragHandler), "StartDrag"), typeof(PickPatch), "Postfix");
			Soft("counts", "the counts while part of a drawer is dragged", () => AccessTools.Method(typeof(GameItemElement), nameof(GameItemElement.UpdateFakeReal)), typeof(PartialCountPatch), "Postfix");
			Soft("tooltip", "the stored item's tooltip", () => AccessTools.Method(typeof(GameItemElement), "GetTooltipBasic"), typeof(TooltipPatch), "Prefix", "Finalizer");
			Soft(PICTURE, "pictures that other mods give the stored item", () => AccessTools.Method(typeof(GameItemElement), "ResolveItemSprite"), typeof(PicturePatch), "Postfix");
			Soft("backdrop", "the drawer's backdrop", () => AccessTools.Method(typeof(GameItemElement), "ValidateSelectLocked"), typeof(BackdropPatch), "Postfix");
			Soft("carry", "the drawer's look while it is dragged", () => AccessTools.Method(typeof(GameItemElement), nameof(GameItemElement.ToggleFakeBackground), new Type[] { typeof(bool), typeof(UnityEngine.Vector4) }), typeof(CarryPatch), "Postfix");
			Soft("why", "the reason for a refused drop", () => AccessTools.Method(typeof(MachineDnaManipulator), nameof(MachineDnaManipulator.GetIncompatibleDragTarget)), typeof(WhyPatch), "Postfix");
			Soft("exchange", "offering a drawer's items in the black market", () => AccessTools.Method(typeof(ExchangeBarter), nameof(ExchangeBarter.FindPayment)), typeof(ExchangePatch), "Prefix");
			Soft("exchange accept", "offering a drawer's items in the black market", () => AccessTools.Method(typeof(ExchangeBarter), nameof(ExchangeBarter.TryAccept)), typeof(ExchangeAcceptPatch), "Prefix", "Finalizer");
			Copy(GAME_TRADE, "a trade with a drawer made ahead of another mod's", () => AccessTools.Method(typeof(ExchangeBarter), nameof(ExchangeBarter.TryAccept)), typeof(ExchangeAcceptPatch), "Game");
			Soft("night trades", "keeping what a night's trade leaves in a drawer", () => AccessTools.Method(typeof(ExchangeManager), nameof(ExchangeManager.HandleExchange)), typeof(NightTradesPatch), "Prefix", "Finalizer");
			Soft("trash kept", "keeping what a night's trade leaves in a drawer", () => AccessTools.Method(typeof(PlayerStore), "IsKeptInTrash"), typeof(TrashKeptPatch), "Postfix");
			Soft("trash cleared", "keeping what a night's trade leaves in a drawer", () => AccessTools.Method(typeof(PlayerStore), nameof(PlayerStore.ClearTrash)), typeof(TrashClearedPatch), "Finalizer");
			Soft("sold", "what selling a drawer's items counts for", () => AccessTools.Method(typeof(PlayerStore), nameof(PlayerStore.PerformOnSoldCheck)), typeof(SoldPatch), "Postfix");
			Soft("inspected", "an inspection finding all of a drawer's items", () => AccessTools.Method(typeof(ContrabandHelper), nameof(ContrabandHelper.RecursiveInspect)), typeof(InspectedPatch), "Postfix");
			Soft("variety", "a drawer for a customer who buys no item twice", () => AccessTools.Method(typeof(StoreClient), nameof(StoreClient.IsItemInVarietyList)), typeof(VarietyPatch), "Postfix");
			Soft("variety sold", "a drawer sold to a customer who buys no item twice", () => AccessTools.Method(typeof(StoreClient), nameof(StoreClient.TrackItemVariety)), typeof(VarietySoldPatch), "Prefix");
			Soft("handover", "the cartel counting what is in a drawer on the counter", () => HandoverPatch.Target(), typeof(HandoverPatch), "Prefix", "Finalizer");
			Soft("counters", "the cartel counting what is in a drawer on the counter", () => AccessTools.Method(typeof(EmporiumEntry), nameof(EmporiumEntry.GetCountersItems)), typeof(CountersPatch), "Postfix");
			Soft("request", "a marketplace request counting what is in a drawer", () => AccessTools.Method(typeof(StoreRequest), nameof(StoreRequest.CanFillRequest)), typeof(RequestPatch), "Prefix", "Postfix", "Finalizer");
			Soft(DELIVERY, "a marketplace request taking what is in a drawer", () => AccessTools.Method(typeof(StoreRequest), nameof(StoreRequest.FillRequest)), typeof(RequestPatch), "Prefix", "Postfix", "Finalizer");
			Soft("request ahead", "a marketplace request filled together with another mod", () => AccessTools.Method(typeof(StoreRequest), nameof(StoreRequest.FillRequest)), typeof(RequestAheadPatch), "Prefix");
			Soft("request ahead end", "a marketplace request filled together with another mod", () => AccessTools.Method(typeof(StoreRequest), nameof(StoreRequest.FillRequest)), typeof(RequestAheadEndPatch), "Prefix");
			Soft("owned", "a marketplace request counting what is in a drawer", () => AccessTools.Method(typeof(EmporiumEntry), nameof(EmporiumEntry.GetAllOwnedItems), new Type[] { typeof(bool), typeof(bool) }), typeof(OwnedPatch), "Postfix");
			Soft("repossession list", "a drawer's items taken for an unpaid mortgage", () => AccessTools.Method(typeof(PlayerStore), nameof(PlayerStore.GetAllRepoEligibleItems)), typeof(RepoListPatch), "Postfix");
			Soft("repossession", "a drawer's items taken for an unpaid mortgage", () => AccessTools.Method(typeof(PlayerStore), nameof(PlayerStore.Repo)), typeof(RepoPatch), "Prefix", "Finalizer");

			// The settings window in the player's language.
			Soft("settings", "translated settings", () => AccessTools.Method(typeof(ModConfigWindow), nameof(ModConfigWindow.Open)), typeof(SettingsPatch), "Prefix", "Finalizer");
			Soft("settings header", "translated settings", () => AccessTools.Method(typeof(CustomUIBuilder), nameof(CustomUIBuilder.AddHeader)), typeof(SettingsHeaderPatch), "Prefix");
			Soft("settings choices", "translated settings", () => AccessTools.Method(typeof(CustomUIBuilder), nameof(CustomUIBuilder.AddDropdown)), typeof(SettingsChoicesPatch), "Prefix");
			Soft("shared key", "the drawer's keys being other options' keys too", () => AccessTools.Method(typeof(GameOptionUIManager), "FindPendingKeyOwner"), typeof(SharedKeyPatch), "Postfix");
			When(() => Keys.InGame);

			Guards("destroy", "activate", "toggle", "configure", "select", "click", "open", "unload", "menu", "pin");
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
			foreach (Entry entry in entries) Put(entry, with);
			return entries;
		}

		static void Put(Entry entry, Harmony with)
		{
			entry.error = null;
			try
			{
				MethodBase target = entry.target();
				if (target == null) throw new MissingMethodException("the game's method is gone or has other parameters");
				if (entry.copy == null) with.Patch(target, Part(entry, "Prefix"), Part(entry, "Postfix"), null, Part(entry, "Finalizer"));
				// Once: a copy stays when the mod is switched off and on again.
				else if (!copied.Contains(entry.key))
				{
					with.CreateReversePatcher(target, new HarmonyMethod(entry.patch, entry.copy)).Patch();
					copied.Add(entry.key);
				}
				applied.Add(entry.key);
			}
			catch (Exception e) { entry.error = e.GetBaseException().Message; }
		}

		static void Take(Entry entry)
		{
			try
			{
				foreach (string part in entry.parts) harmony.Unpatch(entry.target(), Part(entry, part).method);
			}
			catch (Exception e) { Mod.log.Error("unpatch " + entry.key + ": " + e.GetBaseException().Message); }
			applied.Remove(entry.key);
		}

		// Puts on and takes off the patches that are for a setting: at the start and when one is changed.
		public static void Sync()
		{
			if (harmony == null || frozen) return;
			foreach (Entry entry in entries)
			{
				if (entry.when == null || entry.when() == applied.Contains(entry.key)) continue;
				if (applied.Contains(entry.key)) Take(entry);
				else
				{
					Put(entry, harmony);
					if (entry.error != null) Missing(entry);
				}
			}
		}

		static void Missing(Entry entry)
		{
			Mod.log.Warning("Not available in this game version: " + entry.what + " [" + entry.key + "] (" + entry.error + ").");
		}

		// True if stacking is safe: every core patch is in place.
		public static bool On()
		{
			if (harmony != null) return !frozen;
			harmony = new Harmony(ID);
			frozen = false;
			applied.Clear();
			foreach (Entry entry in entries)
			{
				if (entry.when != null) continue;
				Put(entry, harmony);
				if (entry.error == null) continue;
				if (entry.core)
				{
					frozen = true;
					Mod.log.Error("This game version does not fit the mod: " + entry.what + " [" + entry.key + "] (" + entry.error + ").");
				}
				else Missing(entry);
			}
			if (!frozen)
			{
				Sync();
				return true;
			}
			Mod.log.Error("Drawers are frozen: they keep what they hold and take or give nothing. Update the mod.");
			// The guards stay: without them, what destroys or opens the stored item does so to the whole stack.
			foreach (Entry entry in entries)
			{
				if (!entry.guard && applied.Contains(entry.key)) Take(entry);
			}
			return false;
		}

		public static void Off()
		{
			try { if (harmony != null) harmony.UnpatchAll(ID); }
			catch (Exception e) { Mod.log.Error("unpatch: " + e); }
			harmony = null;
			frozen = false;
			applied.Clear();
		}
	}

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
					if (__instance.mayStackItemFunc == null && GeneralHelper.IsItemOwned(__instance) && !__instance.IsTag(GameCharacterItem.TAG_NOT_PURCHASED)) Identity.Copy(__instance, __result);
				}
				else
				{
					Identity.Copy(__instance, __result);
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
		// __state: the count plus one; zero is no stored item.
		static void Prefix(GameItem __instance, out int __state)
		{
			__state = 0;
			try
			{
				if (Drawer.Holding(__instance) == null) return;
				__state = __instance.unitCount + 1;
				__instance.unitCount = 1;
			}
			catch (Exception e) { Mod.Fail("value", e); }
		}

		// A finalizer: the count has to come back whatever happens.
		// __1: withChild. The sum over a container's contents asks without, and is for all of them.
		static void Finalizer(GameItem __instance, int __state, bool __1, ref long __result)
		{
			if (__state == 0) return;
			int count = __state - 1;
			__instance.unitCount = count;
			try
			{
				if (HopperHelper.IsHopper(__instance)) __result = 0L;
				else if (!one || !__1) __result *= count;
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
			try
			{
				if (!Drawer.Inert(__instance)) return;
				__state = __instance.unitCount + 1;
				__instance.unitCount = 1;
			}
			catch (Exception e) { Mod.Fail("negotiated", e); }
		}

		static void Finalizer(GameItem __instance, int __state)
		{
			if (__state != 0) __instance.unitCount = __state - 1;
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

	// ---- One item dropped on another (see Gestures) ----
	// GameItem.MayTarget(targetItem). Last, so a use another mod offers for the drop wins.
	internal static class MayTargetPatch
	{
		[HarmonyPriority(Priority.Last)]
		static void Postfix(GameItem __instance, GameItem __0, ref bool __result)
		{
			try
			{
				if (Gestures.Loose) return;
				bool inert = Drawer.Inert(__instance) || Drawer.Inert(__0);
				// A nested query must neither start another gesture search nor overwrite the
				// outer query's remembered answer. Keep the existing inert-item restriction.
				if (!inert && TargetQueries.Contains(__instance, __0)) return;
				bool yes = !inert && !__result && Gestures.Wants(__instance, __0);
				Gestures.Ask(__instance, __0, yes);
				if (inert || yes) __result = yes;
			}
			catch (Exception e) { Mod.Fail("may target", e); }
		}
	}

	// GameItem.CanTarget(targetItem). Last, as MayTargetPatch.
	internal static class CanTargetPatch
	{
		[HarmonyPriority(Priority.Last)]
		static void Postfix(GameItem __instance, GameItem __0, ref bool __result)
		{
			try
			{
				if (Gestures.Loose) return;
				if (Drawer.Inert(__instance) || Drawer.Inert(__0)) __result = false;
				else if (!__result && !TargetQueries.Contains(__instance, __0) && Gestures.Asked(__instance, __0)) __result = true;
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
	// The game asks this for the red text by the mouse over a target that refuses the drag.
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

	// ---- Part of a stack on the mouse (see Gestures) ----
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
				// A drawer dragged with a key held: part of its contents goes, the drawer does not.
				bool partial = Gestures.partialOf != null && Gestures.partialOf == ___currentItem;
				Gestures.partialOf = null;
				if (partial)
				{
					Gestures.Dropped(___currentItem, ___lastItem, ___lastInventory, cancelled);
					___currentRemove = 0;
					___lastItem = null;
					___lastInventory = null;
					return;
				}
				if (cancelled || ___lastItem != null || ___lastInventory == null || !GeneralHelper.MayPlayerInsertInto(___lastInventory)) return;
				// A drawer on a grid that takes its contents but not the drawer; or several stored units.
				if (Drawer.IsDrawer(___currentItem) ? Gestures.Feed(___currentItem, ___lastInventory) : Gestures.Drop(___currentItem, ___currentRemove, ___lastInventory)) ___currentRemove = 0;
			}
			catch (Exception e) { Mod.Fail("drop", e); }
		}

		// The game brings the window dropped on to the front, which buries a drawer's small
		// window lying over it: put it back on top.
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

	// ItemMultiSelectHandler.EndGroupDrag. The game drops the selected items one by one. On an item
	// they go through Target as a single drawer does; on an open grid that takes what is in the
	// drawers but not the drawers, the game leaves them where they were, and they are unpacked here.
	internal static class GroupDropPatch
	{
		internal sealed class Drop
		{
			public GameInventory target;
			public readonly List<KeyValuePair<GameItem, GameInventory>> drawers = new List<KeyValuePair<GameItem, GameInventory>>();
		}

		// Where the game will drop, found as it does: the drop itself changes what is under the mouse.
		static void Prefix(List<GameItemElement> ___selectedItems, bool ___precisePlacementActive, out Drop __state)
		{
			__state = null;
			try
			{
				// Shift or a turned selection: set down as it lies, or not at all.
				if (___precisePlacementActive || !___selectedItems.Exists(Drawer.IsDrawer)) return;
				GameItem under = RenderHandler.RaycastElement<GameItem>(UnityEngine.Input.mousePosition);
				if (under != null && !___selectedItems.Exists(item => item == under)) return;
				GameInventory target = RenderHandler.RaycastFindParentElement<GameInventory>(UnityEngine.Input.mousePosition) ?? MachineryTabs.FindDropInventoryAt(UnityEngine.Input.mousePosition);
				if (target == null || !GeneralHelper.MayPlayerInsertInto(target)) return;
				Drop drop = new Drop { target = target };
				foreach (GameItemElement item in ___selectedItems)
				{
					if (item.parentInventory != null && item.parentInventory != target && Gestures.Feeds(item, target))
						drop.drawers.Add(new KeyValuePair<GameItem, GameInventory>(item, item.parentInventory));
				}
				if (drop.drawers.Count > 0) __state = drop;
			}
			catch (Exception e) { Mod.Fail("group drop", e); }
		}

		static void Postfix(Drop __state)
		{
			if (__state == null) return;
			foreach (KeyValuePair<GameItem, GameInventory> drawer in __state.drawers)
			{
				try
				{
					// Moved by the drop after all, or by another mod.
					if (Drawer.Gone(drawer.Key) || drawer.Key.parentInventory != drawer.Value) continue;
					Gestures.Feed(drawer.Key, __state.target);
				}
				catch (Exception e) { Mod.Fail("group drop", e); }
			}
		}
	}

	// ItemMultiSelectHandler.UpdateDropTarget: green for such a grid, as for one that takes an item itself.
	internal static class GroupHoverPatch
	{
		internal struct Before { public GameInventory grid; public bool precise; }

		static void Prefix(GameInventory ___hoverInventory, bool ___precisePlacementActive, out Before __state)
		{
			__state = new Before { grid = ___hoverInventory, precise = ___precisePlacementActive };
		}

		static void Postfix(List<GameItemElement> ___selectedItems, GameInventory ___hoverInventory, bool ___precisePlacementActive, List<TreeNodeRender> ___hoverInventoryNodes, Before __state)
		{
			try
			{
				// The game colours a grid once, when the mouse comes to it.
				if (___hoverInventory == null || ___precisePlacementActive || (___hoverInventory == __state.grid && !__state.precise)) return;
				if (!GeneralHelper.MayPlayerInsertInto(___hoverInventory)) return;
				if (!___selectedItems.Exists(item => item.parentInventory != ___hoverInventory && Gestures.Feeds(item, ___hoverInventory))) return;
				List<TreeNodeRender> nodes = ___hoverInventory.HighlightWholeInventory(RenderHandler.BackgroundColor.Green);
				if (nodes != null) ___hoverInventoryNodes.AddRange(nodes);
			}
			catch (Exception e) { Mod.Fail("group hover", e); }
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

	// ---- Looks ----
	// GameItemElement.GetTooltipBasic. While its tooltip is built the stack counts as one
	// item, so every line (the game's, other mods') is about one; the drawer adds the total.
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

	// GameItemElement.ResolveItemSprite. Mods that give items other pictures answer here from
	// the item's tags, which a drawer lacks: it passes the question on to the item it holds.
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
				if (!sought)
				{
					sought = true;
					ask = (Func<GameItemElement, UnityEngine.Sprite>)Delegate.CreateDelegate(typeof(Func<GameItemElement, UnityEngine.Sprite>), AccessTools.Method(typeof(GameItemElement), "ResolveItemSprite"));
				}
				GameItemElement held = shown as GameItemElement;
				UnityEngine.Sprite theirs = held != null && ask != null ? ask(held) : null;
				if (theirs != null) __result = theirs;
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
				Backdrop.Raise(__instance, ___stackCountText, ___stackCountTextBackground);
				Backdrop.Raise(__instance, ___fakeStackCountText, ___fakeStackCountTextBackground);
			}
			catch (Exception e) { Mod.Fail("backdrop", e); }
		}
	}

	// GameItemElement.ToggleFakeBackground(enabled, colour): the picture on the mouse is shown at
	// the start of a drag and hidden at its end, with no redraw. The drawer is drawn again then:
	// its copies go with the picture, and what is left in the cell follows what stays there.
	internal static class CarryPatch
	{
		static void Postfix(GameItemElement __instance, TreeNodeRender ___stackCountText, TreeNodeRender ___stackCountTextBackground, TreeNodeRender ___fakeStackCountText, TreeNodeRender ___fakeStackCountTextBackground)
		{
			try
			{
				if (__instance.identifier != Drawer.ITEM) return;
				Backdrop.Draw(__instance);
				Backdrop.Raise(__instance, ___stackCountText, ___stackCountTextBackground);
				Backdrop.Raise(__instance, ___fakeStackCountText, ___fakeStackCountTextBackground);
			}
			catch (Exception e) { Mod.Fail("carry", e); }
		}
	}

	// ---- Selling and showing ----
	// StoreClient.IsClientBuyingThisItem(gameItem, ignoreContents). A customer takes a drawer
	// exactly when they would take what is in it.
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

	// StoreClient.willAcceptItem. Many customers say "right" or "wrong item" when something is
	// set on the counter by this test rather than IsClientBuyingThisItem: it answers for the
	// drawer as its item too, or they call a drawer wrong and then buy it.
	internal static class WillAcceptPatch
	{
		static void Postfix(StoreClient __instance, ref Func<GameItem, bool> __result)
		{
			Func<GameItem, bool> test = __result;
			if (test == null) return;
			StoreClient client = __instance;
			__result = item =>
			{
				Box box = Drawer.enabled ? Drawer.Of(item) : null;
				if (box == null) return test(item);
				GameItem stored = Drawer.Stored(box);
				return stored != null && test(stored) && !Variety.Refuses(client, stored);
			};
		}
	}

	// A customer who buys no item twice ("Variety"): the game lists the ids bought, and every
	// drawer has the same id. So a drawer is listed and looked up as the item it holds.
	// Options.Whole: whether such a customer takes a drawer of several.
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
				GameItem stored = Drawer.StoredIn(__0);
				if (stored != null) __0 = stored;
			}
			catch (Exception e) { Mod.Fail("variety sold", e); }
		}
	}

	// PlayerStore.PerformOnSoldCheck(item, client). The game checks each sold item once
	// (trafficking, fencing, free doses, dangerous goods): for every further unit of a drawer's
	// stack it is asked to check the stored item again, with whatever other mods added to it.
	internal static class SoldPatch
	{
		static bool again;

		static void Postfix(PlayerStore __instance, GameItem __0, StoreClient __1)
		{
			if (again) return;
			try
			{
				if (__0 == null || !Drawer.enabled) return;
				again = true;
				// The stacks of every drawer in what was sold, the sold drawer's own among them.
				foreach (GameItem stored in __0.FindAllChildItems())
				{
					if (!Drawer.Inert(stored) || stored.IsTag(LockHelper.ITEM_BEHIND_LOCK_TAG)) continue;
					for (int further = stored.unitCount - 1; further > 0; further--) __instance.PerformOnSoldCheck(stored, __1);
				}
			}
			catch (Exception e) { Mod.Fail("sold", e); }
			finally { again = false; }
		}
	}

	// ContrabandHelper.RecursiveInspect(gameItem, contraband, concealed). The list it fills is
	// what fines and the seizure are worked out from, one entry per item: a found stack is
	// entered once per unit, and each entry's Destroy uses up one (DestroyPatch).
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

	// PlayerStore.Repo, the loan shark taking goods for an unpaid week. It picks items by their price
	// up to the payment and destroys each: a drawer's stack counted in full and lost one unit. Here
	// it is listed once per unit (RepoListPatch) at the price of one.
	internal static class RepoPatch
	{
		internal static bool running;

		static void Prefix()
		{
			running = ValuePatch.one = Drawer.enabled;
		}

		static void Finalizer()
		{
			running = ValuePatch.one = false;
		}
	}

	// PlayerStore.GetAllRepoEligibleItems(), for Repo only: whether there is enough to take
	// (IsEnoughForRepo) is the sum of full prices, one entry a stack.
	internal static class RepoListPatch
	{
		static void Postfix(PlayerStore __instance, List<GameItem> __result)
		{
			if (!RepoPatch.running || __result == null) return;
			try
			{
				int listed = __result.Count;
				for (int at = 0; at < listed; at++)
				{
					GameItem item = __result[at];
					if (item.unitCount < 2 || !Drawer.Inert(item)) continue;
					// No more of them than the payment can take.
					long price = Math.Max(1L, item.GetCurrentValue(false, true, true, false, 0L));
					long units = Math.Min(item.unitCount, __instance.mortgageWeeklyPayment / price);
					for (; units > 1; units--) __result.Add(item);
				}
			}
			catch (Exception e) { Mod.Fail("repossession list", e); }
		}
	}

	// The cartel's weekly collection: the choice in StoreClientListCartel.CreateCartelHandlerWeekly
	// counts the dream dust lying on the counters (none ends the game) and later destroys it.
	// For that one reading of the counters a drawer's stack is entered once per unit
	// (CountersPatch). One-shot: other mods read the counters too and count a stack by its amount.
	internal static class HandoverPatch
	{
		internal const string DUST = "dream_dust";
		internal static bool reading;

		// The cartel's man is at the counter. A mod that collects in its own way reads the counters
		// itself (Wild's Network Expanded: its weekly quota, supplies and purchases). Known by his
		// id: his name is in the language the game had when he was made.
		internal static bool Handler()
		{
			StoreClientInstance client = PlayerStore.HasInstance ? PlayerStore.Instance.currentClientInstance : null;
			StoreClient blueprint = client != null ? client.GetClientBlueprint() : null;
			if (blueprint == null) return false;
			return (blueprint.identifier ?? "").IndexOf("cartel", StringComparison.OrdinalIgnoreCase) >= 0
				|| blueprint.displayName == LocHelper.GetLocalizedClientName("name_cartel_handler");
		}

		// The choice is a nameless method: the one CreateCartelHandlerWeekly refers to that reads the counters.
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

	// Stacks shown to a mod's own collection. Such a mod counts a stack by its amount, then lowers
	// the amount or destroys the item for all of it, where a Destroy otherwise uses up one unit.
	// Holds for the choice in the dialogue, which does both at once: over at the next Tidy.
	internal static class Handed
	{
		sealed class Lot { public Box box; public GameItem stored; public int count; public List<string> units; }
		static readonly List<Lot> lots = new List<Lot>();

		public static bool Give(GameItem stored)
		{
			if (Whole(stored)) return true;
			Box box = Drawer.Holding(stored);
			if (box == null) return false;
			lots.Add(new Lot { box = box, stored = stored, count = stored.unitCount, units = Units.Of(stored) });
			return true;
		}

		public static bool Whole(GameItem item)
		{
			return lots.Count > 0 && lots.Exists(lot => lot.stored == item);
		}

		// The drawer follows an amount that was lowered.
		public static void Settle()
		{
			if (lots.Count == 0) return;
			List<Lot> done = new List<Lot>(lots);
			lots.Clear();
			foreach (Lot lot in done)
			{
				if (!Drawer.Gone(lot.stored) && Drawer.Holding(lot.stored) == lot.box) Drawer.Lowered(lot.box, lot.stored, lot.count - lot.stored.unitCount, lot.units);
			}
		}
	}

	// EmporiumEntry.GetCountersItems(). See HandoverPatch.
	internal static class CountersPatch
	{
		static void Postfix(List<GameItem> __result)
		{
			bool game = HandoverPatch.reading;
			HandoverPatch.reading = false;
			try
			{
				if (__result == null || !Drawer.enabled || (!game && !HandoverPatch.Handler())) return;
				int lying = __result.Count;
				for (int at = 0; at < lying; at++)
				{
					GameItem stored = Drawer.StoredIn(__result[at]);
					if (stored == null) continue;
					if (!game)
					{
						if (stored.IsID(HandoverPatch.DUST) && Handed.Give(stored)) __result.Add(stored);
						continue;
					}
					for (int unit = stored.unitCount; unit > 0; unit--) __result.Add(stored);
				}
			}
			catch (Exception e) { Mod.Fail("counters", e); }
		}
	}

	// StoreRequest.CanFillRequest, FillRequest (Wild's marketplace requests). Both read the list of
	// all owned items and take each entry for one item: a drawer's stack was one item, so a request
	// got one unit out of a drawer. While the game's own method runs, the list holds a stack once
	// per unit (OwnedPatch), and each entry's Destroy uses up one (DestroyPatch).
	// Not before or after: other mods read the list in their own patches on these methods and count
	// a stack by its amount (Item Stacking, KeycardStack). When one of them answers in the game's
	// place, the game's method does not run and nothing is listed twice.
	internal static class RequestPatch
	{
		// The request the list is being made for, else null.
		internal static StoreRequest current;

		// Never a count without the delivery: the game uses up the items even when they fall short.
		internal static void Begin(StoreRequest request)
		{
			current = Drawer.enabled && Patches.Has(Patches.DELIVERY) ? request : null;
		}

		[HarmonyPriority(Priority.Last)]
		static void Prefix(StoreRequest __instance, bool __runOriginal)
		{
			Begin(__runOriginal ? __instance : null);
		}

		[HarmonyPriority(Priority.First)]
		static void Postfix()
		{
			current = null;
		}

		static void Finalizer()
		{
			current = null;
		}
	}

	// A mod that adds items of its own to a delivery works out beforehand how many are missing
	// (Artisan Workshop, out of sealed packs, in a prefix with Priority.First). Around such prefixes
	// a drawer counts as it will for the game, or the two would not add up.
	internal static class RequestAheadPatch
	{
		[HarmonyPriority(Priority.First + 1)]
		static void Prefix(StoreRequest __instance)
		{
			RequestPatch.Begin(__instance);
		}
	}

	internal static class RequestAheadEndPatch
	{
		[HarmonyPriority(Priority.First - 1)]
		static void Prefix()
		{
			RequestPatch.current = null;
		}
	}

	// EmporiumEntry.GetAllOwnedItems, for a request only. A stack's units stand where the stack
	// stood, no more of them than the request asks for. Before other mods' postfixes, which add
	// what is missing.
	internal static class OwnedPatch
	{
		[HarmonyPriority(Priority.First + 1)]
		static void Postfix(ref List<GameItem> __result)
		{
			StoreRequest request = RequestPatch.current;
			if (request == null || __result == null) return;
			try
			{
				List<GameItem> units = null;
				for (int at = 0; at < __result.Count; at++)
				{
					GameItem item = __result[at];
					int times = 1;
					if (item != null && item.unitCount > 1 && item.identifier == request.requiredItem && Drawer.Inert(item))
					{
						times = Math.Max(1, Math.Min(item.unitCount, request.requiredItemCount));
						if (units == null) units = __result.GetRange(0, at);
					}
					if (units == null) continue;
					for (; times > 0; times--) units.Add(item);
				}
				if (units != null) __result = units;
			}
			catch (Exception e) { Mod.Fail("owned", e); }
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

	// StolenHelper.IsStolenItem(item): a drawer answers as what it holds. It never carries the tag
	// itself: inspections, evidence and the nightly loss of heat read tags on a container and on its
	// contents alike, so the goods would count twice and a found drawer be destroyed with all in it.
	// An answer another mod gave in place of the game's stands.
	internal static class IsStolenPatch
	{
		static void Postfix(GameItem __0, bool __runOriginal, ref bool __result)
		{
			try
			{
				if (__result || !__runOriginal || !Drawer.IsDrawer(__0)) return;
				GameItem stored = Drawer.StoredIn(__0);
				__result = stored != null && StolenHelper.IsStolenItem(stored);
			}
			catch (Exception e) { Mod.Fail("is stolen", e); }
		}
	}

	// ContrabandHelper.IsContraband(item): the same.
	internal static class IsContrabandPatch
	{
		static void Postfix(GameItem __0, bool __runOriginal, ref bool __result)
		{
			try
			{
				if (__result || !__runOriginal || !Drawer.IsDrawer(__0)) return;
				GameItem stored = Drawer.StoredIn(__0);
				__result = stored != null && ContrabandHelper.IsContraband(stored);
			}
			catch (Exception e) { Mod.Fail("is contraband", e); }
		}
	}

	// RepackagerHelper.GetTargets(tool): the stolen items beside the tool and the sides they touch
	// it with. A drawer is listed as its stack, with the drawer's sides: the heat is the stack's.
	internal static class RepackagePatch
	{
		static void Postfix(List<(GameItem item, int touchingSides)> __result)
		{
			try
			{
				if (__result == null) return;
				for (int at = 0; at < __result.Count; at++)
				{
					GameItem stored = Drawer.StoredIn(__result[at].item);
					if (stored != null) __result[at] = (stored, __result[at].touchingSides);
				}
			}
			catch (Exception e) { Mod.Fail("repackage", e); }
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

	// ExchangeBarter.FindPayment: what a trade would take from the trashcan. The game's TryAccept asks
	// it, and so does Instant Promo Refresh before it trades. The game looks for one object per item
	// asked; here a drawer's stack is listed once per unit used, and the game's Destroy of each uses up
	// one. When drawers and single items do not cover the trade, the game looks for itself, also for
	// access stored on a hacked keycard.
	internal static class ExchangePatch
	{
		static bool Prefix(ExchangeBarter __instance, ref ExchangeBarter.Payment __result)
		{
			try
			{
				List<GameItem> found = Search(__instance);
				if (found == null) return true;
				__result = new ExchangeBarter.Payment { items = found };
				return false;
			}
			catch (Exception e) { Mod.Fail("exchange", e); return true; }
		}

		// All that a trade takes from the trashcan, or null when no drawer lies there or something is
		// missing. A drawer's stack stands for as many items as it has units. A loose stack is one
		// item to the game, which then uses up all of it: it is left out.
		public static List<GameItem> Search(ExchangeBarter barter)
		{
			List<GameItem> offered = Offered();
			if (offered == null || barter.conditions == null) return null;
			Dictionary<GameItem, int> used = new Dictionary<GameItem, int>();
			List<GameItem> found = new List<GameItem>();
			foreach (BarterCondition condition in barter.conditions)
			{
				foreach (GameItem item in offered)
				{
					// A drawer's own hoppers are not on offer.
					if (HopperHelper.IsHopper(item) && Drawer.Holding(item) != null) continue;
					bool inDrawer = Drawer.Inert(item);
					if (!inDrawer && item.unitCount > 1) continue;
					used.TryGetValue(item, out int taken);
					if (taken >= (inDrawer ? item.unitCount : 1) || !condition.IsItemValid(item)) continue;
					found.Add(item);
					used[item] = taken + 1;
					break;
				}
			}
			return found.Count != 0 && found.Count == barter.conditions.Count ? found : null;
		}

		// Everything in the trashcan, or null when no drawer lies there.
		public static List<GameItem> Offered()
		{
			EmporiumEntry store = EmporiumEntry.Instance;
			if (!Drawer.enabled || store == null || store.trashcan == null) return null;
			List<GameItem> offered = GraphUtils.FindAllChildrenType<GameItem>(store.trashcan);
			return offered != null && offered.Exists(Drawer.IsDrawer) ? offered : null;
		}
	}

	// ExchangeBarter.TryAccept, which makes every trade, the night's (ExchangeManager.HandleExchange) and
	// one made at once. ExchangePatch would do for the game's own code; this is for two more things:
	// the price of one item (ValuePatch.one), and 可叠钥匙卡, which makes the trade by itself, without
	// FindPayment and counting a drawer as one item, when a stack of cards lies in the trashcan. A
	// trade that drawers can pay is made here, before it, by the game's own code (Game).
	internal static class ExchangeAcceptPatch
	{
		[HarmonyPriority(Priority.First)]
		static bool Prefix(ExchangeBarter __instance, bool __0, ref bool __result)
		{
			// The poison trade pays by the price of what it gets, whoever makes the trade.
			ValuePatch.one = Drawer.enabled;
			try
			{
				if (!Patches.Has(Patches.GAME_TRADE) || __instance.currentBarterCounter <= 0 || ExchangePatch.Search(__instance) == null) return true;
			}
			catch (Exception e) { Mod.Fail("exchange accept", e); return true; }
			__result = Game(__instance, __0);
			return false;
		}

		// Becomes the game's TryAccept as it is without patches (Patches.Copy): it asks FindPayment,
		// where ExchangePatch answers, and each Destroy of a drawer's stack uses up one unit (DestroyPatch).
		[MethodImpl(MethodImplOptions.NoInlining)]
		static bool Game(ExchangeBarter barter, bool allowCommandWildcard)
		{
			throw new NotImplementedException();
		}

		static void Finalizer()
		{
			ValuePatch.one = false;
		}
	}

	// ExchangeManager.HandleExchange, the night's trades; the trashcan is emptied right after them.
	// A drawer that gave items to a trade stays in it with the rest. Told by its count, whoever made
	// the trade. One that gave nothing goes with the trash.
	internal static class NightTradesPatch
	{
		static readonly Dictionary<GameItem, int> before = new Dictionary<GameItem, int>();
		internal static readonly HashSet<GameItem> kept = new HashSet<GameItem>();

		// Last: Item Stacking takes the stacks in the trashcan apart first.
		[HarmonyPriority(Priority.Last)]
		static void Prefix()
		{
			try
			{
				before.Clear();
				kept.Clear();
				List<GameItem> offered = ExchangePatch.Offered();
				if (offered == null) return;
				foreach (GameItem item in offered)
				{
					GameItem stored = Drawer.StoredIn(item);
					if (stored != null) before[item] = stored.unitCount;
				}
			}
			catch (Exception e) { Mod.Fail("night trades", e); }
		}

		static void Finalizer()
		{
			try
			{
				foreach (KeyValuePair<GameItem, int> drawer in before)
				{
					GameItem stored = Drawer.Gone(drawer.Key) ? null : Drawer.StoredIn(drawer.Key);
					if (stored == null || stored.unitCount >= drawer.Value) continue;
					// With all that lies in it, and what it lies in: the janitor asks about each on its own.
					kept.Add(drawer.Key);
					kept.UnionWith(GraphUtils.FindAllChildrenType<GameItem>(drawer.Key));
					GameItem trashcan = EmporiumEntry.Instance.trashcan;
					for (GameItem holder = Holder(drawer.Key); holder != null && holder != trashcan; holder = Holder(holder)) kept.Add(holder);
				}
				before.Clear();
			}
			catch (Exception e) { Mod.Fail("night trades", e); }
		}

		static GameItem Holder(GameItem item)
		{
			return item.parentInventory != null ? item.parentInventory.GetParentItem() : null;
		}
	}

	// PlayerStore.IsKeptInTrash(item), asked by ClearTrash about everything in the trashcan.
	internal static class TrashKeptPatch
	{
		static void Postfix(GameItem __0, ref bool __result)
		{
			if (!__result && __0 != null && NightTradesPatch.kept.Contains(__0)) __result = true;
		}
	}

	// PlayerStore.ClearTrash: kept for this one time.
	internal static class TrashClearedPatch
	{
		static void Finalizer()
		{
			NightTradesPatch.kept.Clear();
		}
	}

	// ---- Moving items ----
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
		static int passing;

		// First: a delivery to a drawer's grid (a hopper, a farm's overflow) is offered to where
		// the drawer sends on to (Hoppers.Onward). Then: several items leaving a drawer are set
		// down by the mod (Unpack); the game gives up after forty.
		static bool Prefix(GraphNodeStorage __0, GameItem __1, ref int __2, ref int __result)
		{
			try
			{
				GameItem item = __1;
				if (item == null || !Drawer.enabled) return true;
				Box box = Drawer.Of(__0 as GameInventory), from = Drawer.Holding(item);
				GameInventory onward = box != null && passing < 4 && from != box ? Hoppers.Onward(box, item) : null;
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
							if (left <= 0) { __result = 0; return false; }
							__2 = left;
						}
					}
					finally { passing--; }
				}
				int amount = __2 < 0 ? item.unitCount : __2;
				if (amount < 2 || box != null || from == null || __0 == null || Drawer.IsDrawer(__0 as GameItem) || HopperHelper.IsHopper(item)) return true;
				__result = Unpack.Run(__0, item, amount);
				return false;
			}
			catch (Exception e) { Mod.Fail("accept all", e); }
			return true;
		}
	}

	// HopperHelper.Link(intake, outlet) and HopperHelper.Unlink(intake). Links are cached per
	// drawer (Hoppers); a drawer that lost its last link may have no reason to stay.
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

	// GameOptionUIManager.FindPendingKeyOwner(key, option): the option that already has the key.
	internal static class SharedKeyPatch
	{
		static void Postfix(UnityEngine.KeyCode __0, string __1, Dictionary<string, UnityEngine.KeyCode> ___pendingKeys, ref string __result)
		{
			try { if (__result != null) __result = Keys.Owner(___pendingKeys, __0, __1, __result); }
			catch (Exception e) { Mod.Fail("shared key", e); }
		}
	}

	// ---- The settings window ----
	// Section names and choices are defined and stored in English, and swapped for the
	// player's language while the game builds this mod's window.

	// ModConfigWindow.Open(mod).
	internal static class SettingsPatch
	{
		public static bool ours;

		static void Prefix(LoadedMod __0)
		{
			try { ours = __0 != null && __0.Manifest != null && __0.Manifest.ID == Mod.ID; }
			catch (Exception e) { ours = false; Mod.Fail("settings", e); }
		}

		// A finalizer: runs also when the window fails to open, which a postfix would not.
		static void Finalizer()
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
