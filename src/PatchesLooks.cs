using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;

namespace ItemDrawer
{
	// ---- Looks ----
	// GameItemElement.GetTooltipBasic. While its tooltip is built the stack counts as one
	// item, so every line (the game's, other mods') is about one; the drawer adds the total.
	internal static class TooltipPatch
	{
		static void Prefix(GameItemElement __instance, out int __state)
		{
			__state = 0;
			try { if (__instance.unitCount > 1 && Drawer.Inert(__instance)) __state = Units.One(__instance); }
			catch (Exception e) { Mod.Fail("tooltip count", e); }
		}

		static void Finalizer(GameItemElement __instance, int __state)
		{
			Units.All(__instance, __state);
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
}
