using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;

namespace ItemDrawer
{
	// ---- One item dropped on another (see Gestures) ----
	// GameItem.MayTarget(targetItem). Last, so a use another mod offers for the drop wins.
	internal static class MayTargetPatch
	{
		[HarmonyPriority(Priority.Last)]
		static void Postfix(GameItem __instance, GameItem __0, ref bool __result)
		{
			try
			{
				if (Gestures.Loose) return;
				bool inert = Drawer.Inert(__instance) || Drawer.Inert(__0);
				// A nested query must neither start another gesture search nor overwrite the
				// outer query's remembered answer. Keep the existing inert-item restriction.
				if (!inert && TargetQueries.Contains(__instance, __0)) return;
				bool yes = !inert && !__result && Gestures.Wants(__instance, __0);
				Gestures.Ask(__instance, __0, yes);
				if (inert || yes) __result = yes;
			}
			catch (Exception e) { Mod.Fail("may target", e); }
		}
	}

	// GameItem.CanTarget(targetItem). Last, as MayTargetPatch.
	internal static class CanTargetPatch
	{
		[HarmonyPriority(Priority.Last)]
		static void Postfix(GameItem __instance, GameItem __0, ref bool __result)
		{
			try
			{
				if (Gestures.Loose) return;
				if (Drawer.Inert(__instance) || Drawer.Inert(__0)) __result = false;
				else if (!__result && !TargetQueries.Contains(__instance, __0) && Gestures.Asked(__instance, __0)) __result = true;
			}
			catch (Exception e) { Mod.Fail("can target", e); }
		}
	}

	// GameItem.Target(targetItem).
	internal static class TargetPatch
	{
		static bool Prefix(GameItem __instance, GameItem __0)
		{
			try
			{
				if (Gestures.Mine(__instance, __0)) Gestures.Use(__instance, __0);
				else if (Gestures.Bottles(__instance, __0)) Gestures.Make(__instance, __0);
				else
				{
					// The game's own use of one hopper on another links them.
					if (HopperHelper.IsHopper(__instance) && HopperHelper.IsHopper(__0)) Hoppers.Relinked();
					return true;
				}
				return false;
			}
			catch (Exception e) { Mod.Fail("target", e); return false; }
		}
	}

	// GraphUtils.EmporiumTryAdd(node, item). What the game makes of an item it puts where that
	// item lay (a gun where its frame was). Of a stored item that is the drawer's grid, which
	// takes only its kind: the new item goes next to the drawer, not to the store's back room.
	internal static class BenchPatch
	{
		static void Prefix(ref GraphNodeStorage __0, GameItem __1)
		{
			try
			{
				GameInventory grid = __0 as GameInventory;
				Box box = grid != null && __1 != null && Drawer.enabled ? Drawer.Of(grid) : null;
				if (box == null || Drawer.Gone(box.drawer) || box.drawer.parentInventory == null || HopperHelper.IsHopper(__1) || Drawer.Fits(box, __1)) return;
				__0 = box.drawer.parentInventory;
			}
			catch (Exception e) { Mod.Fail("bench", e); }
		}
	}

	// MachineDnaManipulator.GetIncompatibleDragTarget(dragged, hoveredItem, hoveredInventory, out reason).
	// The game asks this for the red text by the mouse over a target that refuses the drag.
	internal static class WhyPatch
	{
		static void Postfix(GameItem __0, GameItem __1, ref string __3, ref GameItem __result)
		{
			try
			{
				if (__result != null || __1 == null) return;
				string why = Identity.WhyNot(__0, __1);
				if (why == null) return;
				__result = __1;
				__3 = why;
			}
			catch (Exception e) { Mod.Fail("why", e); }
		}
	}

