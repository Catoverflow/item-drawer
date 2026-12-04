// Runs the pile's arithmetic (Pile.Plan) without the game and compares it with figures worked
// out independently, by the script that draws the mod's pictures, for a dozen of the game's
// items; then the heap's (Thrown.Cast) on a small picture: straight, moved round the edge,
// turned, and kept to the drawer's cells.
// Run with ./check.sh. A "FAIL pile" line means the rule changed: if that was intended, take
// the new figures over here (and into the drawing script), otherwise it is a bug.
using System; using System.IO; using System.Reflection; using UnityEngine;
public static class LayCheck {
  // name, cells wide and high in pixels, the item's size, its middle from the cells' middle; then
  // what is expected: scale, upright, step, noise, where the middle goes.
  static readonly object[][] CASES = {
    new object[] { "coffee_bean", 16f, 16f, 16f, 15f, 0f, -0.5f,   0.80000f, 1, 2.00000f, 1.00000f, 0.00000f, 0.00000f },
    new object[] { "bloomberry_seed", 16f, 16f, 14f, 14f, 0f, 0f,   0.85714f, 1, 2.00000f, 1.00000f, 0.00000f, 0.00000f },
    new object[] { "battery100", 16f, 32f, 12f, 26f, 0f, 0f,   1.00000f, 1, 3.00000f, 1.00000f, 0.00000f, 0.00000f },
    new object[] { "wine_bottle", 16f, 64f, 16f, 60f, 0f, -1f,   0.87500f, 1, 4.00000f, 1.00000f, 0.00000f, 0.00000f },
    new object[] { "wine_berry", 32f, 32f, 24f, 29f, 0f, 0.5f,   1.00000f, 0, 4.00000f, 1.00000f, 0.00000f, 0.50000f },
    new object[] { "nutrifruit", 32f, 32f, 30f, 24f, 0f, 0f,   1.00000f, 1, 4.00000f, 1.00000f, 0.00000f, 0.00000f },
    new object[] { "kotton_fabric", 48f, 16f, 44f, 16f, 0f, 0f,   0.87500f, 0, 4.00000f, 1.00000f, 0.00000f, 0.00000f },
    new object[] { "toothpaste", 48f, 16f, 47f, 15f, -0.5f, -0.5f,   0.93333f, 0, 2.06667f, 1.00000f, 0.00000f, 0.00000f },
    new object[] { "electronic1", 48f, 32f, 46f, 30f, 0f, -1f,   0.95652f, 0, 2.00000f, 1.00000f, 0.00000f, -0.65217f },
    new object[] { "nuclear_waste", 48f, 64f, 36f, 58f, 0f, 0f,   1.00000f, 0, 4.00000f, 1.00000f, 0.00000f, 0.00000f },
    new object[] { "cheese", 32f, 32f, 26f, 27f, 0f, 0.5f,   1.00000f, 0, 3.00000f, 1.00000f, 0.00000f, 0.50000f },
    new object[] { "energy_drink", 16f, 32f, 14f, 30f, 0f, 0f,   0.93333f, 1, 2.00000f, 1.00000f, 0.00000f, 0.00000f },
  };
  static MethodInfo plan; static Type lay;
  static float F(object o, string field) { return (float)lay.GetField(field).GetValue(o); }
  static object Plan(Vector2 room, Vector2 solid, Vector2 off, bool ghost) {
    return plan.Invoke(null, new object[] { room, solid, off, ghost, 1 });
  }
  public static int Main(string[] a) {
    string lib = a[0];
    AppDomain.CurrentDomain.AssemblyResolve += (s, e) => { string p = Path.Combine(lib, new AssemblyName(e.Name).Name + ".dll"); return File.Exists(p) ? Assembly.LoadFrom(p) : null; };
    Assembly mod = Assembly.LoadFrom(a[1]);
    Type pile = mod.GetType("ItemDrawer.Pile", true);
    plan = pile.GetMethod("Plan", BindingFlags.Static | BindingFlags.Public); lay = pile.GetNestedType("Lay");
    int bad = 0, ok = 0;
    foreach (object[] c in CASES) {
      object got = Plan(new Vector2((float)c[1], (float)c[2]), new Vector2((float)c[3], (float)c[4]), new Vector2((float)c[5], (float)c[6]), true);
      Vector2 at = (Vector2)lay.GetField("at").GetValue(got); bool upright = (bool)lay.GetField("upright").GetValue(got);
      float[] have = { F(got, "scale"), upright ? 1 : 0, F(got, "step"), F(got, "noise"), at.x, at.y };
      bool same = true;
      for (int i = 0; i < have.Length; i++) if (Math.Abs(have[i] - Convert.ToSingle(c[7 + i])) > 0.0002f) same = false;
      if (same) ok++; else { bad++; Console.WriteLine("FAIL pile " + c[0] + ": scale " + have[0] + " upright " + have[1] + " step " + have[2] + " noise " + have[3] + " at " + have[4] + ", " + have[5]); }
    }
    // Off, nothing moves.
    object none = Plan(new Vector2(32, 32), new Vector2(24, 29), new Vector2(0, 0.5f), false);
    if (F(none, "scale") == 1f && (Vector2)lay.GetField("at").GetValue(none) == new Vector2(0, 0.5f)) ok++; else { bad++; Console.WriteLine("FAIL pile: the setting off, and the item moved"); }
    // The heap (Thrown.Cast) on a small picture whose every pixel is different.
    MethodInfo cast = mod.GetType("ItemDrawer.Thrown", true).GetMethod("Cast", BindingFlags.Static | BindingFlags.Public);
    const int W = 4, H = 4;
    Color[] source = new Color[W * H];
    for (int i = 0; i < source.Length; i++) source[i] = new Color(i / 16f, 1f - i / 16f, (i % 3) / 2f, 1f);
    bool[] every = { true }; Vector2 centre = new Vector2(2f, 2f);
    Func<float, Vector2, bool[], int, Color[]> heap = (angle, place, cell, columns) => (Color[])cast.Invoke(null, new object[] { source, W, H, centre, 1f, W, H, 1, new[] { angle }, new[] { place }, cell, columns, 1 });
    Func<Color[], Func<int, int, int>, bool> shows = (got, from) => { for (int y = 0; y < H; y++) for (int x = 0; x < W; x++) { int k = from(x, y); Color want = k < 0 ? new Color(0, 0, 0, 0) : source[k]; if ((Vector4)got[y * W + x] != (Vector4)want) return false; } return true; };
    // Lying straight in the middle it is the picture itself.
    if (shows(heap(0f, centre, every, 1), (x, y) => y * W + x)) ok++; else { bad++; Console.WriteLine("FAIL heap: straight and in the middle, it is not the picture"); }
    // Half a block to the right, what leaves on the right comes back on the left.
    if (shows(heap(0f, centre + new Vector2(2f, 0f), every, 1), (x, y) => y * W + (x + 2) % W)) ok++; else { bad++; Console.WriteLine("FAIL heap: moved half a block along, the picture did not come round"); }
    // A whole block up is the same as not moved.
    if (shows(heap(0f, centre + new Vector2(0f, 4f), every, 1), (x, y) => y * W + x)) ok++; else { bad++; Console.WriteLine("FAIL heap: moved a whole block, the picture is not where it was"); }
    // A quarter turn anticlockwise: what was on the right is at the top.
    if (shows(heap(90f, centre, every, 1), (x, y) => (H - 1 - x) * W + y)) ok++; else { bad++; Console.WriteLine("FAIL heap: a quarter turn did not turn the picture"); }
    // Nothing is drawn in a cell the drawer does not have.
    if (shows(heap(0f, centre, new[] { true, false }, 2), (x, y) => x < 2 ? y * W + x : -1)) ok++; else { bad++; Console.WriteLine("FAIL heap: drawn outside the drawer's cells"); }
    Console.WriteLine("pile: " + ok + " ok, " + bad + " failed");
    return bad > 0 ? 1 : 0;
  }
}
