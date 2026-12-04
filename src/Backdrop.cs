using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace ItemDrawer
{
	// A drawer looks like the item it holds, with a count. What else tells it from a single
	// item is the player's choice, in three settings.
	//
	// Options.Ground, the background: a face behind the picture in each cell, in a colour
	// taken from the picture (brown where the picture cannot be read). Light, Dark, Inverted
	// (the opposite hue) or None.
	//
	// Options.Frame, what is drawn around the item, in the background's colours:
	//   Corners (the default): a thin mark in each corner of the outline, in front of the
	//     picture. Many pictures fill their cells (a bottle, a roll of fabric) and hide
	//     whatever is behind them; the marks are what always shows, and in the corners nothing
	//     crosses a small, busy picture (a seed packet).
	//   Flat frame: a thin frame along the whole outline, in front of the picture.
	//   3D frame: the item stands in a glass box seen head-on, a cube inside a cube: a thin
	//     frame on the outline in front of the picture, a smaller one behind it, and a line of
	//     pixels joining the two at each corner.
	//   None.
	//
	// Options.Ghost, how the item itself is drawn: a little smaller, with up to two copies of
	// the picture behind it, each darker, a step further up and pushed out to one side, a pile
	// seen head-on (see Stack); or as it is.
	//
	// Drawn the way the game draws its pinned-item mask: plain nodes, children of the item's
	// own node. Faces and walls are at the very back, the box's back frame just under the
	// picture, marks and frames just over it, under the count and whatever the game adds last
	// (pin mask, marks). The copies are children of the node that turns the picture: they turn
	// and mirror with it.
	internal static class Backdrop
	{
		// How many pixels a drawer keeps clear along its outline. None: frame and background go
		// to the edge of the cells, and the frames of two drawers side by side meet.
		const int EDGE = 0;

		// What is read from each picture, once: the hue and saturation of its average colour,
		// and how near white it is.
		sealed class Look
		{
			public float hue = 0.083f, saturation = 0.5f;   // brown, for a picture that cannot be read
			public float light = 0.3f;                      // how near white the picture is as a whole, 0 to 1
			public Rect solid = new Rect(0f, 0f, 1f, 1f);   // the part of the sprite that is not transparent, 0 to 1 each way from its bottom left
		}

		static readonly Dictionary<int, Look> looks = new Dictionary<int, Look>();
		static readonly Look brown = new Look();

		// In the average, coloured pixels weigh more than grey ones and the dark outline is left out.
		static Look Tint(Sprite sprite)
		{
			if (sprite == null) return brown;
			int id = sprite.GetInstanceID();
			Look found;
			if (looks.TryGetValue(id, out found)) return found;
			found = brown;
			try
			{
				// The sprite's part of its sheet, read as the game reads it for an item's outline.
				Rect part = sprite.rect;
				int wide = (int)part.width, high = (int)part.height;
				Color[] pixels = sprite.texture.GetPixels((int)part.x, (int)part.y, wide, high);
				float r = 0f, g = 0f, b = 0f, weights = 0f, bright = 0f;
				int seen = 0, left = wide, right = -1, bottom = high, top = -1;
				for (int i = 0; i < pixels.Length; i++)
				{
					Color pixel = pixels[i];
					if (pixel.a > 0.1f)
					{
						// Rows come bottom first.
						int x = i % wide, y = i / wide;
						if (x < left) left = x;
						if (x > right) right = x;
						if (y < bottom) bottom = y;
						if (y > top) top = y;
					}
					if (pixel.a <= 0.5f) continue;
					float most = Mathf.Max(pixel.r, Mathf.Max(pixel.g, pixel.b)), least = Mathf.Min(pixel.r, Mathf.Min(pixel.g, pixel.b));
					bright += least;   // white has every channel high; a strong colour has one low
					seen++;
					if (most < 0.12f) continue;
					float weight = pixel.a * (0.2f + (most - least) / most);
					r += pixel.r * weight;
					g += pixel.g * weight;
					b += pixel.b * weight;
					weights += weight;
				}
				if (seen > 0)
				{
					found = new Look { light = bright / seen };
					if (right >= left && top >= bottom) found.solid = Rect.MinMaxRect((float)left / wide, (float)bottom / high, (right + 1f) / wide, (top + 1f) / high);
					if (weights > 0f)
					{
						float value;
						Color.RGBToHSV(new Color(r / weights, g / weights, b / weights), out found.hue, out found.saturation, out value);
					}
				}
			}
			catch (Exception)
			{
				// A texture that cannot be read: brown.
			}
			looks[id] = found;
			return found;
		}

		// The colours for a picture under the chosen background: [0] the frame, [1] the face
		// (clear for no background). Each keeps a hue and part of the picture's saturation at
		// a fixed brightness, so that every drawer is as light as the next and none is loud.
		//
		// The brightnesses were set against the surfaces a drawer lies on, sampled from a
		// recording of the game: nearly every grid is close to black (storage bays, machine and
		// container windows about 35,32,38; the store's main area and the display case about
		// 40,33,51) and only the counter is light (about 120,130,123). So the frame is nearly
		// white under every background, the dark one too: a dark frame is lost on a dark grid.
		// And the dark face is a step lighter than those grids, or it would be lost on them as
		// well; on the counter it still reads as dark.
		static Color[] Colours(Sprite sprite, Sprite otherwise, string ground)
		{
			Look look = Tint(sprite);
			// A picture from elsewhere that cannot be read (see PicturePatch): the drawer's own.
			if (look == brown && otherwise != null && otherwise != sprite) look = Tint(otherwise);
			float hue = look.hue, s = look.saturation;
			// A pale picture (a roll of white fabric) next to a nearly white frame on a pale face
			// glares: the paler the picture, the more frame and face are toned down. Nothing
			// changes for a picture of middling or dark brightness.
			float pale = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.40f, 0.55f, look.light));
			float edge = Mathf.Lerp(0.97f, 0.66f, pale);
			if (ground == Options.LIGHT) return new[] { Shade(hue, Mathf.Min(0.20f, s * 0.30f), edge, 0.92f), Shade(hue, Mathf.Min(0.30f, s * 0.45f), Mathf.Lerp(0.86f, 0.60f, pale), 0.60f) };
			if (ground == Options.DARK) return new[] { Shade(hue, Mathf.Min(0.20f, s * 0.30f), Mathf.Lerp(0.88f, 0.62f, pale), 0.90f), Shade(hue, Mathf.Min(0.40f, s * 0.60f), 0.27f, 0.85f) };
			if (ground == Options.INVERTED)
			{
				float other = Mathf.Repeat(hue + 0.5f, 1f);
				return new[] { Shade(other, Mathf.Min(0.30f, s * 0.50f), edge, 0.92f), Shade(other, Mathf.Min(0.50f, s * 0.90f), Mathf.Lerp(0.72f, 0.56f, pale), 0.62f) };
			}
			return new[] { Shade(hue, Mathf.Min(0.20f, s * 0.30f), edge, 0.92f), Color.clear };
		}

		static Color Shade(float hue, float saturation, float value, float alpha)
		{
			Color colour = Color.HSVToRGB(hue, saturation, value);
			colour.a = alpha;
			return colour;
		}

		// The count. The game writes it in the item's top left corner, where a drawer has its
		// frame: on a drawer it stands two pixels further in and one further down. And the game
		// draws the number a second time, dark, half a pixel right and a whole one down, as its
		// shadow: on a drawer, whose count is what the eye goes to, that reads as too far, so
		// half a pixel each way.
		const float IN = 2f, DOWN = 1f;
		static readonly Vector2 shadow = new Vector2(0.5f, -0.5f);

		public static void Count(TreeNodeRender text, TreeNodeRender dark)
		{
			float px = Mathf.Max(1, UISettings.current.gridSize / 16);
			Vector2 place = new Vector2(IN * px, -DOWN * px);
			if (text != null && text.rectTransform.anchoredPosition != place) text.rectTransform.anchoredPosition = place;
			if (dark != null && dark.rectTransform.anchoredPosition != place + shadow) dark.rectTransform.anchoredPosition = place + shadow;
		}

		public static void Draw(GameItemElement drawer)
		{
			Box box = Drawer.Of(drawer);
			TreeNodeRender middle = drawer.middle;
			if (box == null || middle == null) return;
			// Hidden with the picture: all of a dragged item is at the mouse, not in its cell.
			bool visible = !drawer.isDebugMenu && drawer.background != null && drawer.background.image != null && drawer.background.image.enabled;
			GridShape shape = drawer.modifiedShape;
			int size = UISettings.current.gridSize;
			// One pixel of the game's art, whatever the interface scale.
			int px = Mathf.Max(1, size / 16);
			Fit(box, drawer);
			Color[] tint = Colours(drawer.background != null && drawer.background.image != null ? drawer.background.image.sprite : null, box.pictureOwn, Options.Ground);
			Transform picture = drawer.rotator != null ? drawer.rotator.rectTransform : null;
			string frame = Options.Frame;
			if (frame == Options.BOX) Glass(box, middle, shape, size, px, tint, picture, visible);
			else
			{
				Flat(box, middle, shape, size, px, tint, picture, visible, frame == Options.FLAT ? 2 : frame == Options.CORNERS ? 1 : 0);
				Hide(box.behind, 0);
			}
			Stack(box, drawer, px, visible);
		}

		// The game gives a picture the size of its sprite, and an item's sprite is as large as
		// its cells. A picture that came from the item held (see PicturePatch) need not be: a
		// mod that shows berries by quality uses the game's large inspection pictures and sizes
		// them itself, on the items it knows by their tags. On a drawer such a picture gets the
		// room the drawer's own picture would have had, and keeps its proportions.
		static void Fit(Box box, GameItemElement drawer)
		{
			Reach(drawer.background);
			bool fitted = Fit(drawer.background, box.pictureOwn, box.pictureFitted);
			Fit(drawer.fakeBackground, box.pictureOwn, box.pictureFitted);
			box.pictureFitted = fitted;
		}

		// The game takes the mouse to be on an item where its picture is not transparent, which
		// it reads from the picture's pixels. A picture from elsewhere may be one whose pixels
		// cannot be read (the game's inspection pictures are): Unity then answers yes anyway
		// and writes an error to the log for every look, so for such a picture the question is
		// not asked and the whole picture counts.
		const float SOLID = 1E-05f;   // the game's own setting

		static void Reach(TreeNodeRender node)
		{
			Image image = node != null ? node.image : null;
			if (image == null || image.sprite == null || image.sprite.texture == null) return;
			float wanted = image.sprite.texture.isReadable ? SOLID : 0f;
			if (image.alphaHitTestMinimumThreshold != wanted) image.alphaHitTestMinimumThreshold = wanted;
		}

		static bool Fit(TreeNodeRender node, Sprite own, bool was)
		{
			Image image = node != null ? node.image : null;
			Sprite shown = image != null ? image.sprite : null;
			if (shown == null) return false;
			// Sizes as Image.SetNativeSize works them out, for the picture shown and for the drawer's own.
			float per = image.pixelsPerUnit;
			Vector2 theirs = shown.rect.size / per;
			Vector2 mine = own != null && own != shown ? own.rect.size * (shown.pixelsPerUnit / (own.pixelsPerUnit * per)) : theirs;
			if (Mathf.Abs(mine.x - theirs.x) < 0.5f && Mathf.Abs(mine.y - theirs.y) < 0.5f)
			{
				// Its own picture again, or one of the same size: as the game left it.
				if (was)
				{
					image.preserveAspect = false;
					image.SetNativeSize();
				}
				return false;
			}
			if (image.type != Image.Type.Simple) image.type = Image.Type.Simple;
			if (!image.preserveAspect) image.preserveAspect = true;
			if (image.rectTransform.sizeDelta != mine) image.rectTransform.sizeDelta = mine;
			return true;
		}

		// The face in every cell, and over the picture the whole outline (2), its corners (1) or nothing (0).
		static void Flat(Box box, TreeNodeRender middle, GridShape shape, int size, int px, Color[] tint, Transform picture, bool visible, int frame)
		{
			int faces = 0, marks = 0, gap = EDGE * px;
			bool filled = tint[1].a > 0f;
			for (int y = shape.minY; y <= shape.maxY; y++)
			{
				for (int x = shape.minX; x <= shape.maxX; x++)
				{
					if (!Covers(shape, x, y)) continue;
					// On the sides where the drawer ends, stay EDGE pixels inside the cell; where
					// its next cell follows, run through.
					bool left = !Covers(shape, x - 1, y), right = !Covers(shape, x + 1, y), top = !Covers(shape, x, y - 1), bottom = !Covers(shape, x, y + 1);
					float cellX = (x - shape.minX) * size, cellY = (y - shape.minY) * size;
					float insetX = left ? gap : 0, insetY = top ? gap : 0;
					float width = size - insetX - (right ? gap : 0), height = size - insetY - (bottom ? gap : 0);
					if (filled) Place(Node(box.backdrop, middle, faces++, tint[1], picture, 0), cellX + insetX, cellY + insetY, width, height, visible);
					if (frame == 0) continue;
					if (frame == 2)
					{
						// A line a pixel thick along each side where the drawer ends.
						if (left) Place(Node(box.frame, middle, marks++, tint[0], picture, 2), cellX + gap, cellY + insetY, px, height, visible);
						if (right) Place(Node(box.frame, middle, marks++, tint[0], picture, 2), cellX + size - gap - px, cellY + insetY, px, height, visible);
						if (top) Place(Node(box.frame, middle, marks++, tint[0], picture, 2), cellX + insetX, cellY + gap, width, px, visible);
						if (bottom) Place(Node(box.frame, middle, marks++, tint[0], picture, 2), cellX + insetX, cellY + size - gap - px, width, px, visible);
						continue;
					}
					if (left && top) Corner(box, middle, ref marks, tint[0], picture, cellX, cellY, size, px, false, false, Run(shape, x, y, 1, 0, 0, -1), Run(shape, x, y, 0, 1, -1, 0), visible);
					if (right && top) Corner(box, middle, ref marks, tint[0], picture, cellX, cellY, size, px, true, false, Run(shape, x, y, -1, 0, 0, -1), Run(shape, x, y, 0, 1, 1, 0), visible);
					if (left && bottom) Corner(box, middle, ref marks, tint[0], picture, cellX, cellY, size, px, false, true, Run(shape, x, y, 1, 0, 0, 1), Run(shape, x, y, 0, -1, -1, 0), visible);
					if (right && bottom) Corner(box, middle, ref marks, tint[0], picture, cellX, cellY, size, px, true, true, Run(shape, x, y, -1, 0, 0, 1), Run(shape, x, y, 0, -1, 1, 0), visible);
				}
			}
			Hide(box.backdrop, faces);
			Hide(box.frame, marks);
		}

		// The 3D frame: a box seen head-on, drawn as a cube inside a cube. The front frame runs
		// along the outline, over the picture; the back frame is the same shape, smaller and
		// centred, behind the picture; and a line of pixels joins each corner of the one to the
		// same corner of the other, the box's edges running away from the eye. Head-on, because
		// the game's own art never shows side faces.
		static void Glass(Box box, TreeNodeRender middle, GridShape shape, int size, int px, Color[] tint, Transform picture, bool visible)
		{
			// The back frame is the same colour as the front one, fainter.
			Color front = tint[0], back = new Color(tint[0].r, tint[0].g, tint[0].b, tint[0].a * 0.6f);
			bool filled = tint[1].a > 0f;
			// How far in the back frame lies: deeper the larger the drawer.
			int least = Mathf.Min(shape.maxX - shape.minX, shape.maxY - shape.minY) + 1;
			int depth = (least <= 1 ? 2 : least == 2 ? 3 : 4) * px;
			// On a side where the drawer ends, the front frame stays EDGE pixels inside the cell;
			// the back frame lies depth further in.
			int near = EDGE * px, far = near + depth;
			int walls = 0, backs = 0, fronts = 0;
			for (int y = shape.minY; y <= shape.maxY; y++)
			{
				for (int x = shape.minX; x <= shape.maxX; x++)
				{
					if (!Covers(shape, x, y)) continue;
					bool left = !Covers(shape, x - 1, y), right = !Covers(shape, x + 1, y), top = !Covers(shape, x, y - 1), bottom = !Covers(shape, x, y + 1);
					float cellX = (x - shape.minX) * size, cellY = (y - shape.minY) * size;

					// The background fills the front frame.
					float insetX = left ? near : 0, insetY = top ? near : 0;
					if (filled) Place(Node(box.backdrop, middle, walls++, tint[1], picture, 0), cellX + insetX, cellY + insetY,
						size - insetX - (right ? near : 0), size - insetY - (bottom ? near : 0), visible);

					// The frames, one node for each straight stretch of the outline: drawn from
					// the cell where the stretch starts, over as many cells as it runs on.
					if (top && !(Covers(shape, x - 1, y) && !Covers(shape, x - 1, y - 1)))
					{
						int cells = Run(shape, x, y, 1, 0, 0, -1);
						bool ends = !Covers(shape, x + cells, y);
						float length = cells * size;
						Place(Node(box.behind, middle, backs++, back, picture, 1), cellX + (left ? far : 0), cellY + far, length - (left ? far : 0) - (ends ? far : 0), px, visible);
						Place(Node(box.frame, middle, fronts++, front, picture, 2), cellX + (left ? near : 0), cellY + near, length - (left ? near : 0) - (ends ? near : 0), px, visible);
					}
					if (bottom && !(Covers(shape, x - 1, y) && !Covers(shape, x - 1, y + 1)))
					{
						int cells = Run(shape, x, y, 1, 0, 0, 1);
						bool ends = !Covers(shape, x + cells, y);
						float length = cells * size;
						Place(Node(box.behind, middle, backs++, back, picture, 1), cellX + (left ? far : 0), cellY + size - far - px, length - (left ? far : 0) - (ends ? far : 0), px, visible);
						Place(Node(box.frame, middle, fronts++, front, picture, 2), cellX + (left ? near : 0), cellY + size - near - px, length - (left ? near : 0) - (ends ? near : 0), px, visible);
					}
					if (left && !(Covers(shape, x, y - 1) && !Covers(shape, x - 1, y - 1)))
					{
						int cells = Run(shape, x, y, 0, 1, -1, 0);
						bool ends = !Covers(shape, x, y + cells);
						float length = cells * size;
						Place(Node(box.behind, middle, backs++, back, picture, 1), cellX + far, cellY + (top ? far : 0), px, length - (top ? far : 0) - (ends ? far : 0), visible);
						Place(Node(box.frame, middle, fronts++, front, picture, 2), cellX + near, cellY + (top ? near : 0), px, length - (top ? near : 0) - (ends ? near : 0), visible);
					}
					if (right && !(Covers(shape, x, y - 1) && !Covers(shape, x + 1, y - 1)))
					{
						int cells = Run(shape, x, y, 0, 1, 1, 0);
						bool ends = !Covers(shape, x, y + cells);
						float length = cells * size;
						Place(Node(box.behind, middle, backs++, back, picture, 1), cellX + size - far - px, cellY + (top ? far : 0), px, length - (top ? far : 0) - (ends ? far : 0), visible);
						Place(Node(box.frame, middle, fronts++, front, picture, 2), cellX + size - near - px, cellY + (top ? near : 0), px, length - (top ? near : 0) - (ends ? near : 0), visible);
					}

					// The edges running away from the eye: the pixels on the diagonal between a
					// corner of the front frame and the same corner of the back frame.
					for (int step = px; step < depth; step += px)
					{
						if (left && top) Place(Node(box.frame, middle, fronts++, front, picture, 2), cellX + near + step, cellY + near + step, px, px, visible);
						if (right && top) Place(Node(box.frame, middle, fronts++, front, picture, 2), cellX + size - near - px - step, cellY + near + step, px, px, visible);
						if (left && bottom) Place(Node(box.frame, middle, fronts++, front, picture, 2), cellX + near + step, cellY + size - near - px - step, px, px, visible);
						if (right && bottom) Place(Node(box.frame, middle, fronts++, front, picture, 2), cellX + size - near - px - step, cellY + size - near - px - step, px, px, visible);
					}
				}
			}
			Hide(box.backdrop, walls);
			Hide(box.behind, backs);
			Hide(box.frame, fronts);
		}

		// One corner mark: a line a pixel thick along the top or bottom side and one along the
		// left or right side, EDGE pixels inside the cell. 3 pixels long on a side of one cell, 5
		// on two, 7 on three, 9 from there.
		static void Corner(Box box, TreeNodeRender middle, ref int marks, Color color, Transform picture, float cellX, float cellY, int size, int px,
			bool right, bool bottom, int across, int along, bool visible)
		{
			int wide = Mathf.Min(9, 1 + 2 * across) * px, high = Mathf.Min(9, 1 + 2 * along) * px, gap = EDGE * px;
			Place(Node(box.frame, middle, marks++, color, picture, 2), right ? cellX + size - gap - wide : cellX + gap, bottom ? cellY + size - gap - px : cellY + gap, wide, px, visible);
			// The upright line starts where the other ends, so that the corner is not drawn twice.
			Place(Node(box.frame, middle, marks++, color, picture, 2), right ? cellX + size - gap - px : cellX + gap, bottom ? cellY + size - gap - high : cellY + gap + px, px, high - px, visible);
		}

		// The stack behind the picture: one copy for a drawer of two, two from three up, each
		// darker than the one before. The drawer is seen head-on, like everything the game
		// draws, so the pile shows as copies that do not lie quite straight behind the item:
		// one stands out to one side of it and the next to the other, upwards and downwards
		// or to the left and the right, and each is a little out of line the other way. Which
		// way round is fixed for the drawer.
		//
		// The pile needs room inside the drawer's cells, and what counts as the item is the
		// part of its picture that is not transparent (see Solid). At least ALONG pixels stay
		// free on either side of the item in the direction the pile runs, and ACROSS on either
		// side the other way. An item that leaves that much of its cells empty already is
		// drawn as it is. One that does not is drawn smaller, by as much as makes the room:
		// a fixed number of pixels, so the larger the item, the less it shrinks (never under
		// SMALLEST, which is what a picture that fills one cell needs). The pile runs the way
		// that takes less shrinking: up and down for a bottle, which fills its cells from side
		// to side, left and right for a roll of fabric. If both take the same, the way with
		// more room, then upright.
		//
		// A copy stands out by all the room there is on its side, up to FURTHEST: an item with
		// space around it shows its pile plainly without being made any smaller. Along the
		// pile the item sits in the middle of its cells; across, it is moved only as far as
		// ACROSS asks. The scale is the same for every count, so a drawer does not change as it
		// fills. The game's pixels are not kept on their grid for this: a drawer's picture is
		// the one thing here that need not line up with anything.
		//
		// What is scaled is the node that turns the picture. It holds the picture, what the
		// item draws on its picture and the copies, so they shrink, turn and mirror as one; the
		// frame and the count are outside it and stay as they are. The picture at the mouse
		// while a drawer is dragged is the plain one, full size.
		const float ALONG = 2f;       // pixels kept free on either side of the item, the way the pile runs
		const float ACROSS = 1f;      // and the other way
		const float FURTHEST = 4f;    // a copy stands out by the room on its side, up to this
		const float NOISE = 1f;       // and is out of line across by up to this
		const float SMALLEST = 0.75f;
		const float DARKER = 0.22f;

		// How large an item may be drawn for a pile that runs up and down, or left and right.
		static float Fits(Vector2 room, Vector2 solid, bool upright, int px)
		{
			float high = 2f * (upright ? ALONG : ACROSS) * px, wide = 2f * (upright ? ACROSS : ALONG) * px;
			return Mathf.Min(1f, Mathf.Min((room.x - wide) / solid.x, (room.y - high) / solid.y));
		}

		// The value kept between two bounds; halfway where they cross.
		static float Within(float value, float least, float most)
		{
			return least > most ? 0.5f * (least + most) : Mathf.Clamp(value, least, most);
		}

		// How much of its rectangle a picture covers: the size of the part that is not
		// transparent and where the middle of that part lies from the rectangle's middle, in the
		// rectangle's units. All of it for a picture whose pixels cannot be read.
		static void Solid(Image image, Sprite sprite, Vector2 room, out Vector2 size, out Vector2 off)
		{
			Rect part = Tint(sprite).solid;
			// The sprite as it is drawn in the rectangle: over all of it, or with its own
			// proportions, in the middle (a picture that was fitted, see Fit).
			Vector2 drawn = room;
			Rect whole = sprite.rect;
			if (image.preserveAspect && whole.width > 0f && whole.height > 0f) drawn = whole.size * Mathf.Min(room.x / whole.width, room.y / whole.height);
			size = Vector2.Scale(part.size, drawn);
			off = Vector2.Scale(part.center - new Vector2(0.5f, 0.5f), drawn);
		}

		static void Stack(Box box, GameItemElement drawer, int px, bool visible)
		{
			TreeNodeRender picture = drawer.background, rotator = drawer.rotator;
			Sprite sprite = picture != null && picture.image != null ? picture.image.sprite : null;
			bool pile = Options.Ghost && sprite != null && rotator != null && drawer.middle != null;
			int copies = pile ? Mathf.Clamp(box.count - 1, 0, 2) : 0;
			int wanted = visible ? copies : 0;
			// scale: how large the picture is drawn. upright: the pile runs up and down; otherwise
			// left and right. step: how far a copy stands out that way. noise: and out of line across it.
			float scale = 1f, step = 0f, noise = 0f;
			bool upright = true;
			if (rotator != null)
			{
				RectTransform turn = rotator.rectTransform;
				// Where the game put the node; the game itself never moves it. Its scale the game
				// sets when the item is turned or mirrored: 1, or -1 across for a mirrored item.
				if (box.pictureHome == null) box.pictureHome = turn.anchoredPosition;
				Vector2 place = box.pictureHome.Value;
				float mirror = turn.localScale.x < 0f ? -1f : 1f;
				if (pile)
				{
					RectTransform from = picture.rectTransform;
					Vector2 room = from.rect.size, solid, off;
					Solid(picture.image, sprite, room, out solid, out off);
					if (solid.x > 0f && solid.y > 0f)
					{
						float up = Fits(room, solid, true, px), level = Fits(room, solid, false, px);
						upright = up > level || (up == level && room.y - solid.y >= room.x - solid.x);
						scale = Mathf.Max(SMALLEST, upright ? up : level);
					}
					// What is free on either side with the item in the middle of its cells.
					Vector2 slack = 0.5f * (room - solid * scale);
					float most = upright ? slack.y : slack.x, other = upright ? slack.x : slack.y;
					step = Mathf.Clamp(most, 0f, FURTHEST * px);
					noise = Mathf.Clamp(other, 0f, NOISE * px);
					// Where the middle of the item goes, from the middle of its cells: the middle
					// along the pile; across it, where it is once the picture is drawn smaller
					// about its own middle, or the nearest place that leaves ACROSS free.
					float keep = Mathf.Min(ACROSS * px, other);
					Vector2 at = scale * off;
					if (upright) at = new Vector2(Within(at.x, keep - slack.x, slack.x - keep), 0f);
					else at = new Vector2(0f, Within(at.y, keep - slack.y, slack.y - keep));
					// The node is scaled about its pivot, a corner of the item, which would pull
					// the picture towards that corner: moved back so that the picture shrinks
					// about its middle, and then by what the item has to move, in its own frame.
					Vector2 centre = (Vector2)from.localPosition + Vector2.Scale(new Vector2(0.5f, 0.5f) - from.pivot, room);
					Vector2 move = (1f - scale) * centre + (at - scale * off);
					move.x *= mirror;
					place += (Vector2)(turn.localRotation * (Vector3)move);
				}
				Vector3 size = new Vector3(mirror * scale, scale, 1f);
				if (turn.localScale != size) turn.localScale = size;
				if (turn.anchoredPosition != place) turn.anchoredPosition = place;
				// The game copies this node's scale to the one at the mouse on every redraw.
				if (drawer.fakeRotator != null)
				{
					RectTransform held = drawer.fakeRotator.rectTransform;
					Vector3 plain = new Vector3(held.localScale.x < 0f ? -1f : 1f, 1f, 1f);
					if (held.localScale != plain) held.localScale = plain;
				}
			}
			// Laid out once: again only when the picture, the number of copies, the scale or the
			// picture's place in its node has changed. A drawer is redrawn every time it moves.
			string now = wanted == 0 ? "" : sprite.GetInstanceID() + " " + wanted + " " + scale + " " + step + " " + noise + " " + upright + " " + picture.rectTransform.anchoredPosition + " " + picture.rectTransform.sizeDelta + " " + picture.image.preserveAspect;
			if (box.stack == now && (wanted == 0 || box.copies.Count > 0)) return;
			box.stack = now;
			int shown = 0;
			if (wanted > 0)
			{
				RectTransform from = picture.rectTransform;
				// Fixed for the drawer: to which side the nearer copy stands out, and to which
				// side it is out of line. The copy behind it takes the other side each time.
				uint coin = Hash(drawer.uniqueId, 0);
				float lean = (coin & 1u) == 0u ? -1f : 1f, sway = (coin & 2u) == 0u ? -1f : 1f;
				for (int i = 0; i < wanted; i++)
				{
					float side = i == 0 ? 1f : -1f;
					// Out of line by half the noise to all of it.
					float amiss = side * sway * (0.5f + 0.5f * (Hash(drawer.uniqueId, i + 1) % 1000u) / 999f) * noise;
					// Pixels on the screen, in the units of the node the copies hang in.
					Vector2 offset = (upright ? new Vector2(amiss, side * lean * step) : new Vector2(side * lean * step, amiss)) / scale;
					TreeNodeRender copy = Copy(box, rotator, shown);
					RectTransform to = copy.rectTransform;
					to.anchorMin = from.anchorMin;
					to.anchorMax = from.anchorMax;
					to.pivot = from.pivot;
					to.sizeDelta = from.sizeDelta;
					to.anchoredPosition = from.anchoredPosition + offset;
					Image image = copy.image;
					image.sprite = sprite;
					image.type = Image.Type.Simple;
					image.preserveAspect = picture.image.preserveAspect;
					float shade = 1f - DARKER * (i + 1);
					image.color = new Color(shade, shade, shade, 1f);
					image.enabled = true;
					shown++;
				}
			}
			Hide(box.copies, shown);
		}

		// A number fixed for a drawer and one of its copies.
		static uint Hash(int seed, int index)
		{
			uint hash = unchecked((uint)seed * 2654435761u + (uint)(index + 1) * 40503u);
			hash ^= hash >> 15;
			hash = unchecked(hash * 2246822519u);
			hash ^= hash >> 13;
			return hash;
		}

		static TreeNodeRender Copy(Box box, TreeNodeRender rotator, int index)
		{
			if (index < box.copies.Count && box.copies[index] != null) return box.copies[index];
			TreeNodeRender node = TreeNodeRender.Instantiate().SetParent(rotator);
			node.gameObject.name = "DrawerStack";
			node.image.raycastTarget = false;
			// Behind the picture and behind the copies made before it.
			node.rectTransform.SetSiblingIndex(0);
			if (index < box.copies.Count) box.copies[index] = node;
			else box.copies.Add(node);
			return node;
		}

		// How many cells in a row, from this one in the direction (dx, dy), have their side
		// towards (ox, oy) open: the length of a straight stretch of outline.
		static int Run(GridShape shape, int x, int y, int dx, int dy, int ox, int oy)
		{
			int cells = 1;
			while (Covers(shape, x + dx * cells, y + dy * cells) && !Covers(shape, x + dx * cells + ox, y + dy * cells + oy)) cells++;
			return cells;
		}

		static void Hide(List<TreeNodeRender> nodes, int from)
		{
			for (int i = from; i < nodes.Count; i++)
			{
				if (nodes[i] != null) nodes[i].image.enabled = false;
			}
		}

		static bool Covers(GridShape shape, int x, int y)
		{
			return x >= shape.minX && x <= shape.maxX && y >= shape.minY && y <= shape.maxY && shape.Get(x, y) != 0;
		}

		// The node at this place in the list, made at first use. layer: 0 at the very back,
		// 1 just behind the picture, 2 just in front of it.
		static TreeNodeRender Node(List<TreeNodeRender> nodes, TreeNodeRender middle, int index, Color color, Transform picture, int layer)
		{
			if (index < nodes.Count && nodes[index] != null)
			{
				TreeNodeRender old = nodes[index];
				if (old.image.color != color) old.image.color = color;
				return old;
			}
			TreeNodeRender node = TreeNodeRender.Instantiate().SetParent(middle);
			node.gameObject.name = "DrawerBackdrop";
			node.rectTransform.anchorMin = new Vector2(0f, 1f);
			node.rectTransform.anchorMax = new Vector2(0f, 1f);
			node.rectTransform.pivot = new Vector2(0f, 1f);
			node.image.sprite = null;
			node.image.color = color;
			node.image.raycastTarget = false;
			// A new node is the last child, after the picture: moved to the picture's own place
			// it pushes the picture one on and lies just behind it.
			bool known = layer > 0 && picture != null && picture.parent == middle.rectTransform;
			node.rectTransform.SetSiblingIndex(!known ? 0 : layer == 1 ? picture.GetSiblingIndex() : picture.GetSiblingIndex() + 1);
			if (index < nodes.Count) nodes[index] = node;
			else nodes.Add(node);
			return node;
		}

		static void Place(TreeNodeRender node, float x, float y, float width, float height, bool visible)
		{
			node.rectTransform.sizeDelta = new Vector2(Mathf.Max(0f, width), Mathf.Max(0f, height));
			node.rectTransform.anchoredPosition = new Vector2(x, -y);
			node.image.enabled = visible;
		}
	}
}
