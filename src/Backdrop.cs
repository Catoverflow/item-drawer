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
	// How the item itself lies in the drawer, with its copies behind it, is Pile's business.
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
			Look look = Look.Of(sprite);
			// A picture from elsewhere that cannot be read (see PicturePatch): the drawer's own.
			if (!look.read && otherwise != null && otherwise != sprite) look = Look.Of(otherwise);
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
			Sprite shown = drawer.background != null && drawer.background.image != null ? drawer.background.image.sprite : null;
			// A heap is coloured as the picture it was made from.
			Color[] tint = Colours(Thrown.Shown(box, shown) ? box.heapFrom : shown, box.pictureOwn, Options.Ground);
			Transform picture = drawer.rotator != null ? drawer.rotator.rectTransform : null;
			string frame = Options.Frame;
			if (frame == Options.BOX) Glass(box, middle, shape, size, px, tint, picture, visible);
			else
			{
				Flat(box, middle, shape, size, px, tint, picture, visible, frame == Options.FLAT ? 2 : frame == Options.CORNERS ? 1 : 0);
				Hide(box.behind, 0);
			}
			// What the mouse does on a face is passed on as on the picture; the game does the same
			// for the extra pictures it lays over an item.
			if (drawer.background != null)
			{
				foreach (TreeNodeRender face in box.backdrop)
				{
					if (face != null) face.eventHandler = drawer.background.eventHandler;
				}
			}
			Pile.Draw(box, drawer, px, visible);
		}

		// The game gives a picture the size of its sprite, and an item's sprite is as large as
		// its cells. A picture that came from the item held (see PicturePatch) need not be: a
		// mod that shows berries by quality uses the game's large inspection pictures and sizes
		// them itself, on the items it knows by their tags. On a drawer such a picture gets the
		// room the drawer's own picture would have had, and keeps its proportions.
		static void Fit(Box box, GameItemElement drawer)
		{
			Touch(drawer.background);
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

		static void Touch(TreeNodeRender node)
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
			Color face = tint[1].a > 0f ? tint[1] : unseen;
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
					Place(Node(box.backdrop, middle, faces++, face, picture, 0), cellX + insetX, cellY + insetY, width, height, visible);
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
			Color face = tint[1].a > 0f ? tint[1] : unseen;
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
					Place(Node(box.backdrop, middle, walls++, face, picture, 0), cellX + insetX, cellY + insetY,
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

		// How many cells in a row, from this one in the direction (dx, dy), have their side
		// towards (ox, oy) open: the length of a straight stretch of outline.
		static int Run(GridShape shape, int x, int y, int dx, int dy, int ox, int oy)
		{
			int cells = 1;
			while (Covers(shape, x + dx * cells, y + dy * cells) && !Covers(shape, x + dx * cells + ox, y + dy * cells + oy)) cells++;
			return cells;
		}

		public static void Hide(List<TreeNodeRender> nodes, int from)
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

		// The face of a cell under "no background": there all the same, and not to be seen. It
		// is the faces that make a drawer answer the mouse anywhere in its cells (see Node), and
		// a node with no colour at all may be left out of what Unity draws and asks.
		static readonly Color unseen = new Color(0f, 0f, 0f, 1f / 255f);

		// The node at this place in the list, made at first use. layer: 0 at the very back,
		// 1 just behind the picture, 2 just in front of it.
		//
		// The game finds the item under the mouse by the first of its nodes the mouse is on.
		// An item's picture is such a node where it is not transparent, so a small item, or a
		// heap that leaves a cell empty (Thrown), leaves most of a drawer deaf. The faces at the
		// very back, one for every cell that is the drawer's, answer as well: the mouse is on a
		// drawer wherever it is inside its cells. They are hidden with the picture while the
		// drawer is dragged, so a drag still sees what lies under the mouse.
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
			node.image.raycastTarget = layer == 0;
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
