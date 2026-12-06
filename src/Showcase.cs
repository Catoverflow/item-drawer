using System.Collections.Generic;

namespace ItemDrawer
{
	// A drawer in the display case takes on its item's types (the list and the tags of the same
	// names), so that it draws customers as that many of the item. Anywhere else it has none.
	internal static class Showcase
	{
		// The drawer has been set down in this inventory (null: taken out of one).
		public static void Follow(Box box, GameInventory where)
		{
			GameItem drawer = box.drawer;
			EmporiumEntry store = EmporiumEntry.Instance;
			GameItem stored = (Drawer.enabled && where != null && store != null && where == store.showcaseElement) ? Drawer.Stored(box) : null;
			List<string> wanted = stored != null ? stored.itemTypes : null;
			if (drawer.itemTypes == null) drawer.itemTypes = new List<string>();
			foreach (string type in drawer.itemTypes)
			{
				if (wanted == null || !wanted.Contains(type)) Mark(drawer, type, false);
			}
			drawer.itemTypes.Clear();
			if (wanted == null) return;
			foreach (string type in wanted)
			{
				drawer.itemTypes.Add(type);
				Mark(drawer, type, true);
			}
		}

		static void Mark(GameItem item, string tag, bool on)
		{
			if (!on && !item.state.dict.ContainsKey(tag)) return;
			Identity.SetTag(item, tag, state => state.SetEnabled(on));
		}

		// The stored items of the drawers that lie in the display case: security looks at what
		// is on display, and contraband or stolen goods in a displayed drawer are on display.
		public static IEnumerable<GameItem> Stored()
		{
			EmporiumEntry store = EmporiumEntry.Instance;
			if (!Drawer.enabled || store == null || store.showcaseElement == null) yield break;
			foreach (GameItem item in store.showcaseElement.childItems)
			{
				GameItem stored = Drawer.StoredIn(item);
				if (stored != null) yield return stored;
			}
		}
	}
}
