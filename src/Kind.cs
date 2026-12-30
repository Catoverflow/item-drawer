using System;
using System.Collections.Generic;
using System.Text;

namespace ItemDrawer
{
	// What an empty drawer remembers of its item: written down in a tag of the drawer, and a
	// stand-in item is built from that to compare with. The stand-in lies nowhere and is never
	// saved. The tag's text, every part as "length:text" ("-1:" for none): version, id, fields
	// (version 2: their number, then name and value each; version 1: the seven of V1), types,
	// tags with their seven values, modifiers as Identity.Features writes them. Version 3 is
	// version 2 for a container that had items in it: which, is not written (Contents.Open).
	internal static class Kind
	{
		public const string TAG = "ITEM_DRAWER_KIND_STRING";

		static readonly string[] V1 = { "name", "shortDescription", "flavorText", "unitValue", "unitBaseValue", "lateUnitValue", "backupUnitValue" };

		// The item a drawer is for: the one it holds, or the one it remembers while it is empty.
		public static GameItem Of(Box box)
		{
			return Drawer.Stored(box) ?? Template(box);
		}

		public static bool Known(Box box)
		{
			return !string.IsNullOrEmpty(Read(box.drawer));
		}

		static string Read(GameItem drawer)
		{
			TagState tag;
			return (drawer.state.dict.TryGetValue(TAG, out tag) && tag != null) ? tag.GetString() : null;
		}

		// again: write it down anew, as the item is now.
		public static void Remember(Box box, GameItem item, bool again = false)
		{
			if (!again && Known(box)) return;
			string data = Pack(item);
			Identity.SetTag(box.drawer, TAG, tag => { tag.Enable(); tag.valueString = data; });
			box.templateBad = null;
		}

		public static GameItem Template(Box box)
		{
			if (box.template != null && !Drawer.Gone(box.template)) return box.template;
			box.template = null;
			string data = Read(box.drawer);
			// One that could not be read is not tried again: until something is stored, the
			// drawer takes whatever comes first.
			if (string.IsNullOrEmpty(data) || data == box.templateBad) return null;
			try
			{
				box.template = Unpack(data, box.drawer);
			}
			catch (Exception e)
			{
				box.templateBad = data;
				Mod.log.Error("An empty drawer's remembered item could not be read: " + e);
			}
			return box.template;
		}

		public static void Forget(Box box)
		{
			if (box.template != null && !Drawer.Gone(box.template)) box.template.Destroy();
			box.template = null;
		}

		static void Put(StringBuilder to, string value)
		{
			if (value == null) to.Append("-1:");
			else to.Append(value.Length).Append(':').Append(value);
		}

		static string Take(string data, ref int at)
		{
			int colon = data.IndexOf(':', at);
			int length = int.Parse(data.Substring(at, colon - at), Identity.plain);
			at = colon + 1;
			if (length < 0) return null;
			string value = data.Substring(at, length);
			at += length;
			return value;
		}

		static int Number(string data, ref int at)
		{
			return int.Parse(Take(data, ref at), Identity.plain);
		}

		static string Pack(GameItem item)
		{
			StringBuilder to = new StringBuilder();
			Put(to, Contents.Any(item) ? "3" : "2");
			Put(to, item.identifier);
			List<KeyValuePair<string, string>> values = new List<KeyValuePair<string, string>>(Identity.Values(item));
			Put(to, values.Count.ToString(Identity.plain));
			foreach (KeyValuePair<string, string> value in values)
			{
				Put(to, value.Key);
				Put(to, value.Value);
			}
			int types = item.itemTypes != null ? item.itemTypes.Count : 0;
			Put(to, types.ToString(Identity.plain));
			for (int i = 0; i < types; i++) Put(to, item.itemTypes[i]);
			List<KeyValuePair<string, TagState>> tags = new List<KeyValuePair<string, TagState>>();
			Rules.Scope scope = Rules.For(item);
			foreach (KeyValuePair<string, TagState> pair in item.state.dict)
			{
				bool value;
				if (Identity.Counts(scope, pair.Key, pair.Value, out value)) tags.Add(pair);
			}
			Put(to, tags.Count.ToString(Identity.plain));
			foreach (KeyValuePair<string, TagState> pair in tags)
			{
				TagState tag = pair.Value;
				Put(to, pair.Key);
				Put(to, tag.valueEnabled ? "1" : "0");
				Put(to, tag.valueInt.ToString(Identity.plain));
				Put(to, tag.valueLong.ToString(Identity.plain));
				Put(to, tag.valueFloat.ToString("R", Identity.plain));
				Put(to, tag.valueDouble.ToString("R", Identity.plain));
				Put(to, tag.valueBool ? "1" : "0");
				Put(to, tag.GetString());
			}
			Put(to, Identity.Features(item));
			return to.ToString();
		}

		static GameItem Unpack(string data, GameItem drawer)
		{
			int at = 0;
			string version = Take(data, ref at);
			if (version != "1" && version != "2" && version != "3") throw new FormatException("version " + version);
			GameItem item = DirectoryMaster.Item(Take(data, ref at));
			try
			{
				// Version 1 has no field names: the fields of V1, in that order.
				int fields = version == "1" ? V1.Length : Number(data, ref at);
				for (int i = 0; i < fields; i++)
				{
					string name = version == "1" ? V1[i] : Take(data, ref at);
					Identity.Write(item, name, Take(data, ref at));
				}
				int types = Number(data, ref at);
				item.itemTypes = new List<string>();
				for (int i = 0; i < types; i++) item.itemTypes.Add(Take(data, ref at));
				TagSystem state = new TagSystem();
				int tags = Number(data, ref at);
				for (int i = 0; i < tags; i++)
				{
					TagState tag = state.GetTag(Take(data, ref at));
					tag.valueEnabled = Take(data, ref at) == "1";
					tag.valueInt = int.Parse(Take(data, ref at), Identity.plain);
					tag.valueLong = long.Parse(Take(data, ref at), Identity.plain);
					tag.valueFloat = float.Parse(Take(data, ref at), Identity.plain);
					tag.valueDouble = double.Parse(Take(data, ref at), Identity.plain);
					tag.valueBool = Take(data, ref at) == "1";
					tag.valueString = Take(data, ref at);
				}
				item.state = state;
				item.modifiedState = state.Clone();
				if (at < data.Length) Identity.StandsFor(item, Take(data, ref at));
				// What the factory put into a container is not what the drawer's had.
				Contents.Clear(item);
				if (version == "3") Contents.Open(item);
				// The drawer has the item's own shape and sprite. (Whether the sprite is a mod's,
				// the item knows from its factory: see Identity.Look.)
				item.shape = drawer.shape.Clone();
				item.modifiedShape = drawer.shape.Clone();
				if (item.spritePath != drawer.spritePath || item.spriteAtlasPath != drawer.spriteAtlasPath) item.SetSprite(drawer.spriteAtlasPath, drawer.spritePath);
				Identity.Loaded(item);
				GameItemElement element = item as GameItemElement;
				if (element != null && element.handler != null) element.handler.gameObject.SetActive(false);
				return item;
			}
			catch (Exception)
			{
				item.Destroy();
				throw;
			}
		}
	}
}
