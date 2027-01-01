using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace ItemDrawer
{
	// The mod's settings.
	internal static class Options
	{
		static ConfigEntry<bool> make, join, direct, whole, filled, machines, ghost, egg;
		static ConfigEntry<string> frame, ground, cap;

		// The stack limit's choices: 8 to 1024, or none.
		public const string MAX = "MAX";

		// Frame and background values as stored (English); shown translated (Shown, Section).
		// VANILLA: a value older versions stored.
		public const string BOX = "3D frame", FLAT = "Flat frame", CORNERS = "Corners", NONE = "None";
		public const string LIGHT = "Light", DARK = "Dark", INVERTED = "Inverted";
		const string VANILLA = "Vanilla";

		public static void Init()
		{
			ModConfig config = ModConfig.For(Mod.ID);
			make = config.Define("AutoMake", false, "Drawer", () => Mod.Text("cfg_auto_make"), () => Mod.Text("cfg_auto_make_tip"), false);
			join = config.Define("AutoJoin", false, "Drawer", () => Mod.Text("cfg_auto_join"), () => Mod.Text("cfg_auto_join_tip"), false);
			direct = config.Define("DirectSplit", true, "Drawer", () => Mod.Text("cfg_direct"), () => Mod.Text("cfg_direct_tip"), false);
			Keys.Define(config);
			cap = config.Define("Cap", MAX, "Drawer", () => Mod.Text("cfg_cap"), new[] { "8", "16", "32", "64", "128", "256", "512", "1024", MAX });
			whole = config.Define("Variety", false, "Drawer", () => Mod.Text("cfg_variety"), () => Mod.Text("cfg_variety_tip"), false);
			filled = config.Define("Filled", false, "Experimental", () => Mod.Text("cfg_filled"), () => Mod.Text("cfg_filled_tip"), false);
			machines = config.Define("Machines", false, "Experimental", () => Mod.Text("cfg_machines"), () => Mod.Text("cfg_machines_tip"), false);
			frame = config.Define("Frame", CORNERS, "Appearance", () => Mod.Text("cfg_frame"), new[] { BOX, FLAT, CORNERS, NONE });
			ground = config.Define("Background", LIGHT, "Appearance", () => Mod.Text("cfg_ground"), new[] { NONE, LIGHT, DARK, INVERTED });
			ghost = config.Define("Ghost", true, "Appearance", () => Mod.Text("cfg_ghost"));
			// Not explained anywhere, and named the same in every language (see Thrown).
			egg = config.Define("Egg", false, "Appearance", () => "I am ERROR");
			Carry(config);
			make.OnChanged += _ => Patches.Sync();
			join.OnChanged += _ => Patches.Sync();
			filled.OnChanged += _ => Patches.Sync();
			// Which drawers are full depends on it (Drawer.Brim).
			cap.OnChanged += _ => Drawer.LookOver();
			frame.OnChanged += _ => Drawer.Redraw();
			ground.OnChanged += _ => Drawer.Redraw();
			ghost.OnChanged += _ => Drawer.Redraw();
			egg.OnChanged += _ => Drawer.Redraw();
		}

		// Up to 0.8.2 the copies were a choice named "Item": a saved VANILLA becomes an unticked box.
		static void Carry(ModConfig config)
		{
			try
			{
				Dictionary<string, string> stored = AccessTools.Field(typeof(ModConfig), "rawValues").GetValue(config) as Dictionary<string, string>;
				string old;
				if (stored != null && !stored.ContainsKey("Ghost") && stored.TryGetValue("Item", out old) && old == VANILLA) ghost.Set(false);
			}
			catch (Exception)
			{
				// The game keeps its settings some other way now: the tick box starts ticked.
			}
		}

		// The settings whose choices are translated on the screen.
		public static bool Chosen(string key)
		{
			return key == "Frame" || key == "Background" || key == "Cap" || key == "KeyOne" || key == "KeyHalf";
		}

		// A stored choice in the player's language.
		static readonly Dictionary<string, string> shown = new Dictionary<string, string> { { BOX, "opt_box" }, { FLAT, "opt_flat" }, { CORNERS, "opt_corners" },
			{ NONE, "opt_none" }, { LIGHT, "opt_light" }, { DARK, "opt_dark" }, { INVERTED, "opt_inverted" }, { MAX, "opt_max" },
			{ Keys.GAME, "opt_game" }, { Keys.SHIFT, "opt_shift" }, { Keys.CTRL, "opt_ctrl" } };

		public static string Shown(string choice)
		{
			string key;
			return choice != null && shown.TryGetValue(choice, out key) ? Mod.Text(key) : choice;
		}

		// A section's name in the player's language.
		public static string Section(string section)
		{
			return section == "Drawer" ? Mod.Text("cfg_section_drawer") : section == "Experimental" ? Mod.Text("cfg_section_experimental") : section == "Appearance" ? Mod.Text("cfg_section_appearance") : section;
		}

		// An item that arrives next to an identical loose one makes a drawer with it.
		public static bool Make { get { return make != null && make.Value; } }

		// An item that arrives in a container which has a drawer of its kind goes into it.
		public static bool Join { get { return Make || (join != null && join.Value); } }

		// How many items a drawer takes. One that already holds more keeps them and takes no more.
		public static int Cap
		{
			get
			{
				int limit;
				return cap != null && int.TryParse(cap.Value, out limit) && limit >= 2 ? limit : int.MaxValue;
			}
		}

		// The frame: BOX, FLAT, CORNERS or NONE.
		public static string Frame { get { return frame == null ? CORNERS : frame.Value == BOX || frame.Value == FLAT || frame.Value == NONE ? frame.Value : frame.Value == VANILLA ? NONE : CORNERS; } }

		// The background: LIGHT, DARK, INVERTED or NONE.
		public static string Ground { get { return ground != null && (ground.Value == DARK || ground.Value == INVERTED || ground.Value == NONE) ? ground.Value : LIGHT; } }

		// Copies of the item show behind it.
		public static bool Ghost { get { return ghost == null || ghost.Value; } }

		// The item and its copies lie as if thrown in (see Thrown).
		public static bool Egg { get { return egg != null && egg.Value; } }

		// Two keys work on a drawer itself, without opening it.
		public static bool Direct { get { return direct == null || direct.Value; } }

		// A customer who buys no item twice takes a drawer of several all the same.
		public static bool Whole { get { return whole != null && whole.Value; } }

		// Experimental: some containers are stored with what is in them (see Identity.Refusal).
		public static bool Filled { get { return filled != null && filled.Value; } }

		// Experimental: drawers are made inside machines (see Machines.Seats).
		public static bool InMachines { get { return machines != null && machines.Value; } }
	}
}
