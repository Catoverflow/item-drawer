// Pa的全面性能优化包：模组兼容 (Workshop 3853670764) knows this mod's code: it compares twelve methods with
// fingerprints it carries, and where one differs it switches its fast path for drawers off until
// it is updated. This runs the add-on's own comparison on a build, and reads the mod's declaration
// to it (Api.Pa) with the add-on's own parser. "DRIFT": that method's code has changed.
// Run by check.sh when the add-on is installed.
using System; using System.IO; using System.Reflection;
public static class Pa {
  const BindingFlags ANY = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
  public static int Main(string[] a) {
    AppDomain.CurrentDomain.AssemblyResolve += (s, e) => {
      for (int i = 2; i < a.Length; i++) { string p = Path.Combine(a[i], new AssemblyName(e.Name).Name + ".dll"); if (File.Exists(p)) return Assembly.LoadFrom(p); }
      return null; };
    Assembly mod = Assembly.LoadFrom(a[0]), pa = Assembly.LoadFrom(a[1]);
    Type finger = pa.GetType("TraversalOptimizerCompat.SemanticIlFingerprint", true);
    MethodInfo full = finger.GetMethod("TryCompute", ANY), skeleton = finger.GetMethod("TryComputeSkeleton", ANY);
    Array baselines = (Array)pa.GetType("TraversalOptimizerCompat.ItemDrawerModule", true).GetField("Baselines", ANY).GetValue(null);
    int exact = 0, near = 0, drifted = 0;
    foreach (object b in baselines) {
      Type t = b.GetType();
      string member = (string)t.GetProperty("Member", ANY).GetValue(b), want = (string)t.GetProperty("SemanticSha256", ANY).GetValue(b), wantSkeleton = (string)t.GetProperty("SkeletonSha256", ANY).GetValue(b);
      int size = (int)t.GetProperty("IlSize", ANY).GetValue(b);
      string[] at = member.Split(':');
      Type type = mod.GetType(at[0]);
      MethodInfo method = type == null ? null : type.GetMethod(at[1], ANY | BindingFlags.DeclaredOnly);
      if (method == null) { drifted++; Console.WriteLine("DRIFT " + member + ": no such method"); continue; }
      object[] args = { method, null, 0 };
      bool ok = (bool)full.Invoke(null, args);
      if (ok && (int)args[2] == size && string.Equals((string)args[1], want, StringComparison.OrdinalIgnoreCase)) { exact++; Console.WriteLine("exact " + member); continue; }
      object[] more = { method, null };
      if (ok && (int)args[2] == size && (bool)skeleton.Invoke(null, more) && string.Equals((string)more[1], wantSkeleton, StringComparison.OrdinalIgnoreCase)) { near++; Console.WriteLine("near  " + member + " (skeleton only)"); continue; }
      drifted++; Console.WriteLine("DRIFT " + member + ": size " + args[2] + " against " + size);
    }
    Console.WriteLine("pa: " + exact + " exact, " + near + " skeleton, " + drifted + " drifted");
    // What the mod declares of itself, read by the add-on's own parser.
    MethodInfo declared = mod.GetType("ItemDrawer.Api", true).GetMethod("Pa", ANY);
    if (declared == null) { Console.WriteLine("pa: no declaration in this build"); return drifted > 0 ? 1 : 0; }
    Type declaration = pa.GetType("TraversalOptimizerCompat.SelfCompatDeclaration", true);
    object[] parse = { declared.Invoke(null, null), false };
    object parsed = declaration.GetMethod("Parse", ANY).Invoke(null, parse);
    string status = parsed == null ? null : (string)declaration.GetMethod("GetRegionPauseStatus", ANY).Invoke(parsed, new object[] { "tidy-idle-skip", true });
    string other = parsed == null ? null : (string)declaration.GetMethod("GetRegionPauseStatus", ANY).Invoke(parsed, new object[] { "start-drag-fastpath", true });
    Console.WriteLine("pa: declaration " + (parsed == null ? "REFUSED" : "read") + ((bool)parse[1] ? ", unsupported version" : "") + "; tidy-idle-skip: " + (status ?? "not paused") + "; start-drag-fastpath: " + (other ?? "not paused"));
    return drifted > 0 || status != "author-merged" || other != null ? 1 : 0;
  }
}
