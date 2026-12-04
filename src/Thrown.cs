using System;
using UnityEngine;

namespace ItemDrawer
{
	// The setting "I am ERROR": the item and its copies lie as if they had been thrown in,
	// each at an angle and a place of its own, fixed for the drawer, anywhere at all; and
	// whatever sticks out of the drawer's cells on one side comes back in on the other, so
	// a bottle lying across a drawer one cell wide goes round it several times.
	//
	// It is done to the picture and to nothing else. The heap is worked out once, pixel by
	// pixel, into a picture exactly as large as the drawer's cells, and that picture is what
	// the drawer shows in place of its item's (PicturePatch hands it to the game where the
	// game asks for the drawer's sprite). So the game turns it, mirrors it, hides it while it
	// is dragged and finds the mouse on it like any item's picture, and no node of the game's
	// is touched. The copies are in the heap already: Pile leaves such a picture alone.
	//
	// Not for a picture whose pixels cannot be read: that drawer stays as it is.
	internal static class Thrown
	{
		const float SPREAD = 0.25f;   // how far from the middle of the cells a thing may lie, in blocks of cells, each way
		const int FINE = 2;           // pixels of the heap to a pixel of the game's art

		// How many things a drawer's heap shows: the item, and its copies if those are on.
		public static int Things(Box box)
		{
			return 1 + (Options.Ghost ? Mathf.Clamp(box.count - 1, 0, 2) : 0);
		}

		// The drawer's picture is not the one its settings and its count ask for.
		public static bool Stale(Box box)
		{
			return (Options.Egg ? Things(box) : 0) != box.heapOf;
		}

		// This sprite is the drawer's heap.
		public static bool Shown(Box box, Sprite sprite)
		{
			return box.heap != null && sprite == box.heap;
		}

		// The heap for a drawer whose item has this picture, or null where there is to be
		// none. own: the drawer's own sprite, which is as large as its cells.
		public static Sprite Of(Box box, GameItem drawer, Sprite picture, Sprite own)
		{
			int things = Options.Egg && picture != null && own != null ? Things(box) : 0;
			box.heapOf = Options.Egg ? Things(box) : 0;
			if (things == 0)
			{
				Drop(box);
				return null;
			}
			if (box.heap != null && box.heapFrom == picture && box.heapThings == things) return box.heap;
			Drop(box);
			try
			{
				Rect part = picture.rect, cells = own.rect;
				int wide = (int)part.width, high = (int)part.height, across = (int)cells.width, along = (int)cells.height;
				if (wide < 1 || high < 1 || across < 1 || along < 1 || !picture.texture.isReadable) return null;
				Color[] source = picture.texture.GetPixels((int)part.x, (int)part.y, wide, high);
				// A picture of another size than the cells (see Backdrop.Fit) is drawn as large as fits them.
				float per = Mathf.Max((float)wide / across, (float)high / along);
				Vector2 middle = Vector2.Scale(Look.Of(picture).solid.center, new Vector2(wide, high));
				int seed = drawer.uniqueId;
				float[] angles = new float[things];
				Vector2[] places = new Vector2[things];
				for (int thing = 0; thing < things; thing++)
				{
					angles[thing] = (Pile.Hash(seed, 20 + thing) % 3600u) / 10f;
					places[thing] = new Vector2((0.5f + ((Pile.Hash(seed, 30 + thing) % 2001u) / 1000f - 1f) * SPREAD) * across, (0.5f + ((Pile.Hash(seed, 40 + thing) % 2001u) / 1000f - 1f) * SPREAD) * along);
				}
				// Only where the drawer has a cell: an item need not be a rectangle.
				GridShape shape = drawer.shape;
				int columns = Mathf.Max(1, shape.width), rows = Mathf.Max(1, shape.height);
				bool[] cell = new bool[columns * rows];
				for (int y = 0; y < rows; y++)
				{
					for (int x = 0; x < columns; x++) cell[y * columns + x] = shape.GetLocal(x, y) != 0;
				}
				Color[] heap = Cast(source, wide, high, middle, per, across, along, FINE, angles, places, cell, columns, rows);
				Texture2D texture = new Texture2D(across * FINE, along * FINE, TextureFormat.RGBA32, false);
				texture.filterMode = FilterMode.Point;
				texture.wrapMode = TextureWrapMode.Clamp;
				texture.SetPixels(heap);
				texture.Apply(false, false);
				box.heap = Sprite.Create(texture, new Rect(0f, 0f, across * FINE, along * FINE), new Vector2(0.5f, 0.5f), own.pixelsPerUnit * FINE);
				box.heapFrom = picture;
				box.heapThings = things;
				return box.heap;
			}
			catch (Exception e)
			{
				Mod.Fail("heap", e);
				Drop(box);
				return null;
			}
		}

