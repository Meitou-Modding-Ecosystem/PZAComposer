// PZA's Composer for Meitou: offline check of the built mod (author PZA, GPLv3 or later). Never shipped. It does not start the game.
// 1. Meitou's own manifest reader and rule set (CodeModManifest.Read, CodeModChecks.Check), the entry type, the Settings page's validation.
// 2. ComposerApi found and called by reflection exactly as a client mod does it: no Composer -> go; a peak waits in
//    the build-up and goes in the peak slot; Shown lists it; Tension / Phase / NextQuiet read; the drama setting; off -> every proposal a go;
//    the save round trip through a second world's system, and a damaged section starting a new curve.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Meitou.Content;
using Meitou.Simulation;
using PZA.Composer.Meitou;

static class P
{
    static int s_bad;
    static readonly List<string> s_log = [];

    static int Main(string[] a)
    {
        var m = Manifest(a[0]);
        Settings(m);
        Api();
        Console.WriteLine(s_bad == 0 ? "RESULT: PASS" : $"RESULT: FAIL ({s_bad})");
        return s_bad == 0 ? 0 : 1;
    }

    static void Expect(bool ok, string what)
    {
        Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {what}");
        if (!ok) s_bad++;
    }

    static CodeModManifest Manifest(string dir)
    {
        Console.WriteLine("== manifest");
        var m = CodeModManifest.Read(Path.Combine(dir, "meitou.json"));
        Console.WriteLine($"manifest: id={m.Id} api={m.ApiVersion} version={m.Version} entry={m.Entry} gameVersion={m.GameVersion}");
        Expect(CodeModManifest.IsValidId(m.Id) && m.Id == ComposerMod.Id, "manifest id is valid and matches ComposerMod.Id");
        foreach (var (ver, expectOk) in new[] { ("0.20.1", true), ("0.21.0", true), ("0.22.1", true), ("0.22.2", true), ("0.30.0", true), ("0.20.0", false) })
        {
            CodeModVersion.TryParse(ver, out var g);
            var problems = CodeModChecks.Check(new List<CodeModEntry> { new("PZAComposer", m, true) }, g);
            Expect((problems.Count == 0) == expectOk, $"CodeModChecks.Check against game {ver}: {(problems.Count == 0 ? "no problems" : string.Join("; ", problems.SelectMany(p => p.Value)))}");
        }
        foreach (var dll in m.Assemblies) Expect(File.Exists(Path.Combine(dir, dll)), $"staged {dll} present");
        Expect(File.Exists(Path.Combine(dir, "PZAComposer.mod")), "staged PZAComposer.mod present");
        var asm = typeof(ComposerMod).Assembly;
        Expect(File.ReadAllBytes(asm.Location).AsSpan().SequenceEqual(File.ReadAllBytes(Path.Combine(dir, m.Assemblies[0]))), "checked assembly is the staged one");
        var entry = asm.GetType(m.Entry);
        Expect(entry is not null && entry.IsPublic && typeof(Meitou.Modding.IMod).IsAssignableFrom(entry) && entry.GetConstructor(Type.EmptyTypes) is not null,
            $"entry {m.Entry} is a public IMod with a public parameterless constructor");
        Console.WriteLine("references: " + string.Join(", ", asm.GetReferencedAssemblies().Select(r => $"{r.Name} {r.Version}")));
        return m;
    }

    static void Settings(CodeModManifest m)
    {
        Console.WriteLine("== settings");
        var groupType = typeof(Meitou.Modding.IMod).Assembly.GetType("Meitou.Modding.ModSettingsGroup")!;
        var ctor = groupType.GetConstructors(BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Public).First(c => c.GetParameters().Length == 3);
        var s = new ComposerSettings();
        try
        {
            var g = (Meitou.Modding.ModSettingsGroup)ctor.Invoke(new object[] { m.Id, "PZAComposer", s });
            Expect(g.Settings.Count == 2, "ModSettingsGroup accepts the settings: " + string.Join(", ", g.Settings.Select(x => $"{x.Key}={x.Text}")));
            g.Settings.First(x => x.Key == "Drama").Set("harsh");
            Expect(s.DramaSetting == PZA.Composer.Drama.Harsh, "the page's Drama list sets harsh");
        }
        catch (TargetInvocationException e)
        {
            Expect(false, "ModSettingsGroup refused the settings: " + e.InnerException?.Message);
        }
    }

