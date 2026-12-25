using System;
using System.Collections.Generic;
using UnityEngine;

namespace ItemDrawer
{
	// The two keys for dragging part of a drawer. The player sets them where the game's own keys
	// are set: Options, Key Bindings.
	internal static class Keys
	{
		const string ONE = "take_one", HALF = "take_half", FILE = "keys.txt";
		static KeyCode one = KeyCode.LeftAlt, half = KeyCode.LeftShift;

		public static void Init()
		{
			try { Load(); }
			catch (Exception e) { Mod.Fail("keys", e); }
			// Before the game's own options are there, the first to add one decides the order of the pages.
			GameOptionRegistry.EnsureVanilla();
			ModHelper.AddGameOptionKeyBind(Mod.ID, ModHelper.OPTION_SECTION_KEYBIND, ONE, () => Mod.Text("cfg_key_one"), () => one, key => Set(ref one, key));
			ModHelper.AddGameOptionKeyBind(Mod.ID, ModHelper.OPTION_SECTION_KEYBIND, HALF, () => Mod.Text("cfg_key_half"), () => half, key => Set(ref half, key));
		}

		// They are held down now: the one for a single item, the one for half.
		public static bool OneHeld { get { return Held(one, half); } }
		public static bool HalfHeld { get { return Held(half, one); } }

		// Left Alt, Shift or Ctrl stands for the right one too, unless that is the other key.
		static bool Held(KeyCode key, KeyCode other)
		{
			if (Input.GetKey(key)) return true;
			KeyCode right = key == KeyCode.LeftAlt ? KeyCode.RightAlt : key == KeyCode.LeftShift ? KeyCode.RightShift : key == KeyCode.LeftControl ? KeyCode.RightControl : KeyCode.None;
			return right != KeyCode.None && right != other && Input.GetKey(right);
		}

		// The game sets every key when any option is applied.
		static void Set(ref KeyCode key, KeyCode value)
		{
			if (value == KeyCode.None || value == key) return;
			key = value;
			ModHelper.WriteModDataFileText(Mod.ID, FILE, one + "\n" + half + "\n");
		}

		static void Load()
		{
			string text = ModHelper.ReadModDataFileText(Mod.ID, FILE);
			if (text == null) return;
			string[] lines = text.Split('\n');
			KeyCode key;
			if (lines.Length > 0 && Enum.TryParse(lines[0].Trim(), out key) && key != KeyCode.None) one = key;
			if (lines.Length > 1 && Enum.TryParse(lines[1].Trim(), out key) && key != KeyCode.None) half = key;
		}

		// What the game found to have this key already, or null, when the player gives it to an option. The game
		// looks for this only here: a key set twice does both. So a drawer key only must not be the other one.
		public static string Owner(Dictionary<string, KeyCode> keys, KeyCode key, string option, string found)
		{
			string first = ModHelper.GameOptionId(Mod.ID, ONE), second = ModHelper.GameOptionId(Mod.ID, HALF);
			if (option != first && option != second) return found == first || found == second ? null : found;
			string other = option == first ? second : first;
			KeyCode taken;
			return keys.TryGetValue(other, out taken) && taken == key ? other : null;
		}
	}
}
