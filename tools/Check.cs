// Puts every patch of the mod on the game's assembly, without the game, and says how each went.
// Run after a game update, before starting the game:  ./check.sh
// A patch on a method that uses engine calls at JIT time can fail here and still work in the
// game (at the time of writing: the two on HopperHelper); those are listed as known in check.sh.
using System; using System.Collections; using System.IO; using System.Reflection; using HarmonyLib;
public static class Check {
  public static int Main(string[] a) {
    string lib = a[0];
    AppDomain.CurrentDomain.AssemblyResolve += (s, e) => { string p = Path.Combine(lib, new AssemblyName(e.Name).Name + ".dll"); return File.Exists(p) ? Assembly.LoadFrom(p) : null; };
    Assembly.LoadFrom(Path.Combine(lib, "Assembly-CSharp.dll"));
    Assembly mod = Assembly.LoadFrom(a[1]);
    Type patches = mod.GetType("ItemDrawer.Patches", true);
    IEnumerable results = (IEnumerable)patches.GetMethod("Apply", BindingFlags.Static | BindingFlags.Public).Invoke(null, new object[] { new Harmony("offline-check") });
    int core = 0, soft = 0, ok = 0;
    foreach (object r in results) {
      Type t = r.GetType();
      string key = (string)t.GetField("key").GetValue(r), what = (string)t.GetField("what").GetValue(r), error = (string)t.GetField("error").GetValue(r);
      bool isCore = (bool)t.GetField("core").GetValue(r);
      if (error == null) { ok++; Console.WriteLine("ok    " + (isCore ? "core " : "soft ") + key); continue; }
      if (isCore) core++; else soft++;
      Console.WriteLine("FAIL  " + (isCore ? "core " : "soft ") + key + " (" + what + "): " + error);
    }
    Console.WriteLine(ok + " ok, " + core + " core failed, " + soft + " soft failed");
    return core > 0 ? 2 : (soft > 0 ? 1 : 0);
  }
}
