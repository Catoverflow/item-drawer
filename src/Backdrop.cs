using UnityEngine;

namespace ItemDrawer
{
	// A drawer looks like the item it holds, with a count. So that it also looks like a drawer:
	// a light brown square behind the picture in each cell it covers. Drawn the way the game
	// draws its pinned-item mask (one node per cell, children of the item's own node), but as
	// the first children, under the picture, where the pin mask goes on top as the last.
	internal static class Backdrop
	{
		// A lighter rim around the drawer's outline, a darker face inside it.
		static readonly Color rim = new Color(0.80f, 0.64f, 0.44f, 0.50f);
		static readonly Color face = new Color(0.50f, 0.37f, 0.24f, 0.42f);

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
			int used = 0;
			for (int y = shape.minY; y <= shape.maxY; y++)
			{
				for (int x = shape.minX; x <= shape.maxX; x++)
				{
					if (!Covers(shape, x, y)) continue;
					// On the sides where the drawer ends, stay a pixel inside the cell, so that
					// two drawers side by side do not run together; where its next cell follows,
					// run through.
					int left = Covers(shape, x - 1, y) ? 0 : px, right = Covers(shape, x + 1, y) ? 0 : px;
					int top = Covers(shape, x, y - 1) ? 0 : px, bottom = Covers(shape, x, y + 1) ? 0 : px;
					float cellX = (x - shape.minX) * size, cellY = (y - shape.minY) * size;

					TreeNodeRender outer = Node(box, middle, used++, rim, 0);
					Place(outer, cellX + left, cellY + top, size - left - right, size - top - bottom, visible);
					// The face lies on the rim and leaves a pixel of it showing on the open sides.
					TreeNodeRender inner = Node(box, middle, used++, face, 1);
					Place(inner, cellX + 2 * left, cellY + 2 * top, size - 2 * left - 2 * right, size - 2 * top - 2 * bottom, visible);
				}
			}
			for (int i = used; i < box.backdrop.Count; i++)
			{
				if (box.backdrop[i] != null) box.backdrop[i].image.enabled = false;
			}
		}

		static bool Covers(GridShape shape, int x, int y)
		{
			return x >= shape.minX && x <= shape.maxX && y >= shape.minY && y <= shape.maxY && shape.Get(x, y) != 0;
		}

		static TreeNodeRender Node(Box box, TreeNodeRender middle, int index, Color color, int sibling)
		{
			if (index < box.backdrop.Count && box.backdrop[index] != null) return box.backdrop[index];
			TreeNodeRender node = TreeNodeRender.Instantiate().SetParent(middle);
			node.gameObject.name = "DrawerBackdrop";
			node.rectTransform.anchorMin = new Vector2(0f, 1f);
			node.rectTransform.anchorMax = new Vector2(0f, 1f);
			node.rectTransform.pivot = new Vector2(0f, 1f);
			node.image.sprite = null;
			node.image.color = color;
			node.image.raycastTarget = false;
			// Under the picture; what the game adds later (pin mask, marks) it adds last. A rim
			// goes to the very bottom, its face directly above it.
			node.rectTransform.SetSiblingIndex(sibling);
			if (index < box.backdrop.Count) box.backdrop[index] = node;
			else box.backdrop.Add(node);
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
