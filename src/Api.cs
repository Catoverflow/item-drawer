using System;

namespace ItemDrawer
{
	// What another mod may ask a drawer, through ModHelper.Lookup("item_drawer", key). Plain
	// delegates over the game's types, so the asking mod needs no reference to this one. The
	// keys and the two signatures are a promise: anything new gets a key of its own.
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

		// take(drawer, amount): see Drawer.Take.
		static readonly Func<GameItem, int, GameItem> take = (drawer, amount) =>
		{
			try { return Drawer.Take(drawer, amount); }
			catch (Exception e) { Mod.Fail("api take", e); return null; }
		};

		public static void On()
		{
			try
			{
				ModHelper.Expose(Mod.ID, "stored", stored);
				ModHelper.Expose(Mod.ID, "take", take);
			}
			catch (Exception e) { Mod.log.Warning("Not available in this game version: what other mods may ask a drawer (" + e.GetBaseException().Message + ")."); }
		}

		public static void Off()
		{
			try
			{
				ModHelper.Expose(Mod.ID, "stored", null);
				ModHelper.Expose(Mod.ID, "take", null);
			}
			catch (Exception) { }
		}
	}
}
