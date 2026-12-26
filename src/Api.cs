using System;
using System.Diagnostics;

namespace ItemDrawer
{
	// What another mod may ask a drawer, through ModHelper.Lookup("item_drawer", key). Plain
	// delegates over the game's types, so the asking mod needs no reference to this one. A key
	// and its signature never change: anything new gets a key of its own, and a key that is
	// replaced warns in the log for some versions before it goes.
	internal static class Api
	{
		// stored(drawer): the item a drawer holds, whose unitCount is how many; null for
		// anything that is not a drawer and for an empty one.
		static readonly Func<GameItem, GameItem> stored = drawer =>
		{
			try
			{
				GameItem item = Drawer.Gone(drawer) ? null : Drawer.StoredIn(drawer);
				return item != null && item.unitCount > 0 ? item : null;
			}
			catch (Exception e) { Mod.Fail("api stored", e); return null; }
		};

		// withdraw(drawer, amount): what Drawer.Take gives, and whether the drawer is still a
		// drawer in the next frame if nothing else changes it (Drawer.Remains).
		static readonly Func<GameItem, int, (GameItem item, bool stays)> withdraw = (drawer, amount) =>
		{
			try
			{
				GameItem item = Drawer.Take(drawer, amount);
				return (item, Drawer.Remains(drawer));
			}
			catch (Exception e) { Mod.Fail("api withdraw", e); return (null, false); }
		};

		// deposit(drawer, item): what Drawer.Put does.
		static readonly Func<GameItem, GameItem, bool> deposit = (drawer, item) =>
		{
			try { return Drawer.Put(drawer, item); }
			catch (Exception e) { Mod.Fail("api deposit", e); return false; }
		};

		// take(drawer, amount): withdraw without the answer. Deprecated since 0.9.13.
		static readonly Func<GameItem, int, GameItem> take = (drawer, amount) =>
		{
			Deprecated("take", "withdraw");
			try { return Drawer.Take(drawer, amount); }
			catch (Exception e) { Mod.Fail("api take", e); return null; }
		};

		// Once a session, with the line of the stack that called: the log says which mod it was.
		static bool warned;

		static void Deprecated(string key, string instead)
		{
			if (warned) return;
			warned = true;
			string caller = "";
			try
			{
				// Skips this method and the delegate; Mono may add a wrapper line for the call.
				foreach (string line in new StackTrace(2, false).ToString().Split('\n'))
				{
					string at = line.Trim();
					if (at.Length == 0 || at.StartsWith("at (wrapper", StringComparison.Ordinal)) continue;
					caller = " (called " + at + ")";
					break;
				}
			}
			catch (Exception) { }
			Mod.log.Warning("The API key \"" + key + "\" is deprecated and will be removed in a later version: use \"" + instead + "\"" + caller + ".");
		}

		public static void On()
		{
			try
			{
				ModHelper.Expose(Mod.ID, "stored", stored);
				ModHelper.Expose(Mod.ID, "withdraw", withdraw);
				ModHelper.Expose(Mod.ID, "deposit", deposit);
				ModHelper.Expose(Mod.ID, "take", take);
			}
			catch (Exception e) { Mod.log.Warning("Not available in this game version: what other mods may ask a drawer (" + e.GetBaseException().Message + ")."); }
		}

		public static void Off()
		{
			try
			{
				ModHelper.Expose(Mod.ID, "stored", null);
				ModHelper.Expose(Mod.ID, "withdraw", null);
				ModHelper.Expose(Mod.ID, "deposit", null);
				ModHelper.Expose(Mod.ID, "take", null);
			}
			catch (Exception) { }
		}
	}
}