		// The heap's picture is made by the mod and is the mod's to throw away.
		public static void Drop(Box box)
		{
			if (box.heap != null)
			{
				Texture2D texture = box.heap.texture;
				UnityEngine.Object.Destroy(box.heap);
				if (texture != null) UnityEngine.Object.Destroy(texture);
			}
			box.heap = null;
			box.heapFrom = null;
			box.heapThings = 0;
		}

		// The heap's pixels: arithmetic on numbers, run without the game by tools/Lay.cs.
		//
		// source: a picture wide by high, rows from the bottom. middle: the middle of the item
		// in it. per: its pixels to a pixel of the cells. across, along: the cells, in pixels
		// of the game's art. fine: pixels of the heap to one of those. angles (degrees,
		// anticlockwise) and places (where the item's middle lies, from the cells' bottom left):
		// one for each thing, the one in front first. cell: which of the columns by rows cells
		// are the drawer's, rows from the top.
		public static Color[] Cast(Color[] source, int wide, int high, Vector2 middle, float per, int across, int along, int fine, float[] angles, Vector2[] places, bool[] cell, int columns, int rows)
		{
			int things = angles.Length, width = across * fine, height = along * fine;
			Color[] heap = new Color[width * height];
			float[] cos = new float[things], sin = new float[things];
			int[] round = new int[things], over = new int[things];
			Vector2[] reach = new Vector2[things];
			for (int thing = 0; thing < things; thing++)
			{
				float angle = angles[thing] * Mathf.Deg2Rad;
				cos[thing] = Mathf.Cos(angle);
				sin[thing] = Mathf.Sin(angle);
				// How far the turned picture reaches from the item's middle, and so how many
				// blocks of cells further along it may still be seen.
				for (int corner = 0; corner < 4; corner++)
				{
					Vector2 from = (new Vector2(corner % 2 * wide, corner / 2 * high) - middle) / per;
					Vector2 turned = new Vector2(cos[thing] * from.x - sin[thing] * from.y, sin[thing] * from.x + cos[thing] * from.y);
					reach[thing] = new Vector2(Mathf.Max(reach[thing].x, Mathf.Abs(turned.x)), Mathf.Max(reach[thing].y, Mathf.Abs(turned.y)));
				}
				round[thing] = Mathf.CeilToInt(reach[thing].x / across) + 1;
				over[thing] = Mathf.CeilToInt(reach[thing].y / along) + 1;
			}
			for (int y = 0; y < height; y++)
			{
				// Rows of cells count from the top, rows of pixels from the bottom.
				int row = rows - 1 - Mathf.Min(rows - 1, y * rows / height);
				for (int x = 0; x < width; x++)
				{
					if (!cell[row * columns + Mathf.Min(columns - 1, x * columns / width)]) continue;
					Vector2 point = new Vector2((x + 0.5f) / fine, (y + 0.5f) / fine);
					bool found = false;
					for (int thing = 0; thing < things && !found; thing++)
					{
						for (int j = -over[thing]; j <= over[thing] && !found; j++)
						{
							for (int i = -round[thing]; i <= round[thing] && !found; i++)
							{
								// From the item's middle, were it a block of cells further along.
								Vector2 from = point - places[thing] - new Vector2(i * across, j * along);
								if (Mathf.Abs(from.x) > reach[thing].x || Mathf.Abs(from.y) > reach[thing].y) continue;
								// Turned back into the picture.
								int px = Mathf.FloorToInt((cos[thing] * from.x + sin[thing] * from.y) * per + middle.x);
								int py = Mathf.FloorToInt((-sin[thing] * from.x + cos[thing] * from.y) * per + middle.y);
								if (px < 0 || px >= wide || py < 0 || py >= high) continue;
								Color pixel = source[py * wide + px];
								if (pixel.a <= 0.5f) continue;
								// The item in front as it is, each one behind it darker.
								float shade = 1f - Pile.DARKER * thing;
								heap[y * width + x] = new Color(pixel.r * shade, pixel.g * shade, pixel.b * shade, 1f);
								found = true;
							}
						}
					}
				}
			}
			return heap;
		}
	}
}
