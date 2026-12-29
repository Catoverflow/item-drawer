using System;
using HarmonyLib;

namespace ItemDrawer
{
	// ---- The fridge ----
	// The fridge works on what lies in its two zones, not on what those items hold. A drawer
	// lies there when the fridge would take its item (Drawer.Enters), and the fridge does to
	// the stored item what it does to one lying loose: every unit is as cold as that one.

	// MachineFridge.MayZoneAcceptItem(item), each zone's rule: a drawer is asked about as its item.
	internal static class FridgeTakesPatch
	{
		static void Postfix(GameItem __0, ref bool __result)
		{
			try
			{
				if (__result || !Drawer.enabled) return;
				GameItem stored = Drawer.StoredIn(__0);
				if (stored != null) __result = MachineFridge.MayZoneAcceptItem(stored);
			}
			catch (Exception e) { Mod.Fail("fridge takes", e); }
		}
	}

	// MachineFridge.CoolZoneContainers(zone, targetTemp, degreesPerSecond), once a second: the
	// liquid in a stored container moves towards the zone's temperature by the same step, and
	// is marked as the game marks it, so that the room does not warm it in the same second.
	internal static class FridgeCoolsPatch
	{
		static void Postfix(GameGridInventory __0, double __1, double __2)
		{
			try
			{
				if (!Drawer.enabled || __0 == null) return;
				foreach (GameItem lying in __0.childItems)
				{
					GameItem stored = Drawer.StoredIn(lying);
					if (stored == null || !stored.IsTag(LiquidContainerHelper.LIQUID_CONTAINER_TAG) || WaterHelper.IsEmpty(stored)) continue;
					double now = stored.ReadTagDouble(ChemicalHelper.CONTAINER_TEMP_TAG);
					double next = now > __1 ? Math.Max(now - __2, __1) : Math.Min(now + __2, __1);
					if (next != now) stored.ModifyTag(ChemicalHelper.CONTAINER_TEMP_TAG, state => state.Enable().SetDouble(next), true);
					stored.EnableTag(ChemicalHelper.HEATING_TAG, true);
				}
			}
			catch (Exception e) { Mod.Fail("fridge cools", e); }
		}
	}

	// MachineHelper.TryDrawCyclePower(machine, batterySlot): a fridge that has just drawn its
	// night's power goes on to chill and freeze what lies in it. The same for stored items.
	internal static class FridgeNightPatch
	{
		static void Postfix(GameItem __0, bool __result)
		{
			try
			{
				if (!__result || !Drawer.enabled || __0 == null || !__0.IsTag(MachineFridge.FRIDGE_TAG)) return;
				GameGridInventory chill = MachineFridge.GetChillZone(__0), freeze = MachineFridge.GetFreezeZone(__0);
				if (chill != null)
				{
					foreach (GameItem lying in chill.childItems)
					{
						GameItem stored = Drawer.StoredIn(lying);
						if (stored != null && (MachineFridge.IsChillable(stored) || MachineFridge.IsSpirit(stored))) MachineFridge.ChillItem(stored);
					}
				}
				if (freeze == null) return;
				foreach (GameItem lying in freeze.childItems)
				{
					GameItem stored = Drawer.StoredIn(lying);
					if (stored == null) continue;
					if (MachineFridge.IsChillable(stored)) MachineFridge.ChillItem(stored);
					if (MachineFridge.IsFreezable(stored)) MachineFridge.FreezeItem(stored);
					else if (MachineFridge.IsSpirit(stored)) MachineFridge.IceColdItem(stored);
				}
			}
			catch (Exception e) { Mod.Fail("fridge night", e); }
		}
	}
}
