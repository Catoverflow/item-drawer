using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;

namespace ItemDrawer
{
	// GameOptionUIManager.FindPendingKeyOwner(key, option): the option that already has the key.
	internal static class SharedKeyPatch
	{
		static void Postfix(UnityEngine.KeyCode __0, string __1, Dictionary<string, UnityEngine.KeyCode> ___pendingKeys, ref string __result)
		{
			try { if (__result != null) __result = Keys.Owner(___pendingKeys, __0, __1, __result); }
			catch (Exception e) { Mod.Fail("shared key", e); }
		}
	}

	// ---- The settings window ----
	// Section names and choices are defined and stored in English, and swapped for the
	// player's language while the game builds this mod's window.

	// ModConfigWindow.Open(mod).
	internal static class SettingsPatch
	{
		public static bool ours;

		static void Prefix(LoadedMod __0)
		{
			try { ours = __0 != null && __0.Manifest != null && __0.Manifest.ID == Mod.ID; }
			catch (Exception e) { ours = false; Mod.Fail("settings", e); }
		}

		// A finalizer: runs also when the window fails to open, which a postfix would not.
		static void Finalizer()
		{
			ours = false;
		}
	}

	// CustomUIBuilder.AddHeader(text, id). A section's header has the id "section_" + its name.
	internal static class SettingsHeaderPatch
	{
		static void Prefix(ref string __0, string __1)
		{
			try { if (SettingsPatch.ours && __1 != null && __1 == "section_" + __0) __0 = Options.Section(__0); }
			catch (Exception e) { Mod.Fail("settings", e); }
		}
	}

	// CustomUIBuilder.AddDropdown(options, initialIndex, onChanged, id). The game reads the
	// player's pick back by its place in the list, so only the words change.
	internal static class SettingsChoicesPatch
	{
		static void Prefix(ref IList<string> __0, string __3)
		{
			try
			{
				if (!SettingsPatch.ours || __0 == null || !Options.Chosen(__3)) return;
				List<string> shown = new List<string>(__0.Count);
				foreach (string choice in __0) shown.Add(Options.Shown(choice));
				__0 = shown;
			}
			catch (Exception e) { Mod.Fail("settings", e); }
		}
	}
}
