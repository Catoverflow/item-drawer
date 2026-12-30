using System;
using System.Collections.Generic;

namespace ItemDrawer
{
	// What another mod may ask a drawer, through ModHelper.Lookup("item_drawer", key). Plain
	// delegates over the game's types, so the asking mod needs no reference to this one. A key
	// and its signature never change: anything new gets a key of its own, and a key that is
	// replaced warns in the log for some versions before it goes (take: 0.9.13 to 0.9.27).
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

		// tag(mod, tag, rule): the calling mod (its id) says what a tag it writes on items means
		// for stacking; see Rules. rule is one of "allow", "ignore", "only_sum", "only_average",
		// "only_lowest", "only_highest", "reject". False if it was not taken: the log says why.
		static readonly Func<string, string, string, bool> tag = (mod, name, rule) =>
		{
			try { return Rules.Declare(mod, name, rule); }
			catch (Exception e) { Mod.Fail("api tag", e); return false; }
		};

		// Sent on the channel "item_drawer:ready" once the keys above can be looked up: a mod
		// that loads before this one listens for it and declares then.
		const string READY = "ready";

		// For Pa的全面性能优化包：模组兼容, by its contract "pa-optimizer-compat.v1". Its
		// "tidy-idle-skip" keeps Drawer.Tidy from running in a frame with nothing to do, and reads
		// this mod's private fields to tell. Tidy does nothing in such a frame by itself: declared
		// here as merged, so the add-on leaves Tidy alone.
		const string PA = "pa-optimizer-compat.v1";

		static Dictionary<string, object> Pa()
		{
			return new Dictionary<string, object>
			{
				{ "version", 1 },
				{ "revision", Mod.version },
				{ "mergedOptimizations", new string[] { "tidy-idle-skip" } },
			};
		}

		public static void On()
		{
			try
			{
				ModHelper.Expose(Mod.ID, "stored", stored);
				ModHelper.Expose(Mod.ID, "withdraw", withdraw);
				ModHelper.Expose(Mod.ID, "deposit", deposit);
				ModHelper.Expose(Mod.ID, "tag", tag);
				ModHelper.Expose(Mod.ID, PA, Pa());
				Ready();
			}
			catch (Exception e) { Mod.log.Warning("Not available in this game version: what other mods may ask a drawer (" + e.GetBaseException().Message + ")."); }
		}

		// On its own: a game version without the message bus still gets the keys.
		[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
		static void Ready()
		{
			ModHelper.SendMessage(Mod.ID, READY, null);
		}

		public static void Off()
		{
			try
			{
				ModHelper.Expose(Mod.ID, "stored", null);
				ModHelper.Expose(Mod.ID, "withdraw", null);
				ModHelper.Expose(Mod.ID, "deposit", null);
				ModHelper.Expose(Mod.ID, "tag", null);
				ModHelper.Expose(Mod.ID, PA, null);
			}
			catch (Exception) { }
		}
	}
}