	// RichTextGenerator.UseItemOnOtherItem(source, target, slot, canInsert, builder): the text by
	// the mouse over an item the dragged one can be used on. The reason of WhyPatch is not shown
	// then (one bottle over another: the game offers to pour), so it goes on a line below; as
	// does the word that a pair of partly filled bottles is poured and not stacked.
	internal static class HintPatch
	{
		static void Postfix(GameItem __0, GameItem __1, RichTextBuilder __4, ref RichText __result)
		{
			try
			{
				if (__4 == null || __0 == null || __1 == null) return;
				string why = Identity.WhyNot(__0, __1, true) ?? (Gestures.Poured(__0, __1) ? Mod.Text("why_pour") : null);
				if (why == null) return;
				__4.NextLine();
				__4.Add(Mod.Text("why_not", why), RenderHandler.ColorPalette.LightRed);
				__result = __4.Build();
			}
			catch (Exception e) { Mod.Fail("hint", e); }
		}
	}

	// ---- Part of a stack on the mouse (see Gestures) ----
	// ItemMouseDragHandler.EndDrag(cancelled). Setting the dragged amount to nothing leaves the
	// game's own drop with nothing to place.
	internal static class DropPatch
	{
		// __state: the drawer whose window the dragged item was taken from.
		static void Prefix(bool __0, GameItemElement ___currentItem, ref GameItem ___lastItem, ref GameInventory ___lastInventory, ref int ___currentRemove, out Box __state)
		{
			__state = null;
			try
			{
				bool cancelled = __0;
				__state = Drawer.Inert(___currentItem) ? Drawer.Holding(___currentItem) : null;
				// A drawer dragged with a key held: part of its contents goes, the drawer does not.
				bool partial = Gestures.partialOf != null && Gestures.partialOf == ___currentItem;
				Gestures.partialOf = null;
				if (partial)
				{
					Gestures.Dropped(___currentItem, ___lastItem, ___lastInventory, cancelled);
					___currentRemove = 0;
					___lastItem = null;
					___lastInventory = null;
					return;
				}
				if (cancelled || ___lastItem != null || ___lastInventory == null || !GeneralHelper.MayPlayerInsertInto(___lastInventory)) return;
				// A drawer on a grid that takes its contents but not the drawer; or several stored units.
				if (Drawer.IsDrawer(___currentItem) ? Gestures.Feed(___currentItem, ___lastInventory) : Gestures.Drop(___currentItem, ___currentRemove, ___lastInventory)) ___currentRemove = 0;
			}
			catch (Exception e) { Mod.Fail("drop", e); }
		}

		// The game brings the window dropped on to the front, which buries a drawer's small
		// window lying over it: put it back on top.
		static void Postfix(Box __state)
		{
			try
			{
				if (__state == null || __state.window == null || Drawer.Gone(__state.drawer)) return;
				if (__state.window.IsVisible()) __state.window.ToFront();
			}
			catch (Exception e) { Mod.Fail("front", e); }
		}
	}

	// ItemMultiSelectHandler.EndGroupDrag. The game drops the selected items one by one. On an item
	// they go through Target as a single drawer does; on an open grid that takes what is in the
	// drawers but not the drawers, the game leaves them where they were, and they are unpacked here.
	internal static class GroupDropPatch
	{
		internal sealed class Drop
		{
			public GameInventory target;
			public readonly List<KeyValuePair<GameItem, GameInventory>> drawers = new List<KeyValuePair<GameItem, GameInventory>>();
		}

		// Where the game will drop, found as it does: the drop itself changes what is under the mouse.
		static void Prefix(List<GameItemElement> ___selectedItems, bool ___precisePlacementActive, out Drop __state)
		{
			__state = null;
			try
			{
				// Shift or a turned selection: set down as it lies, or not at all.
				if (___precisePlacementActive || !___selectedItems.Exists(Drawer.IsDrawer)) return;
				GameItem under = RenderHandler.RaycastElement<GameItem>(UnityEngine.Input.mousePosition);
				if (under != null && !___selectedItems.Exists(item => item == under)) return;
				GameInventory target = RenderHandler.RaycastFindParentElement<GameInventory>(UnityEngine.Input.mousePosition) ?? MachineryTabs.FindDropInventoryAt(UnityEngine.Input.mousePosition);
				if (target == null || !GeneralHelper.MayPlayerInsertInto(target)) return;
				Drop drop = new Drop { target = target };
				foreach (GameItemElement item in ___selectedItems)
				{
					if (item.parentInventory != null && item.parentInventory != target && Gestures.Feeds(item, target))
						drop.drawers.Add(new KeyValuePair<GameItem, GameInventory>(item, item.parentInventory));
				}
				if (drop.drawers.Count > 0) __state = drop;
			}
			catch (Exception e) { Mod.Fail("group drop", e); }
		}

