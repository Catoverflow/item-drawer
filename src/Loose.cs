using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace ItemDrawer
{
	// The drawer blacklist: item ids that "Make drawers automatically" passes by, kept with the
	// save (the game's mod data, ids joined by ;). Switched with Toggle in a drawer's menu.
	internal static class Loose
	{
		const string LIST = "blacklist";

		static readonly HashSet<string> ids = new HashSet<string>();
		static string read;

		static HashSet<string> Ids()
		{
			string list = ModHelper.GetModData(Mod.ID, LIST, "");
			if (list != read)
			{
				read = list;
				ids.Clear();
				foreach (string id in list.Split(';'))
				{
					if (id.Length > 0) ids.Add(id);
				}
			}
			return ids;
		}

		public static bool Is(GameItem item)
		{
			return item != null && !string.IsNullOrEmpty(item.identifier) && Ids().Contains(item.identifier);
		}

		// There is something to switch for this item: the setting is on and the item is one
		// that goes in drawers.
		public static bool Switches(GameItem kind)
		{
			return Options.Make && Drawer.enabled && kind != null && !string.IsNullOrEmpty(kind.identifier) && !Drawer.IsDrawer(kind) && !HopperHelper.IsHopper(kind);
		}

		public static void Switch(GameItem kind)
		{
			if (!Switches(kind)) return;
			List<string> list = new List<string>(Ids());
			bool on = !list.Remove(kind.identifier);
			if (on) list.Add(kind.identifier);
			ModHelper.SetModData(Mod.ID, LIST, string.Join(";", list.ToArray()));
			if (StoreUIManager.Instance != null) StoreUIManager.Instance.Notify(Mod.Text(on ? "loose_on" : "loose_off", kind.name ?? kind.identifier));
		}
	}
}
