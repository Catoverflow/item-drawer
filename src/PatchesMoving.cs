using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;

namespace ItemDrawer
{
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

	// GraphUtils.EmporiumTryAdd(node, item): something new set down in the store. See Auto.Early.
	internal static class SpillPatch
	{
		static void Postfix(GameItem __1)
		{
			try { if (__1 != null && !SaveManager.IsDecoding) Auto.Early(__1); }
			catch (Exception e) { Mod.Fail("spill", e); }
		}
	}

	// MaterialCompactorHelper.TakeOneOut(compacted): one item out of a pack. The game lowers the
	// pack's count only if the new item lies somewhere afterwards; taken into a drawer it lies
	// nowhere, and the pack gave it for nothing. During the call drawers take in nothing new
	// (Auto.Takes). Without this patch they never do.
	internal static class TakeOutPatch
	{
		static void Prefix()
		{
			Auto.placing = true;
		}

		static void Finalizer()
		{
			Auto.placing = false;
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

	// HopperHelper.RefreshLink(): the open hopper window shows its link again, as after its Unlink
	// button. HopperHelper.Link and Unlink themselves are left alone: a patch on either makes
	// Pa's optimizer give up its index of outlets.
	internal static class LinkShownPatch
	{
		static void Postfix()
		{
			try { Hoppers.Relinked(); }
			catch (Exception e) { Mod.Fail("link shown", e); }
		}
	}
}
