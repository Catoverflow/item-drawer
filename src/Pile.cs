using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace ItemDrawer
{
	// How a drawer's item and the copies behind it lie in the drawer's cells (the settings
	// "Item ghost").
	//
	// The stack behind the picture: one copy for a drawer of two, two from three up, each
	// darker than the one before. The drawer is seen head-on, like everything the game draws,
	// so the pile shows as copies that do not lie quite straight behind the item: one stands
	// out to one side of it and the next to the other, upwards and downwards or to the left
	// and the right, and each is a little out of line the other way. Which way round is fixed
	// for the drawer.
	//
	// The pile needs room inside the drawer's cells, and what counts as the item is the part
	// of its picture that is not transparent (Look.solid). At least ALONG pixels stay free on
	// either side of the item in the direction the pile runs, and ACROSS on either side the
	// other way. An item that leaves that much of its cells empty already is drawn as it is.
	// One that does not is drawn smaller, by as much as makes the room: a fixed number of
	// pixels, so the larger the item, the less it shrinks (never under SMALLEST, which is what
	// a picture that fills one cell needs). The pile runs the way that takes less shrinking:
	// up and down for a bottle, which fills its cells from side to side, left and right for a
	// roll of fabric. If both take the same, the way with more room, then upright.
	//
	// A copy stands out by all the room there is on its side, up to FURTHEST: an item with
	// space around it shows its pile plainly without being made any smaller. Along the pile
	// the item sits in the middle of its cells; across, it is moved only as far as ACROSS
	// asks. The scale is the same for every count, so a drawer does not change as it fills.
	// The game's pixels are not kept on their grid for this: a drawer's picture is the one
	// thing here that need not line up with anything.
	//
	// Two halves. Plan is arithmetic on numbers and nothing else: it can be run without the
	// game (tools/Lay.cs, ./check.sh). Draw puts a plan on the game's nodes. What is scaled
	// is the node that turns the picture: it holds the picture, what the item draws on its
	// picture and the copies, so they move as one; the frame and the count are outside it.
	// The picture at the mouse while a drawer is dragged is the plain one, full size.
	//
	// With the setting "I am ERROR" the drawer's picture is a heap that holds the copies
	// already (see Thrown): then nothing is done here but to leave the picture as it is.
	internal static class Pile
	{
		const float ALONG = 2f;       // pixels kept free on either side of the item, the way the pile runs
		const float ACROSS = 1f;      // and the other way
		const float FURTHEST = 4f;    // a copy stands out by the room on its side, up to this
		const float NOISE = 1f;       // and is out of line across by up to this
		const float SMALLEST = 0.75f;
		public const float DARKER = 0.22f;

		// How the item and its copies lie. Lengths are in the units of the picture's rectangle,
		// in the picture's own frame (before the item is turned or mirrored on the screen).
		public struct Lay
		{
			public float scale;     // how large the picture is drawn
			public Vector2 at;      // where the item's middle is, from the middle of its cells
			public bool upright;    // the pile runs up and down; otherwise left and right
			public float step;      // how far a copy stands out along the pile
			public float noise;     // and out of line across it
		}

		// ------------------------------------------------------------------------------
		// The plan
		// ------------------------------------------------------------------------------

		// room: the picture's rectangle. solid, off: the size of the item in it and where the
		// item's middle is from the rectangle's middle. px: an art pixel in the rectangle's
		// units. Without ghost the item is where it is, as large as it is.
		public static Lay Plan(Vector2 room, Vector2 solid, Vector2 off, bool ghost, int px)
		{
			Lay lay = new Lay { scale = 1f, at = off, upright = true };
			if (!ghost) return lay;
			if (solid.x > 0f && solid.y > 0f)
			{
				float up = Fits(room, solid, true, px), level = Fits(room, solid, false, px);
				lay.upright = up > level || (up == level && room.y - solid.y >= room.x - solid.x);
				lay.scale = Mathf.Max(SMALLEST, lay.upright ? up : level);
			}
			// What is free on either side with the item in the middle of its cells.
			Vector2 slack = 0.5f * (room - solid * lay.scale);
			float most = lay.upright ? slack.y : slack.x, other = lay.upright ? slack.x : slack.y;
			lay.step = Mathf.Clamp(most, 0f, FURTHEST * px);
			lay.noise = Mathf.Clamp(other, 0f, NOISE * px);
			// The middle along the pile; across it, where the item is once the picture is drawn
			// smaller about its own middle, or the nearest place that leaves ACROSS free.
			float keep = Mathf.Min(ACROSS * px, other);
			Vector2 shrunk = lay.scale * off;
			if (lay.upright) lay.at = new Vector2(Within(shrunk.x, keep - slack.x, slack.x - keep), 0f);
			else lay.at = new Vector2(0f, Within(shrunk.y, keep - slack.y, slack.y - keep));
			return lay;
		}

		// Where a copy's middle is from the item's, on the screen (in the picture's frame, in
		// its rectangle's units). Fixed for the drawer: to which side the nearer copy stands
		// out and to which side it is out of line; the copy behind it takes the other side each
		// time. Out of line by half the noise to all of it.
		public static Vector2 Offset(Lay lay, int seed, int copy)
		{
			uint coin = Hash(seed, 0);
			float lean = (coin & 1u) == 0u ? -1f : 1f, sway = (coin & 2u) == 0u ? -1f : 1f, side = copy == 0 ? 1f : -1f;
			float amiss = side * sway * (0.5f + 0.5f * (Hash(seed, copy + 1) % 1000u) / 999f) * lay.noise;
			return lay.upright ? new Vector2(amiss, side * lean * lay.step) : new Vector2(side * lean * lay.step, amiss);
		}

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

		// A vector turned by an angle in degrees, anticlockwise.
		static Vector2 Turned(Vector2 v, float degrees)
		{
			float angle = degrees * Mathf.Deg2Rad, cos = Mathf.Cos(angle), sin = Mathf.Sin(angle);
			return new Vector2(cos * v.x - sin * v.y, sin * v.x + cos * v.y);
		}

		// A number fixed for a drawer and one of its copies.
		public static uint Hash(int seed, int index)
		{
			uint hash = unchecked((uint)seed * 2654435761u + (uint)(index + 1) * 40503u);
			hash ^= hash >> 15;
			hash = unchecked(hash * 2246822519u);
			hash ^= hash >> 13;
			return hash;
		}

		// ------------------------------------------------------------------------------
		// On the game's nodes
		// ------------------------------------------------------------------------------

		// What the copies were last laid out for: laid out again only when one of these has
		// changed. A drawer is redrawn every time it moves.
		public struct Laid
		{
			public int sprite, copies;
			public Lay lay;
			public Vector2 middle, size;
			public bool proportions;

			public bool Same(Laid other)
			{
				return sprite == other.sprite && copies == other.copies && middle == other.middle && size == other.size && proportions == other.proportions
					&& lay.scale == other.lay.scale && lay.at == other.lay.at && lay.upright == other.lay.upright && lay.step == other.lay.step && lay.noise == other.lay.noise;
			}
		}

		public static void Draw(Box box, GameItemElement drawer, int px, bool visible)
		{
			TreeNodeRender picture = drawer.background, rotator = drawer.rotator;
			Sprite sprite = picture != null && picture.image != null ? picture.image.sprite : null;
			if (rotator == null) return;
			// A heap holds its copies already and fills its cells as it is.
			bool ghost = sprite != null && drawer.middle != null && Options.Ghost && !Thrown.Shown(box, sprite);
			RectTransform turner = rotator.rectTransform;
			// Where the game put the node; the game itself never moves it. Its scale and its
			// angle the game sets when the item is turned or mirrored: 1, or -1 across for a
			// mirrored item, and a quarter turn for each step of the item's.
			if (box.pictureHome == null) box.pictureHome = turner.anchoredPosition;
			Vector2 place = box.pictureHome.Value;
			float mirror = turner.localScale.x < 0f ? -1f : 1f;
			float quarters = 90f * drawer.modifiedShape.orientation;
			Lay lay = new Lay { scale = 1f, upright = true };
			// The picture's middle in the turning node, and the item's middle from there.
			Vector2 centre = Vector2.zero, off = Vector2.zero;
			if (ghost)
			{
				RectTransform from = picture.rectTransform;
				Vector2 room = from.rect.size, solid;
				Solid(picture.image, sprite, room, out solid, out off);
				centre = (Vector2)from.localPosition + Vector2.Scale(new Vector2(0.5f, 0.5f) - from.pivot, room);
				lay = Plan(room, solid, off, ghost, px);
				// The node is scaled about its pivot, a corner of the item, which would pull the
				// picture towards that corner: moved back so that the picture shrinks about its
				// middle, and then by what the item has to move, in its own frame.
				Vector2 move = (1f - lay.scale) * centre + (lay.at - lay.scale * off);
				move.x *= mirror;
				place += Turned(move, quarters);
			}
			Vector3 size = new Vector3(mirror * lay.scale, lay.scale, 1f);
			if (turner.localScale != size) turner.localScale = size;
			if (turner.anchoredPosition != place) turner.anchoredPosition = place;
			// The game copies this node's scale to the one at the mouse on every redraw: the
			// picture dragged is the plain one.
			if (drawer.fakeRotator != null)
			{
				RectTransform held = drawer.fakeRotator.rectTransform;
				Vector3 plain = new Vector3(held.localScale.x < 0f ? -1f : 1f, 1f, 1f);
				if (held.localScale != plain) held.localScale = plain;
			}

			int wanted = ghost && visible ? Mathf.Clamp(box.count - 1, 0, 2) : 0;
			if (wanted == 0)
			{
				if (box.laid.copies != 0) Backdrop.Hide(box.copies, 0);
				box.laid = new Laid();
				return;
			}
			Laid now = new Laid { sprite = sprite.GetInstanceID(), copies = wanted, lay = lay, middle = centre, size = picture.rectTransform.sizeDelta, proportions = picture.image.preserveAspect };
			if (now.Same(box.laid) && box.copies.Count >= wanted) return;
			box.laid = now;
			for (int i = 0; i < wanted; i++)
			{
				RectTransform from = picture.rectTransform;
				TreeNodeRender copy = Copy(box, rotator, i);
				RectTransform to = copy.rectTransform;
				to.anchorMin = from.anchorMin;
				to.anchorMax = from.anchorMax;
				to.pivot = new Vector2(0.5f, 0.5f);
				to.sizeDelta = from.sizeDelta;
				// In the units of the node the copies hang in, which is drawn at lay.scale.
				Vector2 middle = centre + Offset(lay, drawer.uniqueId, i) / lay.scale;
				to.localPosition = new Vector3(middle.x, middle.y, from.localPosition.z);
				Image image = copy.image;
				image.sprite = sprite;
				image.type = Image.Type.Simple;
				image.preserveAspect = picture.image.preserveAspect;
				float shade = 1f - DARKER * (i + 1);
				image.color = new Color(shade, shade, shade, 1f);
				image.enabled = true;
			}
			Backdrop.Hide(box.copies, wanted);
		}

		// How much of its rectangle a picture covers: the size of the part that is not
		// transparent and where the middle of that part lies from the rectangle's middle, in the
		// rectangle's units. All of the rectangle for a picture whose pixels cannot be read.
		static void Solid(Image image, Sprite sprite, Vector2 room, out Vector2 size, out Vector2 off)
		{
			Rect part = Look.Of(sprite).solid;
			// The sprite as it is drawn in the rectangle: over all of it, or with its own
			// proportions, in the middle (a picture that was fitted, see Backdrop.Fit).
			Vector2 drawn = room;
			Rect whole = sprite.rect;
			if (image.preserveAspect && whole.width > 0f && whole.height > 0f) drawn = whole.size * Mathf.Min(room.x / whole.width, room.y / whole.height);
			size = Vector2.Scale(part.size, drawn);
			off = Vector2.Scale(part.center - new Vector2(0.5f, 0.5f), drawn);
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
	}
}
