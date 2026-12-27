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
    if (a.Length > 2) Signatures(results, a[2], a.Length > 3 && a[3] == "--update");
    return core > 0 ? 2 : (soft > 0 ? 1 : 0);
  }
  // The patches take the game's arguments by position: a method that keeps its name and gets other
  // parameters would be patched without complaint. Each target as it was when the patches were written
  // is in the file; --update records what is there now.
  static void Signatures(IEnumerable results, string file, bool update) {
    var now = new System.Collections.Generic.List<string>();
    foreach (object r in results) {
      Type t = r.GetType();
      MethodBase m = null;
      try { m = ((Func<MethodBase>)t.GetField("target", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(r))(); } catch (Exception) { }
      string line = (string)t.GetField("key").GetValue(r) + " = ";
      if (m == null) line += "gone";
      else {
        line += m.DeclaringType.FullName + "." + m.Name + "(";
        ParameterInfo[] ps = m.GetParameters();
        for (int i = 0; i < ps.Length; i++) line += (i > 0 ? ", " : "") + ps[i].ParameterType;
        line += ") : " + (m is MethodInfo ? ((MethodInfo)m).ReturnType.ToString() : "void") + (m.IsStatic ? " static" : "");
      }
      now.Add(line);
    }
    if (update) { File.WriteAllLines(file, now.ToArray()); Console.WriteLine("signatures: " + now.Count + " recorded"); return; }
    var was = new System.Collections.Generic.HashSet<string>(File.Exists(file) ? File.ReadAllLines(file) : new string[0]);
    int changed = 0;
    foreach (string line in now) { if (was.Contains(line)) continue; changed++; Console.WriteLine("CHANGED  signature " + line); }
    Console.WriteLine("signatures: " + (now.Count - changed) + " as recorded, " + changed + " changed");
  }
}
