using System;
using System.Collections.Generic;
using UnityEngine;

// Item Drawer: a drawer is an item of its own (item_drawer) whose grid holds ONE real item,
// and that item's unitCount is the amount stored. Saved as ordinary items plus a tag on the
// drawer (Kind.TAG).
//
// Mod: start and stop. Patches: the list of every change to the game's methods; the changes
// themselves are in Patches*.cs, by what they are for. Drawer: the item, its grid, the tidying.
// Identity: what can be stored, sameness, copying. Rules: what each tag means for stacking,
// the drawer's own list and what other mods declare. Units: what may differ within a stack.
// Kind: what an empty drawer remembers. Hoppers: built-in hoppers and
// links; Routes: what a linked hopper would send on. Gestures: drops, partial drags, Unload;
// Unpack: emptying a drawer into a container; Still: redraws held back meanwhile;
// TargetQueries: no question to the game asked twice in one call. Options: the settings; Keys:
// the two drag keys. Auto: automatic placing; Loose: its blacklist. Handed: stacks another
// mod's collection takes whole. Api: what other mods may ask. Showcase: the display case.
// Tip: the tooltip. Backdrop, Pile, Thrown, Look: how a drawer is drawn.
namespace ItemDrawer
{
	public class Mod : IMod
	{
		public const string ID = "item_drawer";

		public static ModLog log;
		public static string version = "";

		static GameObject runner;
		static readonly HashSet<string> failed = new HashSet<string>();

		public void Init(ModManifest manifest)
		{
			log = new ModLog(manifest);
			version = manifest.ModVersion ?? "";
			Options.Init();
		}

		public void OnEnable()
		{
			// The item first, and whatever happens after: a save's drawers must load.
			ModHook.OnModItemDirectoryInit += Register;
			bool safe = false;
			try { safe = Patches.On(); }
			catch (Exception e) { log.Error("patches: " + e); }
			Drawer.enabled = safe;
			Keys.On();
			Identity.Check();
			ModHook.OnCreateTooltipLate += Tip.Add;
			ModHook.OnHandlingNightlyServicesLate += Drawer.LookOver;
			ModHook.OnWakingUpLate += Drawer.LookOver;
			// Mods loaded after this one are there by now: the patches on their code (Patches.Other).
			ModHook.OnGameLoadedInit += Patches.Sync;
			Api.On();
			if (runner == null)
			{
				runner = new GameObject("ItemDrawer");
				UnityEngine.Object.DontDestroyOnLoad(runner);
				runner.AddComponent<Runner>();
			}
		}

		public void OnDisable()
		{
			// Switched off while a game is running: the drawers there keep what they hold.
			Drawer.enabled = false;
			Keys.Off();
			Patches.Off();
			Api.Off();
			ModHook.OnModItemDirectoryInit -= Register;
			ModHook.OnCreateTooltipLate -= Tip.Add;
			ModHook.OnHandlingNightlyServicesLate -= Drawer.LookOver;
			ModHook.OnWakingUpLate -= Drawer.LookOver;
			ModHook.OnGameLoadedInit -= Patches.Sync;
			if (runner != null) UnityEngine.Object.Destroy(runner);
			runner = null;
		}

		static void Register(ModItemDirectory directory)
		{
			directory.Add(Drawer.ITEM, Drawer.Create);
			Patches.Sync();
		}

		public static string Text(string key, params object[] args)
		{
			return ModHelper.GetLocalized(ID, key, args ?? new object[0]);
		}

		// A fault in the mod's own code, somewhere the game must carry on regardless. Written
		// to the log once per place and kind of fault: these sit on paths that run every frame.
		public static void Fail(string where, Exception e)
		{
			if (failed.Add(where + " " + e.GetType().Name) && log != null) log.Error(where + ": " + e);
		}
	}

	// Cleans up once the move that caused the mess is over.
	internal sealed class Runner : MonoBehaviour
	{
		void LateUpdate()
		{
			// Several arrivals in one frame (a batch of products): their grids are redrawn once.
			int arrivals = Auto.Waiting;
			if (arrivals < Auto.SEVERAL)
			{
				try { Drawer.Tidy(); }
				catch (Exception e) { Mod.Fail("tidy", e); }
				return;
			}
			System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
			Auto.timer.Reset();
			long tidied = 0;
			Still.Begin();
			try { Drawer.Tidy(); }
			catch (Exception e) { Mod.Fail("tidy", e); }
			finally
			{
				tidied = watch.ElapsedMilliseconds;
				Still.End();
			}
			if (arrivals >= 20) Mod.log.Log(arrivals + " arrivals placed in " + watch.ElapsedMilliseconds + " ms (placing " + Auto.timer.ElapsedMilliseconds
				+ ", drawers settled and sent on " + (tidied - Auto.timer.ElapsedMilliseconds) + ", redrawn " + (watch.ElapsedMilliseconds - tidied) + ")");
		}
	}
}