    // ---- the API by reflection, as a client sees it
    static Type? s_api;

    static object? Call(string name, params object[] args)
    {
        var m = s_api!.GetMethod(name, BindingFlags.Public | BindingFlags.Static, args.Select(x => x.GetType()).ToArray());
        if (m == null) { Expect(false, $"ComposerApi.{name}({string.Join(", ", args.Select(x => x.GetType().Name))}) found"); return null; }
        return m.Invoke(null, args);
    }

    static object? Get(string name) => s_api!.GetProperty(name, BindingFlags.Public | BindingFlags.Static)?.GetValue(null);

    static World? s_world;

    /// <summary>A world of the game's own type at <paramref name="hour"/>, and the system in it as the game runs it (Inputs first in a tick).</summary>
    static ComposerSystem In(ComposerSettings settings, double hour, Action<ComposerSystem>? load = null)
    {
        var sys = new ComposerSystem(settings, s_log.Add);
        load?.Invoke(sys);
        s_world = new World(new WorldSettings { StartHours = hour }, new OpenGroundWalkability((x, z) => 0f));
        sys.Inputs(s_world, new List<SimCommand>());
        return sys;
    }

    static IReadOnlyDictionary<string, object> Row(string id, double intensity, double now, string arc = "", string kind = "", double window = 48) =>
        (IReadOnlyDictionary<string, object>)Call("Propose", "check", id, kind.Length == 0 ? "k" + id : kind, arc.Length == 0 ? "a" + id : arc,
            intensity, false, now, now + window, 24.0, 1.0, 0, "check", now)!;

    static string Ask(string id, double intensity, double now, string arc = "", string kind = "")
    {
        if (s_world != null) s_world.GameHours = now;
        return Row(id, intensity, now, arc, kind)["Answer"].ToString()!;
    }

