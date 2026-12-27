using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;

namespace ItemDrawer
{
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
					if (stored.IsTag(ContrabandHelper.CONTRABAND_ITEM_TAG)) { __result = true; return; }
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
					if (stored.IsTag(StolenHelper.STOLEN_TAG) && RNG.Roll(StolenHelper.GetFoundChance(stored)))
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
}
