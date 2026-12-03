using System;
using System.Collections.Generic;
using UnityEngine;

// Item Drawer
//
// A hydroponics bay that makes 250 pieces of fabric a day fills any storage, and a grid with
// hundreds of items in it is slow: the game redraws every item in a grid when one is added.
// A drawer holds any number of one item in the space of one.
//
// Dropping an item on an identical one turns the two into a drawer, in place. The drawer is
// an item of its own (item_drawer) that looks like what it holds and shows the count. So no
// machine or recipe mistakes it for the item inside.
//
// Inside, the drawer has a small grid with ONE real item in it, whose unit count is the
// number stored. That is the game's own stacking, which the live game only uses in the
// barter screen: the count is drawn and saved by the game, Alt and Shift split a stack while
// dragging, hoppers count units and deliver into a stack. What the mod adds:
//
//   - the rule that says when two items are identical (Identity),
//   - a split copies the stored item instead of building a fresh one from its id,
//   - the price of the stored item counts every unit, so a drawer sells for what its
//     contents would,
//   - what is left of an item that was stacked away is destroyed,
//   - whatever destroys the stored item (a recipe, a request, a thief) uses up one unit.
//
// A drawer that is down to one item turns back into that item, an empty one disappears;
// unless it is linked to hoppers, in which case it stays and remembers its item (Kind).
//
// What is saved: the drawer, its stack and its hoppers are ordinary items in the save. The
// mod adds two tags on the drawer (what an empty drawer is for, what the contents were
// bought for). Without the mod a save's drawers lose their contents.
//
// The files:
//   Mod         start and stop
//   Patches     every change to the game's own methods, and how they are put on
//   Drawer      the item, its grid, and the tidying after every change
//   Identity    what can be stored, when two items are the same, copying
//   Kind        what an empty drawer remembers of its item
//   Bought      what the contents were bought for
//   Hoppers     the built-in hoppers and what a drawer is linked to
//   Gestures    drops, partial drags, Unload
//   Auto        the settings, and adding to and making drawers automatically
//   Showcase    a drawer in the display case
//   Tip         the tooltip
//   Backdrop    how a drawer is told from a single item: frame, background, copies, count
namespace ItemDrawer
{
	public class Mod : IMod
	{
		public const string ID = "item_drawer";

		public static ModLog log;

		static GameObject runner;
		static readonly HashSet<string> failed = new HashSet<string>();

		public void Init(ModManifest manifest)
		{
			log = new ModLog(manifest);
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
			Drawer.frozen = !safe;
			Identity.Check();
			ModHook.OnCreateTooltipLate += Tip.Add;
			ModHook.OnHandlingNightlyServicesLate += Drawer.LookOver;
			ModHook.OnWakingUpLate += Drawer.LookOver;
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
			Drawer.frozen = true;
			Patches.Off();
			ModHook.OnModItemDirectoryInit -= Register;
			ModHook.OnCreateTooltipLate -= Tip.Add;
			ModHook.OnHandlingNightlyServicesLate -= Drawer.LookOver;
			ModHook.OnWakingUpLate -= Drawer.LookOver;
			if (runner != null) UnityEngine.Object.Destroy(runner);
			runner = null;
		}

		static void Register(ModItemDirectory directory)
		{
			directory.Add(Drawer.ITEM, Drawer.Create);
		}

		public static string Text(string key, params object[] args)
		{
			return ModHelper.GetLocalized(ID, key, args ?? new object[0]);
		}

		// A fault in the mod's own code, somewhere the game must carry on regardless. Written
		// to the log once per place: these sit on paths that run every frame.
		public static void Fail(string where, Exception e)
		{
			if (failed.Add(where) && log != null) log.Error(where + ": " + e);
		}
	}

	// Cleans up once the move that caused the mess is over.
	internal sealed class Runner : MonoBehaviour
	{
		void LateUpdate()
		{
			try { Drawer.Tidy(); }
			catch (Exception e) { Mod.Fail("tidy", e); }
		}
	}
}