    static void Api()
    {
        Console.WriteLine("== ComposerApi by reflection");
        s_api = Type.GetType("PZA.Composer.Meitou.ComposerApi, PZAComposer.Meitou");
        Expect(s_api != null, "Type.GetType(\"PZA.Composer.Meitou.ComposerApi, PZAComposer.Meitou\") finds it");
        if (s_api == null) return;
        Expect(s_api.GetField("Version")?.GetValue(null) is int v && v >= 1, "Version is an int >= 1");
        Expect(Get("Active") is false && Ask("x", 99, 0) == "go", "no Composer in the world: inactive, every proposal a go");

        var settings = new ComposerSettings();           // normal: build-up 0-48 h, peak slot 48-72 h, relief 72-144 h
        var sys = In(settings, 0);
        Expect(Get("Active") is true && (string)Get("Drama")! == "normal" && (double)Get("Cap")! == 85, "a world's system: active, normal, cap 85");
        Expect(Ask("p", 70, 0) == "wait", "a peak (70 >= 63.75) proposed in the build-up waits (the curve starts at the first hour seen, 0)");
        Expect(s_log.Any(l => l.Contains("wait: check/p ")), "the log names the beat as source/id");
        Expect((string)Call("Phase", 10.0)! == "build" && (double)Call("NextQuiet", 10.0)! == 72, "Phase build, NextQuiet 72 h (the relief's start)");
        Expect(Ask("p", 70, 50) == "go", "the same peak goes in the peak slot");
        Expect(Ask("p2", 70, 52, kind: "other") == "wait", "a second peak in the same cycle waits");
        var shown = (IReadOnlyList<IReadOnlyDictionary<string, object>>)Call("Shown", 0L)!;
        Expect(shown.Count == 1 && (string)shown[0]["Id"] == "p" && (bool)shown[0]["Peak"] && (string)shown[0]["Phase"] == "peak", "Shown lists the peak once");
        Expect((string)shown[0]["Place"] == "", "Propose (no place): Shown's Place is empty");
        double t = (double)Call("Tension", 51.0)!;
        Expect(t > 60 && t < 70, $"Tension at 51 h is the peak faded one hour ({t:0.0})");
        Expect(Call("Ended", "check", "p", 53.0) is true && Call("Ended", "check", "nope", 53.0) is false, "Ended: true for an active beat, false otherwise");

        // save round trip into a second world's system
        Expect(Ask("q", 20, 60) == "go", "a small beat goes in the peak slot");
        using var ms = new MemoryStream();
        sys.Write(ms);
        In(new ComposerSettings(), 62, x => x.Read(new MemoryStream(ms.ToArray())));
        Expect(Ask("p3", 70, 62, kind: "third") == "wait", "after the load: still one peak per cycle (the saved cycle holds)");
        Expect(Math.Abs((double)Call("Tension", 61.0)! - 20 * Math.Pow(0.5, 1 / PZA.Composer.DramaSettings.For(PZA.Composer.Drama.Normal).HalfLifeHours)) < 1e-6, $"after the load: the small beat's tension, faded one hour ({(double)Call("Tension", 61.0)!:0.000} vs {20 * Math.Pow(0.5, 1 / PZA.Composer.DramaSettings.For(PZA.Composer.Drama.Normal).HalfLifeHours):0.000}; {Call("Summary", 61.0)})");
        var bytes = ms.ToArray();
        In(new ComposerSettings(), 5, x => x.Read(new MemoryStream(bytes[..^3])));
        Expect(Ask("z", 20, 5) == "go" && s_log.Any(l => l.Contains("could not be read")), "a damaged section: a line, and a new curve from the hour it was found");

        // a place (version 2), in a fresh world
        In(new ComposerSettings(), 0);
        var at = (IReadOnlyDictionary<string, object>)Call("ProposeAt", "check", "w1", "kw", "aw", 5.0, false, 0.0, 48.0, 24.0, 1.0, 0, "check", "  town:17  ", 0.0)!;
        Call("ProposeAt", "check", "w2", "kw2", "aw2", 5.0, false, 0.0, 48.0, 24.0, 1.0, 0, "check", new string('x', 300), 0.0);
        var shown2 = (IReadOnlyList<IReadOnlyDictionary<string, object>>)Call("Shown", 0L)!;
        Expect((string)at["Answer"] == "go" && shown2.Count == 2 && (string)shown2[0]["Place"] == "town:17" && ((string)shown2[1]["Place"]).Length == 120,
            "ProposeAt: Shown carries the place, trimmed, and cut to 120 characters");
        Expect(Call("Ended", "check", "w1", 0.0) is true && Call("Ended", "check", "w2", 0.0) is true, "the two place beats end");

        OwnClock();

        settings.Enabled = false;
        s_world = null;
        var off = new ComposerSystem(settings, s_log.Add);
        Expect(Get("Active") is false && Ask("w", 99, 0) == "go", "switched off: inactive, every proposal a go");
        Console.WriteLine("log lines: " + s_log.Count);
        foreach (var l in s_log.Take(8)) Console.WriteLine("  log: " + l);
    }

