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

		static bool Ours(string option)
		{
			return option == ModHelper.GameOptionId(Mod.ID, ONE) || option == ModHelper.GameOptionId(Mod.ID, HALF);
		}

		static bool QuickMove(string option)
		{
			return option == GameOptionRegistry.KeyBindOptionId(KeyBindHelper.QUICK_MOVE_INVENTORY) ||
				option == GameOptionRegistry.KeyBindOptionId(KeyBindHelper.QUICK_MOVE_SHOWCASE) ||
				option == GameOptionRegistry.KeyBindOptionId(KeyBindHelper.QUICK_MOVE_STORAGE);
		}

		// The option that keeps another from having this key, or null. A key for a click with it and one
		// for a drag may be the same, as Alt and Shift are in the game.
		public static string Owner(Dictionary<string, KeyCode> keys, KeyCode key, string option)
		{
			foreach (KeyValuePair<string, KeyCode> pair in keys)
			{
				if (pair.Value != key || pair.Key == option) continue;
				if (Ours(pair.Key) && QuickMove(option) || QuickMove(pair.Key) && Ours(option)) continue;
				return pair.Key;
			}
			return null;
		}
	}
}
