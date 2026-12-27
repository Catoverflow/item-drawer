// Game methods whose logic the mod follows in its own code (tools/mirrors.txt): says which of them
// are no longer what they were when the mod's side was last read against them.
// A changed one: read the game's method and the place named beside it, then record the new state:
//   ./check.sh --update     (this build only)     ./check.sh --also     (this build as well: beta and default differ)
// A method's state is its code with names for what it refers to, its nameless methods included, so
// that a build which only moves things about gives the same.
using System; using System.Collections.Generic; using System.Globalization; using System.IO; using System.Linq; using System.Reflection; using System.Reflection.Emit;
using System.Security.Cryptography; using System.Text; using System.Text.RegularExpressions; using HarmonyLib;
public static class Mirror {
  const BindingFlags ANY = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
  // The compiler numbers what it names itself; the numbers shift when something is added elsewhere in the class.
  static string Plain(string name) { return name != null && (name.IndexOf('<') >= 0 || name.StartsWith("CS$")) ? Regex.Replace(name, "[0-9]+", "#") : name; }
  static string Name(Type t) { return t == null ? "" : Plain(t.FullName ?? t.Name); }
  static string Name(MethodBase m) { return Name(m.DeclaringType) + "::" + Plain(m.Name) + "(" + string.Join(",", m.GetParameters().Select(p => Name(p.ParameterType)).ToArray()) + ")"; }
  static bool Nameless(MethodBase m, Type home) {
    if (m.Name.IndexOf('<') < 0 && (m.DeclaringType == null || m.DeclaringType.Name.IndexOf('<') < 0)) return false;
    for (Type t = m.DeclaringType; t != null; t = t.DeclaringType) if (t == home) return true;
    return false;
  }
  static void Write(MethodBase method, Type home, StringBuilder to, HashSet<MethodBase> seen) {
    if (!seen.Add(method)) return;
    List<CodeInstruction> code = PatchProcessor.GetOriginalInstructions(method);
    Dictionary<Label, int> at = new Dictionary<Label, int>();
    for (int i = 0; i < code.Count; i++) foreach (Label label in code[i].labels) at[label] = i;
    List<MethodBase> inner = new List<MethodBase>();
    foreach (CodeInstruction step in code) {
      to.Append(step.opcode.Name).Append(' ');
      object o = step.operand;
      if (o is MethodBase) { to.Append(Name((MethodBase)o)); if (Nameless((MethodBase)o, home)) inner.Add((MethodBase)o); }
      else if (o is FieldInfo) to.Append(Name(((FieldInfo)o).DeclaringType)).Append("::").Append(Plain(((FieldInfo)o).Name));
      else if (o is Type) to.Append(Name((Type)o));
      else if (o is Label) to.Append('@').Append(at[(Label)o]);
      else if (o is Label[]) to.Append(string.Join(",", ((Label[])o).Select(l => "@" + at[l]).ToArray()));
      else if (o is LocalBuilder) to.Append("local ").Append(((LocalBuilder)o).LocalIndex).Append(' ').Append(Name(((LocalBuilder)o).LocalType));
      else if (o is string) to.Append('"').Append((string)o).Append('"');
      else if (o is IFormattable) to.Append(((IFormattable)o).ToString(null, CultureInfo.InvariantCulture));
      else if (o != null) to.Append(o);
      to.Append('\n');
    }
    foreach (MethodBase one in inner) { to.Append("-- ").Append(Plain(one.Name)).Append('\n'); Write(one, home, to, seen); }
  }
  static string State(Type type, string name) {
    List<MethodBase> found = type.GetMethods(ANY).Where(m => m.Name == name).Cast<MethodBase>().OrderBy(m => Name(m), StringComparer.Ordinal).ToList();
    if (found.Count == 0) return null;
    StringBuilder text = new StringBuilder();
    foreach (MethodBase method in found) { text.Append("== ").Append(Name(method)).Append('\n'); Write(method, type, text, new HashSet<MethodBase>()); }
    using (SHA256 sha = SHA256.Create()) return string.Concat(sha.ComputeHash(Encoding.UTF8.GetBytes(text.ToString())).Take(8).Select(b => b.ToString("x2")).ToArray());
  }
  public static int Main(string[] a) {
    string lib = a[0], file = a[1], mode = a.Length > 2 ? a[2] : "";
    AppDomain.CurrentDomain.AssemblyResolve += (s, e) => { string p = Path.Combine(lib, new AssemblyName(e.Name).Name + ".dll"); return File.Exists(p) ? Assembly.LoadFrom(p) : null; };
    Assembly game = Assembly.LoadFrom(Path.Combine(lib, "Assembly-CSharp.dll"));
    string[] lines = File.ReadAllLines(file);
    int same = 0, changed = 0;
    for (int i = 0; i < lines.Length; i++) {
      if (lines[i].Trim().Length == 0 || lines[i].StartsWith("#")) continue;
      string[] part = lines[i].Split('|').Select(x => x.Trim()).ToArray();
      string[] method = part[0].Split(new[] { "::" }, StringSplitOptions.None);
      List<string> known = part[1].Split(',').Select(x => x.Trim()).Where(x => x.Length > 0).ToList();
      Type type = game.GetType(method[0]);
      string now;
      try { now = type == null ? null : State(type, method[1]); }
      catch (Exception e) { now = null; Console.WriteLine("FAIL  mirror " + part[0] + ": " + e.GetBaseException().Message); }
      if (now != null && known.Contains(now)) { same++; continue; }
      if (now != null && mode == "--update") known = new List<string> { now };
      else if (now != null && mode == "--also") known.Add(now);
      else { changed++; Console.WriteLine("CHANGED  " + part[0] + (now == null ? " is gone" : "") + ": read it against " + part[2]); continue; }
      lines[i] = part[0] + " | " + string.Join(", ", known.ToArray()) + " | " + part[2];
      same++;
    }
    if (mode == "--update" || mode == "--also") File.WriteAllLines(file, lines);
    Console.WriteLine("mirrors: " + same + " as recorded, " + changed + " changed");
    return changed > 0 ? 1 : 0;
  }
}
