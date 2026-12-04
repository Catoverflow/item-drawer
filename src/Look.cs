using System;
using System.Collections.Generic;
using UnityEngine;

namespace ItemDrawer
{
	// What the mod reads from a picture, once for each sprite: the hue and saturation of its
	// average colour and how near white it is (for the drawer's colours, see Backdrop), and
	// which part of it is not transparent (for the room the item needs, see Pile).
	internal sealed class Look
	{
		public float hue = 0.083f, saturation = 0.5f;   // brown, for a picture that cannot be read
		public float light = 0.3f;                      // how near white the picture is as a whole, 0 to 1
		public Rect solid = new Rect(0f, 0f, 1f, 1f);   // the part of the sprite that is not transparent, 0 to 1 each way from its bottom left
		public bool read;                               // the picture's pixels could be read

		static readonly Dictionary<int, Look> looks = new Dictionary<int, Look>();
		static readonly Look plain = new Look();

		// In the average, coloured pixels weigh more than grey ones and the dark outline is left out.
		public static Look Of(Sprite sprite)
		{
			if (sprite == null) return plain;
			int id = sprite.GetInstanceID();
			Look found;
			if (looks.TryGetValue(id, out found)) return found;
			found = plain;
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
					found = new Look { light = bright / seen, read = true };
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
	}
}
