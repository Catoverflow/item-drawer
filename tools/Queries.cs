using System.Collections.Generic;
// Exercise the compiled gesture selector and target postfixes with controlled game queries.
// Harmony stubs only the surrounding engine-dependent predicates; Which and the guard are real.
using System;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.Serialization;
using System.Threading;
using HarmonyLib;

public static class QueryCheck
{
    delegate void Postfix(GameItem source, GameItem target, ref bool result);
    static Assembly mod;
    static Func<GameItem, GameItem, bool> wants, asked, enter, contains;
    static Action<GameItem, GameItem> leave;
    static Postfix may, can;
    static GameItem stored, nestedSource, nestedTarget;
    static bool hasStored, throwInFeed, nestInFeed, pair, nestedResult;
    static int slots, slotMode, passed;
    // slotMode 2: an item takes others into its grids when the test says so.
    static bool holds;
    public static bool Would(ref bool __result) { __result = holds; return false; }

    static MethodInfo Method(string type, string name)
    {
        return mod.GetType("ItemDrawer." + type, true).GetMethod(name,
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
    }
    static T Bind<T>(string type, string name) where T : class
    {
        return Delegate.CreateDelegate(typeof(T), Method(type, name)) as T;
    }
    static void Stub(Harmony h, MethodBase original, string prefix)
    {
        h.Patch(original, prefix: new HarmonyMethod(typeof(QueryCheck).GetMethod(prefix)));
    }
    static GameItem Item(string id)
    {
        var item = (GameItemElement)FormatterServices.GetUninitializedObject(typeof(GameItemElement));
        item.identifier = id;
        return item;
    }
    static void Check(bool yes, string name)
    {
        if (!yes) throw new Exception("FAIL query: " + name);
        passed++;
        Console.WriteLine("ok query: " + name);
    }

    public static bool No(ref bool __result) { __result = false; return false; }
    public static bool Yes(ref bool __result) { __result = true; return false; }
    public static bool Pair(ref bool __result) { __result = pair; return false; }
    static bool owned, itemSays;
    public static bool Owned(ref bool __result) { __result = owned; return false; }
    public static bool ItemSays(ref bool __result) { __result = itemSays; return false; }
    static bool takesDrawer, takesStored; static GameItem berriesInDrawer;
    public static bool GridTakes(GameItem __0, ref bool __result) { __result = __0 == berriesInDrawer ? takesStored : takesDrawer; return false; }
    static readonly List<GameItem> fed = new List<GameItem>();
    public static bool CountFeed(GameItem __0, ref bool __result) { fed.Add(__0); __result = true; return false; }
    static bool usable2, fits, asOne, room, usedUp; static GameItem frame, single, usedOn; static int uses, putBack;
    public static bool FitsKind(ref bool __result) { __result = fits; return false; }
    public static bool MayUse(GameItem __0, ref bool __result) { asOne = __0.unitCount == 1; __result = usable2; return false; }
    public static bool UseOn(GameItem __0) { uses++; usedOn = __0; if (usedUp) __0.unitCount = 0; return false; }
    public static bool TakeOut(ref GameItem __result) { __result = single; return false; }
    static GameItem rest; static int rejoined;
    static bool joins;
    public static bool JoinsKind(ref bool __result) { __result = joins; return false; }
    public static bool Lying(ref GameItem __result) { __result = single; return false; }
    public static bool SplitOff(GameItem __instance, int __0, ref GameItem __result) { rest = Item(__instance.identifier); rest.unitCount = __0; __instance.unitCount -= __0; __result = rest; return false; }
    public static bool Rejoined(GameItem __1, GameItem __2) { rejoined++; if (__1.unitCount > 0) __1.unitCount += __2.unitCount; return false; }
    public static bool PutDown(GameItem __0, ref bool __result) { if (room) __0.parentInventory = (GameInventory)FormatterServices.GetUninitializedObject(typeof(GameSlotInventory)); __result = room; return false; }
    static int lastAmount;
    public static bool Many(GameItem __instance, ref int __result) { __result = __instance.unitCount; return false; }
    public static bool Quiet() { return false; }
    static bool dragging = true;
    public static bool IsDragging(ref bool __result) { __result = dragging; return false; }
    public static bool PutBack(GameItem __1, int __2, ref int __result) { putBack++; lastAmount = __2; __1.parentInventory = (GameInventory)FormatterServices.GetUninitializedObject(typeof(GameSlotInventory)); __result = 0; return false; }
    static bool linked, known, dissolves;
    public static bool IsLinked(ref bool __result) { __result = linked; return false; }
    public static bool IsKnown(ref bool __result) { __result = known; return false; }
    public static bool CanDissolve(ref bool __result) { __result = dissolves; return false; }
    public static bool Stored(ref GameItem __result) { __result = hasStored ? stored : null; return false; }
    public static bool Feed(ref GraphNodeStorage __result)
    {
        if (throwInFeed) throw new InvalidOperationException("query test");
        if (nestInFeed)
        {
            nestInFeed = false;
            nestedResult = wants(nestedSource, nestedTarget);
        }
        __result = null;
        return false;
    }
    public static bool Slot(GameItem __instance, GameItem item, ref bool __result)
    {
        slots++;
        if (slotMode == 2) __result = holds;
        else if (slotMode == 0) __result = true;
        else if (slots > 32) __result = false; // Bound the unfixed reproduction, never overflow the host.
        else
        {
            bool inner = false;
            may(item, __instance, ref inner); // Same back-edge as Artisan's inventory-slot postfix.
            // Artisan only changes an initially successful slot check to false when
            // MayTarget and CanTarget both allow use; this fixture allows CanTarget.
            __result = !inner;
        }
        return false;
    }

    public static int Main(string[] args)
    {
        mod = Assembly.LoadFrom(args[0]);
        var h = new Harmony("item-drawer-query-check");
        wants = Bind<Func<GameItem, GameItem, bool>>("Gestures", "Wants");
        // The pair the mod has said yes to. (Asked is what CanTarget asks, and may say yes itself.)
        asked = Bind<Func<GameItem, GameItem, bool>>("Gestures", Method("Gestures", "Mine") != null ? "Mine" : "Asked");
        may = Bind<Postfix>("MayTargetPatch", "Postfix");
        can = Bind<Postfix>("CanTargetPatch", "Postfix");
        // These fixtures avoid Unity native calls and choose which real Which branch runs.
        Stub(h, Method("Gestures", "Fed"), "Feed");
        Stub(h, Method("Gestures", "Absorbs"), "No");
        Stub(h, Method("Hoppers", "Links"), "No");
        Stub(h, Method("Gestures", "Merges"), "No");
        Stub(h, Method("Gestures", "Pairs"), "Pair");
        Stub(h, Method("Gestures", "Applies"), "Yes");
        Stub(h, Method("Gestures", "Dragging"), "IsDragging");
        Stub(h, Method("Drawer", "Inert"), "No");
        Stub(h, Method("Drawer", "StoredIn"), "Stored");
        Stub(h, typeof(GeneralHelper).GetMethod("MayPlayerInsertInto", new[] { typeof(GameItem) }), "Yes");
        Stub(h, typeof(GameItem).GetMethod("MayHaveValidInventorySlot"), "Slot");
        var a = Item("sealed_pack"); var b = Item("packaging_machine");
        var c = Item("sealed_pack"); stored = Item("stored_material");
        bool fixedVersion = mod.GetType("ItemDrawer.TargetQueries") != null;

        slotMode = 1; slots = 0;
        bool result = false;
        may(a, b, ref result);
        if (!fixedVersion)
            Check(slots == 33, "baseline reproduces recursive slot/target queries (bounded at 33)");
        else
        {
            Check(slots == 0 && !result, "ordinary pack skips the slot query entirely");
            enter = Bind<Func<GameItem, GameItem, bool>>("TargetQueries", "Enter");
            contains = Bind<Func<GameItem, GameItem, bool>>("TargetQueries", "Contains");
            leave = Bind<Action<GameItem, GameItem>>("TargetQueries", "Leave");
            a.identifier = c.identifier = "item_drawer";
            hasStored = true; slots = 0; result = false;
            may(a, b, ref result);
            Check(slots == 1 && !result && !asked(a, b), "drawer query back-edge terminates without inventing an action");
            Check(!contains(a, b), "completed query removes its marker");
            pair = true; result = false; may(a, b, ref result); pair = false;
            Check(result && asked(a, b), "successful outer gesture records its answer");
            Check(enter(a, b) && !enter(a, b), "only the identical active pair is refused");
            Check(enter(c, b) && enter(b, a), "same identifier and reversed pair remain distinct");
            leave(c, b); leave(b, a);
            result = false; may(a, b, ref result);
            Check(!result && asked(a, b), "nested MayTarget preserves incoming result and remembered answer");
            result = true; may(a, b, ref result);
            Check(result, "nested MayTarget preserves an existing true result");
            result = false; can(a, b, ref result);
            Check(!result, "nested CanTarget does not consume stale permission");
            Check(!wants(a, b) && contains(a, b), "direct repeated selection does not remove the outer marker");
            Exception threadError = null;
            var thread = new Thread(() => { try { if (!enter(a, b)) throw new Exception("shared guard"); leave(a, b); } catch (Exception e) { threadError = e; } });
            thread.Start(); thread.Join();
            Check(threadError == null && contains(a, b), "query markers are thread-local");
            leave(a, b);
            result = false; can(a, b, ref result);
            Check(result, "outer CanTarget still accepts the remembered permission");
            throwInFeed = true;
            bool threw = false;
            try { wants(a, b); } catch (InvalidOperationException) { threw = true; }
            finally { throwInFeed = false; }
            Check(threw && !contains(a, b), "exception clears the query marker");
            hasStored = false; pair = true; nestInFeed = true; nestedSource = c; nestedTarget = b;
            Check(wants(a, b) && nestedResult, "different pairs can make nested successful selections");
            pair = false; hasStored = true; slotMode = 0;
            Check(!wants(a, b), "accepting the whole drawer still takes priority over applying contents");
            // A drop the game keeps for a use of its own (MayTarget: yes) that it cannot do (CanTarget: no),
            // one full compacted block on another: a pair is the mod's all the same.
            var block = Item("block"); var other = Item("block");
            hasStored = false; pair = true; result = true; may(block, other, ref result);
            Check(result && !asked(block, other), "a drop the game keeps for itself is not asked of the mod");
            result = false; can(block, other, ref result);
            Check(result && asked(block, other), "which the game cannot do: a pair becomes a drawer");
            pair = false; result = true; may(block, other, ref result); result = false; can(block, other, ref result);
            Check(!result && !asked(block, other), "and what is no pair stays refused");
            hasStored = true;
            for (int i = 0; i < 1000; i++) { if (!enter(a, b)) throw new Exception("historical marker"); leave(a, b); }
            Check(!contains(a, b), "1000 sequential queries leave no history");
        }

        // Same controlled workload in separate processes for baseline and fixed assemblies.
        hasStored = false; pair = false; slotMode = 0;
        var batch = new GameItem[512];
        for (int i = 0; i < batch.Length; i++) batch[i] = Item("same_item_id");
        for (int i = 0; i < 20000; i++) wants(batch[i % batch.Length], b);
        var watch = new Stopwatch();
        long before = GC.GetAllocatedBytesForCurrentThread();
        watch.Start();
        for (int round = 0; round < 2000; round++)
            for (int i = 0; i < batch.Length; i++) wants(batch[i], b);
        watch.Stop();
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Console.WriteLine("query bench: " + (fixedVersion ? "fixed" : "baseline") + " 1024000 queries, " + watch.Elapsed.TotalMilliseconds.ToString("F2") + " ms, " + allocated + " bytes");
        if (fixedVersion)
        {
            Check(allocated == 0, "warmed bulk queries allocate zero managed bytes on host Mono");
            object active = mod.GetType("ItemDrawer.TargetQueries").GetField("active", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
            Check((int)active.GetType().GetProperty("Count").GetValue(active, null) == 0, "bulk queries retain no item pairs");
        }
        // The menu's Equip and Use: an item with no use of its own may be equipped from a
        // drawer, under the conditions the game asks of every item; one with a say answers itself.
        var usable = Bind<Func<GameItem, bool, bool>>("Gestures", "Usable");
        Stub(h, typeof(GeneralHelper).GetMethod("IsItemEffectivelyOwned", new[] { typeof(GameItem) }), "Owned");
        Stub(h, typeof(GameItem).GetMethod("MaySelectSlotItem"), "ItemSays");
        Stub(h, typeof(GameItem).GetMethod("CanSelectSlotItem"), "ItemSays");
        mod.GetType("ItemDrawer.Drawer", true).GetField("enabled", BindingFlags.Static | BindingFlags.Public).SetValue(null, true);
        var drawer = Item("item_drawer"); var plain = Item("filter");
        var somewhere = (GameInventory)FormatterServices.GetUninitializedObject(typeof(GameSlotInventory));
        drawer.parentInventory = somewhere;
        hasStored = true; stored = plain; owned = true; itemSays = false;
        Check(usable(drawer, false) && usable(drawer, true), "a drawer of an item with no use of its own can be equipped");
        hasStored = false;
        Check(!usable(drawer, false), "an empty drawer cannot be equipped");
        hasStored = true; owned = false;
        Check(!usable(drawer, false) && !usable(drawer, true), "a drawer that is not the player's cannot be equipped");
        owned = true; drawer.parentInventory = null;
        Check(!usable(drawer, false), "a drawer lying nowhere cannot be equipped");
        drawer.parentInventory = somewhere; plain.forceDisableUse = true;
        Check(!usable(drawer, false), "an item switched off for use stays off in a drawer");
        plain.forceDisableUse = false;
        plain.maySelectSlotItemFunc = (i, inv, slot) => true;
        Check(!usable(drawer, false), "an item with a say of its own answers no for the drawer");
        itemSays = true;
        Check(usable(drawer, false) && usable(drawer, true), "an item with a say of its own answers yes for the drawer");

        // Several drawers dropped at once on a machine's open grid that takes their items, not them.
        Stub(h, typeof(GameSlotInventory).GetMethod("MayHaveValidInventorySlot"), "GridTakes");
        var feeds = Bind<Func<GameItem, GameInventory, bool>>("Gestures", "Feeds");
        var machine = (GameInventory)FormatterServices.GetUninitializedObject(typeof(GameSlotInventory));
        hasStored = true; stored = berriesInDrawer = Item("berry"); takesDrawer = false; takesStored = true;
        Check(feeds(drawer, machine), "a grid that takes the items but not the drawer is fed");
        takesDrawer = true; Check(!feeds(drawer, machine), "a grid that takes the drawer itself gets the drawer");
        takesDrawer = false; takesStored = false; Check(!feeds(drawer, machine), "a grid that takes neither gets nothing");
        takesStored = true; hasStored = false; Check(!feeds(drawer, machine), "an empty drawer feeds nothing");
        hasStored = true;
        Stub(h, Method("Gestures", "Feed"), "CountFeed");
        Stub(h, Method("Drawer", "Gone"), "No"); // the bare items count as destroyed
        var dropType = mod.GetType("ItemDrawer.GroupDropPatch+Drop", true);
        object drop = Activator.CreateInstance(dropType);
        dropType.GetField("target").SetValue(drop, machine);
        var list = (List<KeyValuePair<GameItem, GameInventory>>)dropType.GetField("drawers").GetValue(drop);
        var still = Item("item_drawer"); still.parentInventory = somewhere;
        var moved = Item("item_drawer"); moved.parentInventory = machine;
        var second = Item("item_drawer"); second.parentInventory = somewhere;
        foreach (var one in new[] { still, moved, second }) list.Add(new KeyValuePair<GameItem, GameInventory>(one, somewhere));
        Method("GroupDropPatch", "Postfix").Invoke(null, new[] { drop });
        Check(fed.Count == 2 && fed[0] == still && fed[1] == second, "every drawer left where it was is unpacked, a moved one is not");
        Method("GroupDropPatch", "Postfix").Invoke(null, new object[] { null });
        Check(fed.Count == 2, "a drop without such drawers does nothing");

        // A gun part used on a drawer of gun frames: it is used on the stored frame where it lies,
        // the other frames set aside for that long.
        Stub(h, typeof(UnityEngine.ColorUtility).GetMethod("TryParseHtmlString"), "Yes"); // for HopperHelper's static fields
        Stub(h, typeof(HopperHelper).GetMethod("IsHopper", new[] { typeof(GameItem) }), "No");
        Stub(h, Method("Drawer", "Fits"), "FitsKind");
        Stub(h, typeof(GameItem).GetMethod("MayRemove"), "Yes");
        Stub(h, typeof(GameItem).GetMethod("MayTarget"), "MayUse");
        Stub(h, typeof(GameItem).GetMethod("CanTarget"), "MayUse");
        Stub(h, typeof(GameItem).GetMethod("Target"), "UseOn");
        Stub(h, Method("Drawer", "Take"), "TakeOut");
        Stub(h, Method("Gestures", "SetDown"), "PutDown");
        Stub(h, typeof(GraphUtils).GetMethod("TryAcceptAll", new[] { typeof(GraphNodeStorage), typeof(GameItem), typeof(int) }), "PutBack");
        var receives = Bind<Func<GameItem, GameItem, bool>>("Gestures", "Receives");
        var fillAll = Bind<Action<GameItem, GameItem, int>>("Gestures", "Fill");
        Action<GameItem, GameItem> receive = (from, onto) => fillAll(from, onto, 0);
        var part = Item("gun_part"); part.unitCount = 1; frame = Item("frame"); frame.unitCount = 30;
        // A gun frame takes nothing into itself.
        Stub(h, Method("Drawer", "WouldTake"), "Would");
        int slotModeBefore = slotMode; slotMode = 2; holds = false;
        hasStored = true; stored = frame; usable2 = true; fits = false;
        Check(receives(part, drawer) && asOne && frame.unitCount == 30, "asked as one frame, and the count is as before");
        usable2 = false; Check(!receives(part, drawer), "an item that cannot be used on a frame gets none");
        usable2 = true; fits = true; Check(!receives(part, drawer), "an item of the drawer's own kind goes in instead");
        fits = false; Check(!receives(part, plain), "only drawers give one out");
        hasStored = false; Check(!receives(part, drawer), "an empty drawer has none to give"); hasStored = true;
        object boxes = mod.GetType("ItemDrawer.Drawer").GetField("byItem", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public).GetValue(null);
        boxes.GetType().GetMethod("Add").Invoke(boxes, new object[] { drawer, FormatterServices.GetUninitializedObject(mod.GetType("ItemDrawer.Box", true)) });
        Stub(h, Method("Drawer", "Stored"), "Lying");
        Stub(h, typeof(GameItem).GetMethod("GetSplitItem", new[] { typeof(int) }), "SplitOff");
        Stub(h, Method("Drawer", "Rejoin"), "Rejoined");
        single = Item("frame"); single.unitCount = 30; room = true; usedUp = false;
        receive(part, drawer); Check(uses == 1 && usedOn == single && asOne && rest.unitCount == 29 && rejoined == 1 && single.unitCount == 30 && putBack == 0, "used on the stored frame as one, the other 29 set aside and handed back");
        single.unitCount = 30; usedUp = true;
        receive(part, drawer); Check(uses == 2 && rejoined == 2 && rest.unitCount == 29, "a frame that is used up: the rest is handed back all the same");
        single.unitCount = 1; usedUp = false; rest = null;
        receive(part, drawer); Check(uses == 3 && rejoined == 2 && rest == null, "a drawer of one: nothing to set aside");
        single.unitCount = 30; usable2 = false;
        receive(part, drawer); Check(uses == 3 && rejoined == 3, "what cannot be used on it is not, and the rest is handed back");
        usable2 = true;
        // A drawer of empty containers: what is dragged onto it goes into the one that comes out.
        holds = true; usable2 = false; room = true; fits = false; single = Item("bottle"); single.unitCount = 1; uses = 0; putBack = 0;
        Check(receives(part, drawer), "an item dragged onto a drawer of empty containers that take it gets one");
        receive(part, drawer); Check(putBack == 1 && uses == 0 && lastAmount == part.unitCount, "what is on the mouse goes into the container that came out, which is not used on it");
        // A click with the item equipped: one goes in, however many there are.
        dragging = false; single = Item("bottle"); single.unitCount = 1; putBack = 0; int all = part.unitCount; part.unitCount = 5;
        receive(part, drawer); Check(putBack == 1 && lastAmount == 1, "equipped and clicked, one goes into the container that came out");
        dragging = true; part.unitCount = all;
        // A drawer dragged with a split key: so many of its items, and no use even where there is one.
        var fill = Bind<Action<GameItem, GameItem, int>>("Gestures", "Fill");
        usable2 = true; single = Item("bottle"); single.unitCount = 1; putBack = 0;
        fill(part, drawer, 3); Check(putBack == 1 && uses == 0 && lastAmount == 3, "with a split key that many go in, and nothing is used");
        usable2 = false;
        holds = false; Check(!receives(part, drawer), "containers that do not take it give none");
        // Part of a drawer dragged with a split key and dropped on a machine's open grid that
        // takes its items and no drawer: that many go in loose, as a whole drawer's do.
        MethodInfo dropped = Method("Gestures", "Dropped"), removable = typeof(GameItem).GetMethod("MaxNumRemove", Type.EmptyTypes);
        MethodInfo insertable = typeof(GeneralHelper).GetMethod("MayPlayerInsertInto", new[] { typeof(GameInventory) }), sound = Method("Gestures", "Sound");
        Stub(h, removable, "Many"); Stub(h, insertable, "Yes"); Stub(h, sound, "Quiet");
        FieldInfo carried = mod.GetType("ItemDrawer.Gestures").GetField("partialCount");
        GameItem held = stored; stored = berriesInDrawer; stored.unitCount = 9; takesDrawer = false; takesStored = true; putBack = 0; lastAmount = 0;
        carried.SetValue(null, 5);
        dropped.Invoke(null, new object[] { drawer, null, machine, false });
        Check(putBack == 1 && lastAmount == 5, "part of a drawer on a machine's grid that takes its items and no drawer: that many go in loose");
        stored = held;
        foreach (MethodInfo one in new[] { removable, insertable, sound }) h.Unpatch(one, HarmonyPatchType.All, h.Id);
        // One chooser for a whole drawer and for part of one dragged with a split key.
        Stub(h, Method("Gestures", "Joins"), "JoinsKind");
        MethodInfo choose = Method("Gestures", "Choose");
        Func<GameItem, GameItem, int, string> deed = (from, onto, n) => choose.Invoke(null, new object[] { from, onto, n }).ToString();
        var another = Item("item_drawer");
        usable2 = true; hasStored = true; stored = frame; fits = false; dragging = true; pair = false;
        slotMode = 0;
        Check(deed(drawer, plain, 3) == "Feed", "part of a drawer on what takes the item: that many go in");
        slotMode = 2; holds = false; joins = true;
        Check(deed(drawer, plain, 3) == "Join", "part of a drawer on a loose item of the kind: a drawer of both");
        Check(deed(drawer, plain, 0) == "Apply", "the whole drawer there is used as its item (taking the item in is stubbed out)");
        joins = false;
        Check(deed(drawer, plain, 3) == "Apply", "part of a drawer on what its item can be used on: one is used, as with the whole drawer");
        Check(deed(another, drawer, 3) == "Receive" && deed(another, drawer, 0) == "Receive", "part of a drawer on a drawer whose item it can be used on: as with the whole drawer");
        pair = true;
        Check(deed(drawer, plain, 3) == "Apply" && deed(plain, plain, 0) == "Pair", "what only a whole item does (a pair, a link, taking in) is not asked of part of a drawer");
        pair = false;
        h.Unpatch(Method("Gestures", "Joins"), HarmonyPatchType.All, h.Id);
        usable2 = true; slotMode = slotModeBefore;
        h.Unpatch(Method("Drawer", "Fits"), HarmonyPatchType.All, h.Id);

        // Whether a drawer stays a drawer: Settle acts on it and withdraw reports it. The links,
        // the remembered item and the room to dissolve are stubbed; the rule is the mod's.
        Stub(h, Method("Hoppers", "Linked"), "IsLinked");
        Stub(h, Method("Kind", "Known"), "IsKnown");
        Stub(h, Method("Drawer", "Dissolves"), "CanDissolve");
        MethodInfo stays = Method("Drawer", "Stays");
        object box = FormatterServices.GetUninitializedObject(mod.GetType("ItemDrawer.Box", true));
        FieldInfo closing = box.GetType().GetField("closing");
        Func<GameItem, bool> Stays = item => (bool)stays.Invoke(null, new object[] { box, item });
        var berries = Item("berry");
        known = true; dissolves = true;
        berries.unitCount = 2;
        Check(Stays(berries), "a drawer of two stays");
        berries.unitCount = 1;
        Check(Stays(berries), "a drawer of one stays");
        closing.SetValue(box, true);
        Check(!Stays(berries), "a drawer of one being unloaded turns into its item");
        dissolves = false;
        Check(Stays(berries), "a drawer of one being unloaded whose item cannot take its place stays");
        dissolves = true;
        linked = true;
        Check(Stays(berries), "a linked drawer of one being unloaded stays until it is empty");
        closing.SetValue(box, false);
        Check(Stays(null), "an empty linked drawer stays");
        known = false;
        Check(!Stays(null), "an empty linked drawer that remembers no item goes");
        known = true; closing.SetValue(box, true);
        Check(!Stays(null), "an empty linked drawer the player unloaded goes");
        closing.SetValue(box, false); linked = false;
        Check(!Stays(null), "an empty drawer that is not linked goes");
        Console.WriteLine("queries: " + passed + " passed");
        return 0;
    }
}
