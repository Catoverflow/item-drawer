using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;

namespace ItemDrawer
{
	// ---- The cartel, marketplace requests, the black market ----
	// The cartel's weekly collection: the choice in StoreClientListCartel.CreateCartelHandlerWeekly
	// counts the dream dust lying on the counters (none ends the game) and later destroys it.
	// For that one reading of the counters a drawer's stack is entered once per unit
	// (CountersPatch). One-shot: other mods read the counters too and count a stack by its amount.
	internal static class HandoverPatch
	{
		internal const string DUST = "dream_dust";
		internal static bool reading;

		// The game's customers who bear the handler's name. That name is in the language the game
		// had when they were made, so they are known by id; another mod's by the name.
		static readonly string[] HANDLERS = { "cartelIntro", "cartelSecSnitched", "cartelHandlerCheckin", "cartelHandlerWeekly" };

		// The cartel's man is at the counter. A mod that collects in its own way reads the counters
		// itself (Wild's Network Expanded: its weekly quota, supplies and purchases).
		internal static bool Handler()
		{
			StoreClientInstance client = PlayerStore.HasInstance ? PlayerStore.Instance.currentClientInstance : null;
			StoreClient blueprint = client != null ? client.GetClientBlueprint() : null;
			if (blueprint == null) return false;
			return Array.IndexOf(HANDLERS, blueprint.identifier) >= 0 || blueprint.displayName == LocHelper.GetLocalizedClientName("name_cartel_handler");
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
}
