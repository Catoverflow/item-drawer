using System;
using System.Collections.Generic;
using HarmonyLib;

namespace ItemDrawer
{
	// What hovering over a drawer shows: the stored item's own tooltip (two drawers of berries
	// look alike and differ in what the tooltip says), then the drawer's lines. An empty drawer
	// has no item to ask and shows its own.
	internal static class Tip
	{
		// The game builds an item's tooltip in a private method. Looked up at the first use and
		// inside For's guard: if a game version has renamed it, the drawer shows its own tooltip.
		static Func<GameItemElement, RichTextBuilder> basic;
		static bool looked;

		// The drawer's tooltip, or null for the game's own.
		public static RichTextBuilder For(Box box)
		{
			try
			{
				GameItemElement stored = Drawer.Stored(box) as GameItemElement;
				if (stored == null) return null;
				if (!looked)
				{
					looked = true;
					basic = (Func<GameItemElement, RichTextBuilder>)Delegate.CreateDelegate(typeof(Func<GameItemElement, RichTextBuilder>), AccessTools.Method(typeof(GameItemElement), "GetTooltipBasic"));
				}
				if (basic == null) return null;
				RichTextBuilder builder = basic(stored);
				if (builder == null) return null;
				Lines(builder, box);
				ContainerHelper.CreateContainerTooltip(builder, box.drawer);
				return builder;
			}
			catch (Exception e)
			{
				Mod.Fail("tooltip", e);
				return null;
			}
		}

		// The hook every tooltip passes through: the drawer's own tooltip gets the lines when it
		// is the one that will be shown, which is when the drawer is empty.
		public static void Add(RichTextBuilder builder, GameItem item)
		{
			try
			{
				Box box = Drawer.Of(item);
				if (builder == null) return;
				if (box == null)
				{
					// A loose item on the blacklist says so.
					if (Loose.Switches(item) && Loose.Is(item) && Drawer.Holding(item) == null) builder.AddLine(Mod.Text("loose_tip"), true, RenderHandler.ColorPalette.LightCyan);
					return;
				}
				if (basic != null && Drawer.Stored(box) != null) return;
				Lines(builder, box);
			}
			catch (Exception e)
			{
				Mod.Fail("tooltip lines", e);
			}
		}

		// The count is on the drawer's picture. Here: what all of it is worth (the item's own
		// lines above are for one), and one line for each built-in hopper that is linked.
		static void Lines(RichTextBuilder builder, Box box)
		{
			List<string> lines = new List<string>();
			if (Drawer.frozen) lines.Add(Mod.Text("drawer_frozen"));
			if (box.count > 1 && Drawer.enabled) lines.Add(Mod.Text("drawer_total", box.drawer.GetCurrentValue(false, true, true, false, 0L)));
			GameItem outlet = Hoppers.Target(box);
			if (outlet != null) lines.Add(Link(box.intake, outlet.GetDisplayName(true)));
			List<GameItem> feeders = Hoppers.Feeders(box);
			if (feeders.Count > 0) lines.Add(Link(box.outlet, string.Join(", ", feeders.ConvertAll(feeder => feeder.GetDisplayName(true)).ToArray())));
			if (Loose.Switches(Kind.Of(box)) && Loose.Is(Kind.Of(box))) lines.Add(Mod.Text("loose_tip"));
			if (lines.Count == 0) return;
			builder.AddLine(" ");
			foreach (string line in lines) builder.AddLine(line, true, RenderHandler.ColorPalette.LightCyan);
		}

		static string Link(GameItem hopper, string labels)
		{
			return Mod.Text("drawer_link", hopper.name, LocHelper.GetLocalizedMechanic("mech_hopper_linked_to", labels));
		}
	}
}
