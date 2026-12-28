using System;

namespace ItemDrawer
{
	// ---- Other mods' own code ----
	// Only where a mod reads an item's state without asking the game, so that no patch on the
	// game reaches it. Found by name when that mod is there; a name that is gone costs the
	// convenience and nothing else.

	// Visible Item Durability, DurabilityData.IsSupported(item) and TryRead(item, out data): an
	// item's wear, read from its tags, which a drawer lacks. Asked about a drawer it is asked
	// about the item the drawer shows, and greys the drawer's picture as it would that item's.
	internal static class WearPatch
	{
		static void Prefix(ref GameItem __0)
		{
			try
			{
				if (__0 == null || __0.identifier != Drawer.ITEM || !Drawer.enabled) return;
				Box box = Drawer.Of(__0);
				// Not a heap (Thrown): that picture is the drawer's own make.
				GameItem shown = box != null && box.heap == null ? Drawer.Shown(box) : null;
				if (shown != null) __0 = shown;
			}
			catch (Exception e) { Mod.Fail("wear", e); }
		}
	}

	// Visible Item Durability, DurabilityAppearance.LateUpdate: where it puts the greyed
	// picture on an item, some time after the redraw. The copies behind a drawer's picture
	// are copies of the one shown: laid out again.
	internal static class WornPatch
	{
		static void Postfix(GameItemElement ___item)
		{
			try
			{
				if (___item != null && ___item.identifier == Drawer.ITEM && !___item.IsDestroyed() && Drawer.enabled) Backdrop.Draw(___item);
			}
			catch (Exception e) { Mod.Fail("worn", e); }
		}
	}
}
