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
	// Pa's compat add-on compares the code of ten patch methods with what it knows (tools/Pa.cs
	// names them): changing one switches its fast path for drawers off until it is updated.
	internal static class Patches
	{
		const string ID = "item_drawer.patches";

		// One change to one method of the game. error: why it could not be put on, after Apply.
		public sealed class Entry
		{
			public string key, what, error;
			public bool core;
			public bool other;                  // on another mod's method: nothing is missing while that mod is not there
			internal Func<MethodBase> target;   // the game's method; null if this game version has none
			internal Type patch;                // the class below that holds the change
			internal string[] parts;            // which of Prefix, Postfix and Finalizer it has for this method
			internal Func<bool> when;           // a setting it is for: on only while this holds (Sync); null: always on
			internal bool guard;                // only keeps a stack whole: stays on while drawers are frozen
			internal string copy;               // not a change: this method of the class becomes the game's own code for the target
		}

		// Keys that are asked about elsewhere (Has).
		public const string PICTURE = "picture", DROP = "drop", DELIVERY = "request delivery", GAME_TRADE = "exchange game", TAKE_OUT = "take out";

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

		// A change to another mod's own method: put on once that mod is loaded (Sync).
		static void Other(string key, string what, Func<MethodBase> target, Type patch, params string[] parts)
		{
			entries.Add(new Entry { other = true, key = key, what = what, target = target, patch = patch, parts = parts, when = () => target() != null });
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
			// Only with filled containers in drawers: a patch on this method makes Pa's optimizer leave its chemistry as it is.
			Soft("react", "a stored bottle's own reactions counting for every bottle in its drawer", () => AccessTools.Method(typeof(ChemicalHelper), nameof(ChemicalHelper.HandleTemperatureReaction)), typeof(ReactPatch), "Prefix", "Postfix");
			When(() => Options.Filled);
			Soft("fridge takes", "a drawer going into a fridge that takes its item", () => AccessTools.Method(typeof(MachineFridge), nameof(MachineFridge.MayZoneAcceptItem)), typeof(FridgeTakesPatch), "Postfix");
			Soft("fridge cools", "a fridge cooling the liquid in a drawer's containers", () => AccessTools.Method(typeof(MachineFridge), "CoolZoneContainers"), typeof(FridgeCoolsPatch), "Postfix");
			Soft("fridge night", "a fridge chilling and freezing what is in a drawer", () => AccessTools.Method(typeof(MachineHelper), nameof(MachineHelper.TryDrawCyclePower)), typeof(FridgeNightPatch), "Postfix");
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
			Soft("spill", "making a drawer of what overflows into the store before the store is full", () => AccessTools.Method(typeof(GraphUtils), nameof(GraphUtils.EmporiumTryAdd), new[] { typeof(GraphNodeStorage), typeof(GameItem) }), typeof(SpillPatch), "Postfix");
			When(() => Options.Make);
			Soft(TAKE_OUT, "an item taken out of a pack joining a drawer at once", () => AccessTools.Method(typeof(MaterialCompactorHelper), nameof(MaterialCompactorHelper.TakeOneOut)), typeof(TakeOutPatch), "Prefix", "Finalizer");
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
			Soft("bench", "putting what is made of a stored item next to its drawer", () => AccessTools.Method(typeof(GraphUtils), nameof(GraphUtils.EmporiumTryAdd), new[] { typeof(GraphNodeStorage), typeof(GameItem) }), typeof(BenchPatch), "Prefix");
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
			Soft("hint", "the reason under an offered use", () => AccessTools.Method(typeof(RichTextGenerator), nameof(RichTextGenerator.UseItemOnOtherItem)), typeof(HintPatch), "Postfix");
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

			// Other mods that read an item's state themselves. Each name written out in full: the game's
			// mod scanner refuses a lookup whose name it cannot read.
			Other("wear", "Visible Item Durability greying a drawer's picture", () => AccessTools.Method("ItemDurabilityBars.DurabilityData:IsSupported"), typeof(WearPatch), "Prefix");
			Other("wear read", "Visible Item Durability greying a drawer's picture", () => AccessTools.Method("ItemDurabilityBars.DurabilityData:TryRead"), typeof(WearPatch), "Prefix");
			Other("worn", "the copies behind a drawer's greyed picture", () => AccessTools.Method("ItemDurabilityBars.DurabilityAppearance:LateUpdate"), typeof(WornPatch), "Postfix");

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
			List<Entry> tried = new List<Entry>();
			foreach (Entry entry in entries)
			{
				if (entry.other && entry.target() == null) continue;
				Put(entry, with);
				tried.Add(entry);
			}
			return tried;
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
}
