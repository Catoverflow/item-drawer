using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace ItemDrawer
{
	// What tells a drawer from a single item: Options.Ground (a face behind the picture in each
	// cell, coloured from the picture) and Options.Frame (corner marks, a flat frame, or a glass
	// box seen head-on). Plain nodes, children of the item's own node: faces at the very back,
	// the box's back frame just under the picture, marks and frames just over it.
	internal static class Backdrop
	{
		// [0] the frame, [1] the face (clear for no background): the picture's hue at a fixed
		// brightness. Nearly every grid is close to black, so the frame is nearly white under every
		// background and the dark face a step lighter than the grids.
		static Color[] Colours(Sprite sprite, Sprite otherwise, string ground)
		{
			Look look = Look.Of(sprite);
			// A picture from elsewhere that cannot be read (see PicturePatch): the drawer's own.
			if (!look.read && otherwise != null && otherwise != sprite) look = Look.Of(otherwise);
			float hue = look.hue, s = look.saturation;
			// The paler the picture, the more frame and face are toned down.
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

		// The count stands clear of the frame, and its shadow closer than the game draws it.
		const float IN = 2f, DOWN = 1f;
		static readonly Vector2 shadow = new Vector2(0.5f, -0.5f);

		public static void Count(TreeNodeRender text, TreeNodeRender dark)
		{
			float px = Mathf.Max(1, UISettings.current.gridSize / 16);
			Vector2 place = new Vector2(IN * px, -DOWN * px);
			if (text != null && text.rectTransform.anchoredPosition != place) text.rectTransform.anchoredPosition = place;
			if (dark != null && dark.rectTransform.anchoredPosition != place + shadow) dark.rectTransform.anchoredPosition = place + shadow;
		}

		// The game lays the pin's texture over everything in the cell, the count too: back on top.
		public static void Raise(GameItemElement drawer, TreeNodeRender text, TreeNodeRender dark)
		{
			if (!ItemPinHelper.IsPinned(drawer)) return;
			if (dark != null) dark.rectTransform.SetAsLastSibling();
			if (text != null) text.rectTransform.SetAsLastSibling();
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
			Frames(box, middle, shape, size, px, tint, picture, visible, Options.Frame);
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

		// A picture from the item held (PicturePatch) need not be as large as the cells: it gets
		// the room the drawer's own picture would have had, and keeps its proportions.
		static void Fit(Box box, GameItemElement drawer)
		{
			Touch(drawer.background);
			bool fitted = Fit(drawer.background, box.pictureOwn, box.pictureFitted);
			Fit(drawer.fakeBackground, box.pictureOwn, box.pictureFitted);
			box.pictureFitted = fitted;
		}

		// The game hit-tests a picture by its pixels. For one whose pixels cannot be read Unity
		// logs an error per test: the test is switched off and the whole picture counts.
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

		// The face in every cell, and over the picture the whole outline (FLAT), its corners (CORNERS), the glass box (BOX) or nothing.
		static void Frames(Box box, TreeNodeRender middle, GridShape shape, int size, int px, Color[] tint, Transform picture, bool visible, string frame)
		{
			// The glass box's back frame: the front one's colour, fainter, deeper in the larger the drawer.
			Color front = tint[0], back = new Color(front.r, front.g, front.b, front.a * 0.6f), face = tint[1].a > 0f ? tint[1] : unseen;
			int depth = Mathf.Min(4, Mathf.Min(shape.maxX - shape.minX, shape.maxY - shape.minY) + 2) * px;
			int faces = 0, backs = 0, fronts = 0;
			for (int y = shape.minY; y <= shape.maxY; y++)
			{
				for (int x = shape.minX; x <= shape.maxX; x++)
				{
					if (!Covers(shape, x, y)) continue;
					bool left = !Covers(shape, x - 1, y), right = !Covers(shape, x + 1, y), top = !Covers(shape, x, y - 1), bottom = !Covers(shape, x, y + 1);
					float cellX = (x - shape.minX) * size, cellY = (y - shape.minY) * size;
					Place(Node(box.backdrop, middle, faces++, face, picture, 0), cellX, cellY, size, size, visible);
					if (frame == Options.FLAT)
					{
						// A line a pixel thick along each side where the drawer ends.
						if (left) Place(Node(box.frame, middle, fronts++, front, picture, 2), cellX, cellY, px, size, visible);
						if (right) Place(Node(box.frame, middle, fronts++, front, picture, 2), cellX + size - px, cellY, px, size, visible);
						if (top) Place(Node(box.frame, middle, fronts++, front, picture, 2), cellX, cellY, size, px, visible);
						if (bottom) Place(Node(box.frame, middle, fronts++, front, picture, 2), cellX, cellY + size - px, size, px, visible);
					}
					else if (frame == Options.CORNERS)
					{
						if (left && top) Corner(box, middle, ref fronts, front, picture, cellX, cellY, size, px, false, false, Run(shape, x, y, 1, 0, 0, -1), Run(shape, x, y, 0, 1, -1, 0), visible);
						if (right && top) Corner(box, middle, ref fronts, front, picture, cellX, cellY, size, px, true, false, Run(shape, x, y, -1, 0, 0, -1), Run(shape, x, y, 0, 1, 1, 0), visible);
						if (left && bottom) Corner(box, middle, ref fronts, front, picture, cellX, cellY, size, px, false, true, Run(shape, x, y, 1, 0, 0, 1), Run(shape, x, y, 0, -1, -1, 0), visible);
						if (right && bottom) Corner(box, middle, ref fronts, front, picture, cellX, cellY, size, px, true, true, Run(shape, x, y, -1, 0, 0, 1), Run(shape, x, y, 0, -1, 1, 0), visible);
					}
					else if (frame == Options.BOX)
					{
						// One node per straight stretch of the outline (top, bottom, left, right), from the cell where it starts.
						for (int side = 0; side < 4; side++)
						{
							int dx = side < 2 ? 1 : 0, dy = 1 - dx, ox = side == 2 ? -1 : side == 3 ? 1 : 0, oy = side == 0 ? -1 : side == 1 ? 1 : 0;
							if (Covers(shape, x + ox, y + oy) || (Covers(shape, x - dx, y - dy) && !Covers(shape, x - dx + ox, y - dy + oy))) continue;
							int cells = Run(shape, x, y, dx, dy, ox, oy);
							bool starts = !Covers(shape, x - dx, y - dy), ends = !Covers(shape, x + dx * cells, y + dy * cells);
							Line(Node(box.behind, middle, backs++, back, picture, 1), cellX, cellY, size, px, dx == 1, ox + oy > 0, cells * size, starts, ends, depth, visible);
							Line(Node(box.frame, middle, fronts++, front, picture, 2), cellX, cellY, size, px, dx == 1, ox + oy > 0, cells * size, starts, ends, 0, visible);
						}
						// The edges running away from the eye: the diagonal between the two frames' corners.
						for (int step = px; step < depth; step += px)
						{
							if (left && top) Place(Node(box.frame, middle, fronts++, front, picture, 2), cellX + step, cellY + step, px, px, visible);
							if (right && top) Place(Node(box.frame, middle, fronts++, front, picture, 2), cellX + size - px - step, cellY + step, px, px, visible);
							if (left && bottom) Place(Node(box.frame, middle, fronts++, front, picture, 2), cellX + step, cellY + size - px - step, px, px, visible);
							if (right && bottom) Place(Node(box.frame, middle, fronts++, front, picture, 2), cellX + size - px - step, cellY + size - px - step, px, px, visible);
						}
					}
				}
			}
			Hide(box.backdrop, faces);
			Hide(box.behind, backs);
			Hide(box.frame, fronts);
		}

		// A line a pixel thick along a stretch of outline (level: left to right), inset from the outline and from its open ends.
		static void Line(TreeNodeRender node, float cellX, float cellY, int size, int px, bool level, bool far, float length, bool starts, bool ends, int inset, bool visible)
		{
			float from = starts ? inset : 0, run = length - from - (ends ? inset : 0), across = far ? size - inset - px : inset;
			if (level) Place(node, cellX + from, cellY + across, run, px, visible);
			else Place(node, cellX + across, cellY + from, px, run, visible);
		}

		// One corner mark: a line a pixel thick along the top or bottom side and one along the
		// left or right side. 3 pixels long on a side of one cell, 5 on two, 7 on three, 9 from there.
		static void Corner(Box box, TreeNodeRender middle, ref int marks, Color color, Transform picture, float cellX, float cellY, int size, int px,
			bool right, bool bottom, int across, int along, bool visible)
		{
			int wide = Mathf.Min(9, 1 + 2 * across) * px, high = Mathf.Min(9, 1 + 2 * along) * px;
			Place(Node(box.frame, middle, marks++, color, picture, 2), right ? cellX + size - wide : cellX, bottom ? cellY + size - px : cellY, wide, px, visible);
			// The upright line starts where the other ends, so that the corner is not drawn twice.
			Place(Node(box.frame, middle, marks++, color, picture, 2), right ? cellX + size - px : cellX, bottom ? cellY + size - high : cellY + px, px, high - px, visible);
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

		// The face under "no background": nearly clear, since a node with no colour at all may be
		// left out of what Unity asks.
		static readonly Color unseen = new Color(0f, 0f, 0f, 1f / 255f);

		// The node at this place in the list, made at first use. layer: 0 at the very back, 1 just
		// behind the picture, 2 just in front of it. Layer 0 answers the mouse, so a drawer is hit
		// anywhere in its cells; hidden with the picture while the drawer is dragged.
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
			node.rectTransform.anchorMin = node.rectTransform.anchorMax = node.rectTransform.pivot = new Vector2(0f, 1f);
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