    /// <summary>The server lab of 2026-12-28: the world began at hour 34 and Supply Lines' own clock at 0.</summary>
    static void OwnClock()
    {
        Console.WriteLine("== a mod with its own clock (server lab, 2026-12-28)");
        var sys = In(new ComposerSettings(), 34);
        sys.SlowWorld(s_world!);
        s_world!.GameHours = 52;
        var v = Row("siege", 75, 18, window: 36);
        Expect((string)v["Answer"] == "wait" && ((string)v["Why"]).Contains("the peak comes later") && Math.Abs((double)v["RetryAt"] - 48) < 1e-9,
            $"asked at game hour 52, its hour 18: {v["Answer"]}, {v["Why"]}, RetryAt {v["RetryAt"]} (its hour 48 = game hour 82; 0.2.2 said \"relief: quiet now\" until 34)");
        Expect(s_log.Any(l => l.Contains("check keeps its own clock (hour 18 at game hour 52)")), "the log says once that the mod keeps its own clock");
        Expect(s_log[^1].Contains("now 52, ask again at 82"), "the wait line gives the hour now and a later one: " + s_log[^1]);
        s_world.GameHours = 82;
        Expect((string)Row("siege2", 75, 48)["Answer"] == "go", "asked in the peak slot by its own clock: go");
        var shown = (IReadOnlyList<IReadOnlyDictionary<string, object>>)Call("Shown", 0L)!;
        Expect(shown.Count == 1 && (double)shown[0]["Hours"] == 82.0, "Shown gives game hours");
        Expect((double)Call("Tension", 83.0)! > 60, "the beat counts in the tension (0.2.2 dropped it at the next step: it began in the past)");
        Expect((string)Row("late", 75, 48, kind: "ksiege2", window: 11)["Answer"] == "wait", "a beat told to wait past its window (the kind cools down for 12 h)");
        s_world.GameHours = 100;
        sys.SlowWorld(s_world);
        Expect(s_log[^1].EndsWith("waited and never asked for again: check 1"), "the day's line counts the waiting beat its mod never came back for, not the one that had no chance: " + s_log[^1]);

        // proposed before the Composer's first step, by a mod on its own clock, in an old world: the curve starts at the game's hour
        In(new ComposerSettings(), 11592);
        Row("early", 10, 0);
        Expect((string)Call("Phase", 11592.0)! == "build" && Math.Abs((double)Call("NextQuiet", 11592.0)! - 11664) < 1e-6, "a first question on another clock does not move the curve's start");
        var before = new ComposerSystem(new ComposerSettings(), s_log.Add);
        Expect((string)Row("first", 10, 0)["Answer"] == "wait", "before the world's first tick: wait, not a curve from the caller's hour");
        GC.KeepAlive(before);

        ChronicleRow();
    }

    /// <summary>What goes into PZA's Chronicle, through a stand-in with its public API (found by type name, as the real one).</summary>
    static void ChronicleRow()
    {
        var sys = In(new ComposerSettings(), 0);
        Call("ProposeAt", "check", "s1", "war.siege", "war:x", 20.0, false, 0.0, 48.0, 24.0, 1.0, 0, "check", "town:17", 0.0);
        var row = PZA.Chronicle.Meitou.ChronicleApi.Last;
        Expect(row != null && (string)row[0]! == "composer" && (string)row[1]! == "composer.beat" && (string)row[2]! == "town:17", "a shown beat is filed at its place, not as a second siege");
        Expect(row != null && (string)row[3]! == "" && (string)row[4]! == "" && (string)row[5]! == "", "no node key as the place's name, no mod or story as a faction");
        GC.KeepAlive(sys);
    }
}

namespace PZA.Chronicle.Meitou
{
    /// <summary>ChronicleApi v4's two members the Composer calls (Chronicle f7363af), keeping the last row.</summary>
    public static class ChronicleApi
    {
        public static object?[]? Last;
        public static bool Active => true;

        public static bool RecordEvent(string sourceMod, string kind, string nodeId, string placeName, string faction, string otherFaction,
            double gameHours, int importance, string text, string? causalEventId = null, string? externalId = null)
        {
            Last = new object?[] { sourceMod, kind, nodeId, placeName, faction, otherFaction, gameHours, importance, text, causalEventId, externalId };
            return true;
        }

        public static IReadOnlyDictionary<string, object> HistoricalContext(string? nodeId, string? factionKey = null, string? kindHint = null) =>
            new Dictionary<string, object> { ["CallbackHint"] = "" };
    }
}