		static void Postfix(Drop __state)
		{
			if (__state == null) return;
			foreach (KeyValuePair<GameItem, GameInventory> drawer in __state.drawers)
			{
				try
				{
					// Moved by the drop after all, or by another mod.
					if (Drawer.Gone(drawer.Key) || drawer.Key.parentInventory != drawer.Value) continue;
					Gestures.Feed(drawer.Key, __state.target);
				}
				catch (Exception e) { Mod.Fail("group drop", e); }
			}
		}
	}

	// ItemMultiSelectHandler.UpdateDropTarget: green for such a grid, as for one that takes an item itself.
	internal static class GroupHoverPatch
	{
		internal struct Before { public GameInventory grid; public bool precise; }

		static void Prefix(GameInventory ___hoverInventory, bool ___precisePlacementActive, out Before __state)
		{
			__state = new Before { grid = ___hoverInventory, precise = ___precisePlacementActive };
		}

		static void Postfix(List<GameItemElement> ___selectedItems, GameInventory ___hoverInventory, bool ___precisePlacementActive, List<TreeNodeRender> ___hoverInventoryNodes, Before __state)
		{
			try
			{
				// The game colours a grid once, when the mouse comes to it.
				if (___hoverInventory == null || ___precisePlacementActive || (___hoverInventory == __state.grid && !__state.precise)) return;
				if (!GeneralHelper.MayPlayerInsertInto(___hoverInventory)) return;
				if (!___selectedItems.Exists(item => item.parentInventory != ___hoverInventory && Gestures.Feeds(item, ___hoverInventory))) return;
				List<TreeNodeRender> nodes = ___hoverInventory.HighlightWholeInventory(RenderHandler.BackgroundColor.Green);
				if (nodes != null) ___hoverInventoryNodes.AddRange(nodes);
			}
			catch (Exception e) { Mod.Fail("group hover", e); }
		}
	}

	// ItemMouseDragHandler.StartDrag.
	internal static class PickPatch
	{
		static void Postfix(GameItemElement ___currentItem, bool ___isDragging)
		{
			try
			{
				if (___isDragging) Gestures.Picked(___currentItem);
				else Gestures.partialOf = null;
			}
			catch (Exception e) { Mod.Fail("pick", e); }
		}
	}

	// GameItemElement.UpdateFakeReal. The two counts while part of a drawer is on the mouse.
	internal static class PartialCountPatch
	{
		static void Postfix(GameItemElement __instance, TreeNodeRender ___stackCountText, TreeNodeRender ___stackCountTextBackground, TreeNodeRender ___fakeStackCountText, TreeNodeRender ___fakeStackCountTextBackground)
		{
			try
			{
				if (Gestures.partialOf != __instance || Gestures.partialCount < 1) return;
				Box box = Drawer.Of(__instance);
				if (box == null) return;
				__instance.ToggleBackground(true);
				string stays = Math.Max(0, box.count - Gestures.partialCount).ToString(), goes = Gestures.partialCount.ToString();
				Set(___stackCountText, stays);
				Set(___stackCountTextBackground, stays);
				Set(___fakeStackCountText, goes);
				Set(___fakeStackCountTextBackground, goes);
			}
			catch (Exception e) { Mod.Fail("counts", e); }
		}

		static void Set(TreeNodeRender node, string text)
		{
			if (node == null || node.text == null) return;
			node.text.text = text;
			node.text.enabled = true;
		}
	}
}
