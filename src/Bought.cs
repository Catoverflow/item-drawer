using System;

namespace ItemDrawer
{
	// What the contents were bought for.
	//
	// The game notes on an item what the player paid for it, shows that in the tooltip and
	// uses it for the profit statistics when the item is sold. Items that differ only in that
	// note share a drawer. The drawer keeps the sum (its own tag, and the game's tag on the
	// drawer, so selling the drawer books the right profit), the stored item carries the
	// average, and so does every item taken out.
	internal static class Bought
	{
		public const string TAG = PlayerStore.BOUGHT_PRICE_TAG;
		public const string TOTAL = "ITEM_DRAWER_BOUGHT_LONG";

		// What one of this item was bought for.
		public static int Of(GameItem item)
		{
			TagState tag;
			return (item.state.dict.TryGetValue(TAG, out tag) && tag != null && tag.valueEnabled) ? tag.valueInt : 0;
		}

		// The drawer's sum goes up or down by this much.
		public static void Add(Box box, long amount)
		{
			if (!box.boughtRead)
			{
				box.boughtRead = true;
				TagState tag;
				if (box.drawer.state.dict.TryGetValue(TOTAL, out tag) && tag != null) box.bought = tag.valueLong;
			}
			box.bought += amount;

			GameItem stored = null;
			int kinds = 0, count = 0;
			foreach (GameItem item in box.grid.childItems)
			{
				if (HopperHelper.IsHopper(item)) continue;
				stored = item;
				kinds++;
				count += item.unitCount;
			}
			if (count < 1 || box.bought < 0L) box.bought = 0L;
			Note(box.drawer, TOTAL, box.bought, true);
			Note(box.drawer, TAG, Math.Min(box.bought, int.MaxValue), false);
			// With a second stack waiting to be folded in, each still carries its own price.
			if (kinds == 1 && count > 0) Note(stored, TAG, (long)Math.Round((double)box.bought / count), false);
		}

		// Written straight into the tags: a validated write would redraw the grid around the item.
		static void Note(GameItem item, string name, long value, bool wide)
		{
			if (value == 0L && !item.state.dict.ContainsKey(name)) return;
			Note(item.state, name, value, wide);
			if (item.modifiedState != item.state) Note(item.modifiedState, name, value, wide);
		}

		static void Note(TagSystem tags, string name, long value, bool wide)
		{
			TagState tag = tags.GetTag(name);
			tag.Enable();
			if (wide) tag.SetLong(value);
			else tag.SetInt((int)value);
		}
	}
}
