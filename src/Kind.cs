using System;
using System.Collections.Generic;
using System.Text;

namespace ItemDrawer
{
	// What an empty drawer holds: enough of the item it was made for to recognise the next one.
	//
	// While there is a stored item, that item is the reference. When the last one leaves a
	// linked drawer, nothing of it is left in the game's item tree (on purpose: an item lying
	// in an empty drawer would be found by everything that looks for items, and sold or used).
	// So the item is written down in a tag of the drawer, and an empty drawer builds a
	// stand-in from that when it has to compare. The stand-in belongs to no inventory, is
	// never shown and never saved.
	//
	// The tag's text, every part as "length:text" ("-1:" for none):
	//   version 2: "2", the item's id, the number of fields, each field's name and value
	//              (the names are Identity's), then the types, tags and modifiers as below;
	//   version 1: "1", the id, the seven fields of V1 in that order without names, then:
	//   the number of types and each type; the number of tags and for each its name and its
	//   seven values; the modifiers as Identity.Features writes them.
	internal static class Kind
	{
		public const string TAG = "ITEM_DRAWER_KIND_STRING";

		static readonly string[] V1 = { "name", "shortDescription", "flavorText", "unitValue", "unitBaseValue", "lateUnitValue", "backupUnitValue" };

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
			Write(box.drawer.state, data);
			if (box.drawer.modifiedState != box.drawer.state) Write(box.drawer.modifiedState, data);
			box.templateBad = null;
		}

		static void Write(TagSystem tags, string data)
		{
			TagState tag = tags.GetTag(TAG);
			tag.Enable();
			tag.valueString = data;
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
			Put(to, "2");
			Put(to, item.identifier);
			List<string> names = new List<string>(Identity.Names());
			Put(to, names.Count.ToString(Identity.plain));
			foreach (string name in names)
			{
				Put(to, name);
				Put(to, Identity.Read(item, name));
			}
			int types = item.itemTypes != null ? item.itemTypes.Count : 0;
			Put(to, types.ToString(Identity.plain));
			for (int i = 0; i < types; i++) Put(to, item.itemTypes[i]);
			List<KeyValuePair<string, TagState>> tags = new List<KeyValuePair<string, TagState>>();
			foreach (KeyValuePair<string, TagState> pair in item.state.dict)
			{
				TagState tag = pair.Value;
				if (tag == null || pair.Key == Bought.TAG) continue;
				if (tag.valueEnabled || tag.valueInt != 0 || tag.valueLong != 0L || tag.valueFloat != 0f || tag.valueDouble != 0.0 || tag.valueBool || !string.IsNullOrEmpty(tag.GetString())) tags.Add(pair);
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
			if (version != "1" && version != "2") throw new FormatException("version " + version);
			GameItem item = DirectoryMaster.Item(Take(data, ref at));
			try
			{
				if (version == "1")
				{
					foreach (string name in V1) Identity.Write(item, name, Take(data, ref at));
				}
				else
				{
					int fields = Number(data, ref at);
					for (int i = 0; i < fields; i++)
					{
						string name = Take(data, ref at);
						Identity.Write(item, name, Take(data, ref at));
					}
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
				// The drawer has the item's own shape and sprite.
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
