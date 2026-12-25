using System;
using System.Collections.Generic;
using UnityEngine;

namespace ItemDrawer
{
	// The two keys for dragging part of a drawer. Each is one of a list in the mod's settings or, with
	// the first choice there, any key: it then has a line among the game's own key bindings (Options).
	internal static class Keys
	{
		// The choices as stored (English); shown translated (Options.Shown).
		public const string GAME = "Game options", ALT = "Alt", SHIFT = "Shift", CTRL = "Ctrl";
		static readonly string[] CHOICES = { GAME, ALT, SHIFT, CTRL, "A", "C", "D", "G", "T", "V", "W", "X", "Z" };

		sealed class Key
		{
			public string option, label;   // its line in the game's options
			public KeyCode standard, bound;
			public ConfigEntry<string> choice;

			public bool InGame { get { return choice != null && choice.Value == GAME; } }

			public KeyCode Code
			{
				get
				{
					string name = choice == null ? null : choice.Value;
					if (name == GAME) return bound;
					if (name == ALT) return KeyCode.LeftAlt;
					if (name == SHIFT) return KeyCode.LeftShift;
					if (name == CTRL) return KeyCode.LeftControl;
					// A value that is not on offer (the file edited by hand) counts as the standard key.
					return Array.IndexOf(CHOICES, name) >= 0 ? KeyCode.A + (name[0] - 'A') : standard;
				}
			}
		}

		const string FILE = "keys.txt";
		static readonly Key one = new Key { option = "take_one", label = "opt_key_one", standard = KeyCode.LeftAlt, bound = KeyCode.LeftAlt };
		static readonly Key half = new Key { option = "take_half", label = "opt_key_half", standard = KeyCode.LeftShift, bound = KeyCode.LeftShift };
		static bool on;

		public static void Define(ModConfig config)
		{
			try { Load(); }
			catch (Exception e) { Mod.Fail("keys", e); }
			one.choice = config.Define("KeyOne", ALT, "Drawer", () => Mod.Text("cfg_key_one"), CHOICES, () => Mod.Text("cfg_key_tip"));
			half.choice = config.Define("KeyHalf", SHIFT, "Drawer", () => Mod.Text("cfg_key_half"), CHOICES, () => Mod.Text("cfg_key_tip"));
			one.choice.OnChanged += _ => Show();
			half.choice.OnChanged += _ => Show();
		}

		public static void On() { on = true; Show(); }
		public static void Off() { on = false; Show(); }

		// Whether a drawer key has a line in the game's options.
		public static bool InGame { get { return one.InGame || half.InGame; } }

		// The lines in the game's options as the settings have it, and the patch they need.
		static void Show()
		{
			try
			{
				ModHelper.RemoveGameOptions(Mod.ID);
				if (!on) return;
				if (InGame) GameOptionRegistry.EnsureVanilla();   // else the key page would come before the game's others
				Add(one);
				Add(half);
				Patches.Sync();
			}
			catch (Exception e) { Mod.Fail("keys", e); }
		}

		static void Add(Key key)
		{
			if (key.InGame) ModHelper.AddGameOptionKeyBind(Mod.ID, ModHelper.OPTION_SECTION_KEYBIND, key.option, () => Mod.Text(key.label), () => key.bound, code => Bind(key, code));
		}

		// They are held down now: the one for a single item, the one for half.
		public static bool OneHeld { get { return Held(one.Code, half.Code); } }
		public static bool HalfHeld { get { return Held(half.Code, one.Code); } }

		// Left Alt, Shift or Ctrl stands for the right one too, unless that is the other key.
		static bool Held(KeyCode key, KeyCode other)
		{
			if (Input.GetKey(key)) return true;
			KeyCode right = key == KeyCode.LeftAlt ? KeyCode.RightAlt : key == KeyCode.LeftShift ? KeyCode.RightShift : key == KeyCode.LeftControl ? KeyCode.RightControl : KeyCode.None;
			return right != KeyCode.None && right != other && Input.GetKey(right);
		}

		// The game sets every key when any option is applied.
		static void Bind(Key key, KeyCode code)
		{
			if (code == KeyCode.None || code == key.bound) return;
			key.bound = code;
			ModHelper.WriteModDataFileText(Mod.ID, FILE, one.bound + "\n" + half.bound + "\n");
		}

		static void Load()
		{
			string text = ModHelper.ReadModDataFileText(Mod.ID, FILE);
			if (text == null) return;
			string[] lines = text.Split('\n');
			KeyCode code;
			if (lines.Length > 0 && Enum.TryParse(lines[0].Trim(), out code) && code != KeyCode.None) one.bound = code;
			if (lines.Length > 1 && Enum.TryParse(lines[1].Trim(), out code) && code != KeyCode.None) half.bound = code;
		}

		// What the game found to have this key already, or null, when the player gives it to an option. The game
		// looks for this only here: a key set twice does both. So a drawer key only must not be the other one.
		public static string Owner(Dictionary<string, KeyCode> keys, KeyCode key, string option, string found)
		{
			string first = ModHelper.GameOptionId(Mod.ID, one.option), second = ModHelper.GameOptionId(Mod.ID, half.option);
			if (option != first && option != second) return found == first || found == second ? null : found;
			string other = option == first ? second : first;
			KeyCode taken;
			return keys.TryGetValue(other, out taken) && taken == key ? other : null;
		}
	}
}
