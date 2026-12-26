using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Threading;

/// The Mac app's checks, plus a few that only make sense on Windows. A scripted mouse is used, so the real pointer never moves.
static class SelfTest
{
    static readonly StringBuilder log = new StringBuilder(); static bool ok = true;
    static void Check(string n, bool b, object note = null) { log.AppendLine((b ? "PASS " : "FAIL ") + n + "  " + note); ok &= b; }
    static MouseSample At(double x, double y) => new MouseSample { p = new P2(x, y) };
    static HashSet<Act> Go(double secs, Follower f, Func<double, int, MouseSample> g) { var s = new HashSet<Act>(); for (int i = 0; i < (int)(secs * 60); i++) { f.step(1 / 60.0, g(i / 60.0, i)); s.Add(f.anim.act); } return s; }
    static Follower Fresh() { var f = new Follower { size = 0.72 }; f.jump(new P2(500, 500)); Go(1.5, f, (t, i) => At(500, 500)); return f; }
    static List<Act> Cues(double secs, Func<double, int, MouseSample> g) { var f = Fresh(); var l = new List<Act>(); for (int i = 0; i < (int)(secs * 60); i++) { f.step(1 / 60.0, g(i / 60.0, i)); if (f.cue is Act a) l.Add(a); } return l; }

    public static bool Logic(string path)
    {
        var pacing = new FrameCache();
        Check("sleep skips intermediate frames", pacing.Ready(0, 5) && !pacing.Ready(0.15, 5) && pacing.Ready(0.2, 5));
        Check("input interrupts sleep pacing", pacing.Ready(0.21, FrameCache.Rate(Act.sleep, false)));
        Check("walking and running have separate limits", FrameCache.Rate(Act.walk, false) == 30 && FrameCache.Rate(Act.run, false) == 60);
        Check("quiet animation rates", FrameCache.Rate(Act.sit, true) == 15 && FrameCache.Rate(Act.sleep, true) == 5);
        var f = Fresh(); Check("settles to idle", f.anim.act == Act.idle, f.anim.act);
        var paw = Rig.ProjectGround(M.cos(f.anim.heading) * 33, M.sin(f.anim.heading) * 33);
        Check("paws rest on the pointer", M.hypot(f.pos.x + paw.x * 0.72 - 500, f.pos.y + paw.y * 0.72 - 501) < 2);
        foreach (var (n, x, y) in new[] { ("right", 900.0, 500.0), ("left", 100, 500), ("up", 500, 900), ("down", 500, 100) }) { f = Fresh(); var r = Go(0.6, f, (t, i) => At(x, y)); Check("runs " + n, r.Contains(Act.run)); Check("catches up " + n, M.hypot(f.pos.x - x, f.pos.y - y) < 45, f.gap); }
        foreach (var (n, a) in new[] { ("right", 0f), ("left", M.PI), ("up", M.PI / 2), ("down", -M.PI / 2) }) foreach (var v in new[] { 60.0, 150, 400 })
            { f = Fresh(); Go(1, f, (t, i) => At(500 + Math.Cos(a) * v * t, 500 + Math.Sin(a) * v * t)); Check($"faces {n} when going {n} at {v}", M.abs(M.wrapAngle(f.anim.heading - a)) < 0.3f, f.anim.heading); }
        f = Fresh(); float worst = 0; Go(20, f, (t, i) =>
        {
            var m = At(500 + 380 * Math.Sin(t * 3.1) * Math.Cos(t * 1.7), 500 + 300 * Math.Sin(t * 2.3)); m.leftClicks = i % 47 == 0 ? 1 : 0; m.scroll = i % 200 < 30 ? 6 : 0;
            var p = f.anim.pose; worst = new[] { worst, p.head.Length, p.hip.Length, p.chest.Length, p.fl.Length }.Max(); if (float.IsNaN(worst)) worst = 999; return m;
        }); Check("body holds together", worst < 95, worst);
        f = Fresh(); for (int i = 0; i < 40; i++) { var m = At(900, 500); m.leftClicks = 1; f.step(0.5, m); } Check("survives a slow computer", f.anim.pose.head.Length < 95);
        foreach (var away in new[] { 40.0, 200 })
        {
            var spot = new P2(); double Apart() { var g = Rig.ProjectGround(M.cos(f.anim.heading) * 33, M.sin(f.anim.heading) * 33); return M.hypot(f.pos.x + g.x * 0.72 - spot.x, f.pos.y + g.y * 0.72 - 1 - spot.y); }
            foreach (var (n, dx, dy) in new[] { ("right", 1, 0), ("left", -1, 0), ("up", 0, 1), ("down", 0, -1) })
            {
                f = Fresh(); f.distance = away; spot = new P2(500 + 400 * dx, 500 + 400 * dy); Go(1, f, (t, i) => At(500 + 400 * dx * t, 500 + 400 * dy * t)); Check($"looks at the pointer going {n}, {away} away", M.abs(M.wrapAngle(f.anim.heading - (float)Math.Atan2(dy, dx))) < 0.3f, f.anim.heading);
                Go(2, f, (t, i) => At(spot.x, spot.y)); Check($"rests {away} away after going {n}", Math.Abs(Apart() - away) < 2 && f.anim.act == Act.idle && f.pos.y - spot.y < 20, $"{Apart():0.0} {f.anim.act}");
            }
            var from = f.pos; double most = 0; Go(0.3, f, (t, i) => { most = Math.Max(most, M.hypot(f.pos.x - from.x, f.pos.y - from.y)); return At(spot.x + 8 * Math.Sin(t * 20), spot.y); }); Check($"small moves don't swing it around, {away} away", most < 20, most);
            Go(60, f, (t, i) => At(spot.x, spot.y)); Check($"sleeps {away} away", f.anim.act == Act.sleep, f.anim.act); Check($"wakes {away} away", Go(0.3, f, (t, i) => At(spot.x + 30, spot.y)).Contains(Act.wake));
        }
        f = Fresh(); Check("slow move walks", Go(1, f, (t, i) => At(500 + 90 * t, 500)).Contains(Act.walk));
        bool Does(double secs, Act a, Action<int, Box> c) { f = Fresh(); return Go(secs, f, (t, i) => Still500(c, i)).Contains(a); }
        Check("left click", Does(0.1, Act.leftPaw, (i, b) => b.m.leftClicks = i == 2 ? 1 : 0)); Check("right click", Does(0.1, Act.rightPaw, (i, b) => b.m.rightClicks = i == 2 ? 1 : 0)); Check("middle click", Does(0.1, Act.bothPaws, (i, b) => b.m.otherClicks = i == 2 ? 1 : 0));
        f = Fresh(); Check("drag", Go(0.5, f, (t, i) => { var m = At(500 + 100 * t, 500); m.left = true; m.leftClicks = i == 0 ? 1 : 0; return m; }).Contains(Act.drag));
        Go(1, f, (t, i) => At(550, 500)); Check("drag ends", f.anim.act == Act.idle, f.anim.act);
        Check("scroll rolls", Does(0.4, Act.roll, (i, b) => b.m.scroll = 4)); Go(1, f, (t, i) => At(500, 500)); Check("roll ends", f.anim.act == Act.idle, f.anim.act);
        Check("volume talks", Does(0.1, Act.meow, (i, b) => b.m.volume = i == 1 ? 0.5f : (float?)null)); Check("busy waits", Does(0.2, Act.loading, (i, b) => b.m.busy = true));
        f = Fresh(); var s = Go(1.6, f, (t, i) => At(500 + 35 * Math.Sin(t * 2 * Math.PI * 3), 500)); Check("gentle shake purrs", s.Contains(Act.purr) && !s.Contains(Act.fall));
        f = Fresh(); s = Go(1.6, f, (t, i) => At(500 + 150 * Math.Sin(t * 2 * Math.PI * 4), 500)); Check("hard shake falls", s.Contains(Act.fall) && !s.Contains(Act.purr));
        foreach (var (n, wide, fast, a) in new[] { ("spinning", 150.0, 4.0, Act.fall), ("purring", 35.0, 3.0, Act.purr) })
        {
            f = Fresh(); for (int i = 0; i < 200 && f.anim.act != a; i++) f.step(1 / 60.0, At(500 + wide * Math.Sin(i / 60.0 * 2 * Math.PI * fast), 500));
            int stalls = 0, busy = 0; double far = 0; for (int i = 0; i < 100; i++) { double q = i / 60.0 * 2.2; var p = f.pos; f.step(1 / 60.0, At(500 + 400 * Math.Sin(q), 900 - 400 * Math.Cos(q))); if (f.anim.act == a) busy++; if (i > 30) { far = Math.Max(far, f.gap); if (M.hypot(f.pos.x - p.x, f.pos.y - p.y) < 2) stalls++; } }
            Check("glides along while " + n, stalls == 0 && busy == 100 && far < 260, $"{stalls} stalls, {busy} frames, {far:0} away");
        }
        f = Fresh(); s = Go(60, f, (t, i) => At(500, 500)); Check("sits, then sleeps", s.Contains(Act.sit) && f.anim.act == Act.sleep); Check("wakes", Go(0.3, f, (t, i) => At(530, 500)).Contains(Act.wake));
        f = Fresh(); f.allowSleep = false; Check("no nap when off", !Go(60, f, (t, i) => At(500, 500)).Contains(Act.sleep));
        Follower Left(Plaything toy) { var q = Fresh(); q.toy = toy; return q; }
        f = Left(Plaything.yarn); Check("does not play too soon", !Go(8, f, (t, i) => At(500, 500)).Contains(Act.play)); s = Go(40, f, (t, i) => At(500, 500));
        Check("plays when left alone, with breaks", s.Contains(Act.play) && s.Contains(Act.sit) && !s.Contains(Act.sleep)); Go(40, f, (t, i) => At(500, 500)); Check("sleeps after playing", f.anim.act == Act.sleep);
        f = Left(Plaything.fish); Check("plays nothing while you type", !Go(60, f, (t, i) => { var m = At(500, 500); m.typed = i % 60 == 0; return m; }).Contains(Act.play));
        foreach (var toy in Toys.Real)
        {
            f = Left(toy); Go(18, f, (t, i) => At(500, 500)); Check("plays with " + toy, f.anim.act == Act.play && f.anim.toy == toy && f.anim.toyShow > 0.95f);
            float jump = 0, body = 0; var old = toy.At(0).p; for (int i = 1; i < 3000; i++) { var here = toy.At(i / 120f).p; jump = Math.Max(jump, (here - old).Length); old = here; }
            var a = new Animator { toys = toy }; a.play(Act.play); for (int i = 0; i < 1500; i++) { a.step(1 / 60f); body = new[] { body, a.pose.head.Length, a.pose.fl.Length, a.pose.hl.Length }.Max(); }
            Check(toy + " moves smoothly", jump < 5 && body < 95, jump + " " + body);
            Go(0.1, f, (t, i) => At(560, 500)); Check("drops the " + toy + " when the mouse moves", f.anim.act != Act.play); Go(0.4, f, (t, i) => At(560, 500)); Check("and it is gone", f.anim.toyShow < 0.02f);
        }
        f = Left(Plaything.none); Check("no toy, no play", !Go(39, f, (t, i) => At(500, 500)).Contains(Act.play)); f = Left(Plaything.any); Go(18, f, (t, i) => At(500, 500)); Check("surprise picks a real toy", Toys.Real.Contains(f.anim.toy) && f.anim.act == Act.play);
        Check("one sound per click", Cues(1, (t, i) => Still500((n, b) => b.m.leftClicks = n == 2 ? 1 : 0, i)).SequenceEqual(new[] { Act.leftPaw })); Check("one sound per scroll", Cues(1, (t, i) => Still500((n, b) => b.m.scroll = 4, i)).SequenceEqual(new[] { Act.roll }));
        Check("one sound per volume change", Cues(1, (t, i) => Still500((n, b) => b.m.volume = n == 1 ? 0.5f : (float?)null, i)).SequenceEqual(new[] { Act.meow }));
        Check("hard shake sounds once", Cues(1.6, (t, i) => At(500 + 150 * Math.Sin(t * 2 * Math.PI * 4), 500)).SequenceEqual(new[] { Act.fall })); Check("moving and resting are silent", Cues(60, (t, i) => At(500 + Math.Min(400, 300 * t), 500)).Count == 0);
        var broken = Sounds.Broken(); Check("every sound is there", broken.Length == 0, string.Join(" ", broken));
        f = Fresh(); Go(0.6, f, (t, i) => At(900, 500)); Go(1.5, f, (t, i) => At(900, 500)); Check("turns back to face you", M.abs(M.wrapAngle(f.anim.heading + 0.8f)) < 0.1f, f.anim.heading);
        var js = new System.Web.Script.Serialization.JavaScriptSerializer(); int lost = 0;
        for (int i = 0; i < 200; i++) { var r = Style.Surprise(); if (Style.FromJson(js.Deserialize<Dictionary<string, object>>(js.Serialize(r.ToJson()))).Key != r.Key) lost++; } Check("styles survive saving", lost == 0, lost);
        var mac = Style.FromJson(js.Deserialize<Dictionary<string, object>>("{\"id\":\"X\",\"name\":\"From a Mac\",\"animal\":\"fox\",\"pattern\":2,\"accessory\":\"bow\",\"fluff\":2.4000000953674316,\"nose\":true,\"emoji\":\"\U0001F438\"}")); Check("opens a style made on a Mac", mac.animal == Animal.fox && mac.pattern == Pattern.tuxedo && mac.accessory == Accessory.bow && mac.nose);
        var a1 = new Model(); a1.set.sounds = false; a1.set.soundVolume = 0.3; a1.set.distance = 80; a1.set.powers = PowerLevel.light; a1.set.hideFull = false; a1.Select("marmalade"); a1.Edit(x => x.fur = "3366FF"); a1.Edit(x => x.name = "Blue"); Check("editing a built-in makes one copy", a1.custom.Count == 1 && a1.Current.name == "Blue" && Style.Builtins[1].fur == "F08C2E");
        a1.Save(); var b1 = new Model(); Check("settings and styles survive a restart", b1.custom.Count == 1 && b1.Current.Key == a1.Current.Key && !b1.set.sounds && b1.set.soundVolume == 0.3 && b1.set.distance == 80 && b1.set.powers == PowerLevel.light && !b1.set.hideFull); b1.Remove(b1.Current); Check("delete falls back to Midnight", b1.custom.Count == 0 && b1.Current.id == "midnight"); b1.Save();
        var en = Lang.English.texts; var ids = Lang.All.Where(l => l.file == null).Select(l => l.id).ToArray(); Check("ships six languages", new[] { "en", "zh-Hans", "fr", "ja", "es", "vi" }.All(ids.Contains), string.Join(" ", ids));
        foreach (var l in Lang.All.Where(l => l.file == null && l.id != "en")) { var gone = en.Keys.Where(k => Language.Base(k) == k && !l.texts.ContainsKey(k)).ToArray(); Check(l.code + " is complete", gone.Length == 0, string.Join(" ", gone)); }
        var need = Enum.GetNames(typeof(Act)).Select(x => "move." + x).Concat(Enum.GetNames(typeof(Plaything)).Select(x => "toy." + x)).Concat(Enum.GetNames(typeof(Animal)).Select(x => "animal." + x)).Concat(Enum.GetNames(typeof(Pattern)).Select(x => "pattern." + x)).Concat(Enum.GetNames(typeof(Accessory)).Select(x => "wear." + x)).Concat(Enum.GetNames(typeof(Hat)).Select(x => "hat." + x)).Concat(Enum.GetNames(typeof(Power)).Select(x => "power." + x)).Concat(Enum.GetNames(typeof(PowerLevel)).Select(x => "level." + x)).Concat(Style.Builtins.Select(x => "style." + x.id)).Where(k => !en.ContainsKey(k)).ToArray(); Check("every move and style has a text", need.Length == 0, string.Join(" ", need));
        Lang.Use("en"); Check("English stays as it was", Style.Builtins.All(x => x.Title == x.name && x.Says == x.word) && Lang.L("menu.off") == "Turn off" && Lang.L("cursor.login") == "Open when I sign in");
        string Finds(params string[] w) => Lang.Match(w)?.id;
        Check("follows the computer", Finds("fr-CA") == "fr" && Finds("zh-CN") == "zh-Hans" && Finds("es-MX") == "es" && Finds("ja") == "ja" && Finds("vi-VN") == "vi" && Finds("xx", "ja-JP") == "ja" && Finds("en-GB", "fr") == "en" && Finds("") == null); Check("Traditional Chinese readers don't get Simplified", Finds("zh-Hant-TW") == null && Finds("zh-HK") == null);
        Lang.Use("fr"); var own = Style.Builtins[8].Copy(); string was = own.Title; own.id = "X"; own.word = "Hello"; Check("built-in styles are translated, own names and words are not", was == "Ours" && own.Title == "Bear" && own.Says == "Hello" && Style.Builtins[8].Says == "GROAR !");
        Check("a copy of a copy keeps its name", Model.CopyName("Ours") == "Ours à moi" && Model.CopyName("Ours à moi") == "Ours à moi"); Check("fills in words", Lang.L("delete.ask", "name", "{name} $1") == "Supprimer « {name} $1 » ?");
        Language Read(string t) { try { return new Language(t, "t", null, en); } catch (Language.Problem) { return null; } }
        var bits = Read("{\"language\":\"Test\",\"code\":\"xx\",\"texts\":{\"tab.style\":\"Look\",\"delete.ask\":\"Gone?\",\"nonsense\":\"x\",\"tab.cursor\":5,\"edit.nose\":\" \"}}"); Check("keeps only the good lines of a file", bits != null && bits.texts.Count == 1 && bits.texts["tab.style"] == "Look");
        Check("refuses broken files", Read("{") == null && Read("[]") == null && Read("{\"texts\":{\"tab.style\":\"x\"}}") == null && Read("{\"language\":\"A\",\"texts\":{}}") == null); Check("the file to translate opens again", Read(Lang.Template())?.texts.Count == en.Count && Lang.Template().Contains("My language"));
        string mineFile = Path.Combine(Store.Folder, "in.txt"); File.WriteAllText(mineFile, "{\"language\":\"Nederlands\",\"code\":\"nl\",\"author\":\"../../An na\",\"texts\":{\"tab.style\":\"Stijl\"}}"); var nl = Lang.Add(mineFile); int had = Lang.All.Count; Lang.Add(mineFile);
        b1.Speak(nl.id); Check("somebody's own language works", Lang.L("tab.style") == "Stijl" && Lang.L("tab.cursor") == "Cursor" && Finds("nl-BE") == nl.id, nl.id); Check("its file stays in its folder", Path.GetFullPath(Path.GetDirectoryName(nl.file)) == Path.GetFullPath(Lang.Folder)); Check("adding it again replaces it", Lang.All.Count == had);
        b1.Save(); Lang.Use("en"); var again = new Model(); Check("the language is remembered", again.set.language == nl.id && Lang.Now.id == nl.id); Lang.Remove(nl); again.Speak(""); Check("a language can be removed", Lang.All.Count == had - 1 && Lang.Now.file == null); again.Speak("en"); again.Save();
        const string run = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Run"; var mine = Microsoft.Win32.Registry.GetValue(run, "Cat Cursor", null);       // the user's own choice is put back
        b1.AtLogin = true; bool on = b1.AtLogin; b1.AtLogin = false; Check("opens at sign-in, and can be turned off", on && !b1.AtLogin); if (mine != null) Microsoft.Win32.Registry.SetValue(run, "Cat Cursor", mine);
        var aged = js.Deserialize<Settings>("{\"selected\":\"fox\",\"size\":90}"); Check("settings from an older version still open", aged.selected == "fox" && aged.powers == PowerLevel.auto && aged.distance == 0 && aged.hideFull && aged.language == "" && Toys.Read(aged.toy) == Plaything.yarn);
        Check("automatic powers", Model.LevelFor(PowerLevel.auto, true) == PowerLevel.light && Model.LevelFor(PowerLevel.auto, false) == PowerLevel.full && Model.LevelFor(PowerLevel.full, true) == PowerLevel.full && Model.LevelFor(PowerLevel.off, false) == PowerLevel.off);
        Colours(); Heroes(js); Creatures(); Levels(); FullScreen();
        File.WriteAllText(path, log.ToString()); return ok;
    }

    static void Heroes(System.Web.Script.Serialization.JavaScriptSerializer js)
    {
        Check("six heroes", Style.Builtins.Count(x => x.hero != Power.none && !Style.Marked(x.animal)) == 6);
        Style Open(string json) => Style.FromJson(js.Deserialize<Dictionary<string, object>>(json));
        Check("styles saved before heroes still open", Open("{\"id\":\"OLD\",\"name\":\"Old\",\"animal\":\"cat\",\"pattern\":1,\"accessory\":\"collar\"}").hero == Power.none);
        var mac = Open("{\"id\":\"H\",\"name\":\"Mac hero\",\"animal\":\"cat\",\"pattern\":7,\"accessory\":\"cape\",\"hero\":\"lightning\"}"); Check("opens a hero made on a Mac", mac.pattern == Pattern.hood && mac.accessory == Accessory.cape && mac.hero == Power.lightning);
        var noel = Open("{\"id\":\"N\",\"name\":\"Mac Santa\",\"animal\":\"bunny\",\"accessory\":\"santa\",\"accessoryColor\":\"118844\"}"); Check("a Santa hat from the Mac is a hat here", noel.hat == Hat.santa && noel.hatColor == "118844" && noel.accessory == Accessory.none);
        Check("and goes back as one", (string)noel.ToJson()["accessory"] == "santa" && Open(js.Serialize(noel.ToJson())).Key == noel.Key); noel.accessory = Accessory.sweater; Check("a hat and a sweater together survive saving", Open(js.Serialize(noel.ToJson())).Key == noel.Key);
        Check("heroes survive saving", Style.Builtins.All(x => Open(js.Serialize(x.ToJson())).Key == x.Key)); Check("no power is left out of the file", !Style.Builtins[0].ToJson().ContainsKey("hero"));
        foreach (var s in Style.Builtins)
        {
            var p = new Powers(); var f = Fresh(); bool hero = s.hero != Power.none; int most = 0; double slow = 0; var w = new System.Diagnostics.Stopwatch();
            void Run(double secs, Func<double, int, MouseSample> g) { for (int i = 0; i < (int)(secs * 60); i++) { f.step(1 / 60.0, g(i / 60.0, i)); w.Restart(); p.Step(1 / 60.0, s.hero, s, f.pos, 0.72, f.anim.act, f.cue, f.pos); most = Math.Max(most, p.Sparks(s, 0.72).Count); slow = Math.Max(slow, w.Elapsed.TotalMilliseconds); } }
            Run(3, (t, i) => At(500 + 700 * Math.Sin(t * 4), 500 + 300 * Math.Cos(t * 5))); int trail = most;
            Run(3, (t, i) => At(500, 500)); most = 0; Run(0.4, (t, i) => Still500((n, b) => b.m.leftClicks = n == 2 ? 1 : 0, i));
            Check(s.name + ": trail and tap", hero ? trail > 15 && most > 3 : trail == 0 && most == 0, $"trail {trail}, tap {most}, slowest {slow:0.00} ms");
            Run(45, (t, i) => At(500, 500)); Check(s.name + ": nothing left while asleep", p.Empty);
        }
        // Drawing: the right place, the right way up, nothing cut off, and more sparks than fit in one go.
        using (var to = new Surface(256, 256))
        {
            int Alpha(int x, int y) => to.bmp.GetPixel(x, y).A; var red = new V4(1, 0, 0, 1);
            Spark Dot(float x, float y, float r, Glow g) => new Spark { ab = new V4(x, y, x, y), color = red, shape = new V4(r, r, (float)g, 0) };
            to.Clear(); Renderer.Shared.Draw(new List<Spark> { Dot(130, 260, 10, Glow.rock) }, to, 200, 100, new V4(100, 200, 200, 100));
            Check("sparks land where they should", Alpha(30, 40) > 250 && Alpha(30, 60) == 0 && Alpha(170, 40) == 0 && to.bmp.GetPixel(30, 40).R > 200, $"{Alpha(30, 40)} {Alpha(30, 60)}"); Check("sparks stay in their part of the picture", Alpha(30, 140) == 0 && Alpha(230, 40) == 0);
            var many = Enumerable.Repeat(Dot(20, 20, 5, Glow.rock), 1500).ToList(); many.Add(Dot(100, 100, 5, Glow.rock)); Renderer.Shared.Draw(many, to, 256, 256, new V4(0, 0, 256, 256)); Check("draws any number of sparks", Alpha(20, 235) > 250 && Alpha(100, 155) > 250);
            bool inside = true; foreach (Glow g in Enum.GetValues(typeof(Glow))) for (int turn = 0; turn < 8; turn++)
            {
                var one = new List<Spark> { new Spark { ab = g == Glow.bolt || g == Glow.core ? new V4(128, 128, 128 + 40 * M.cos(turn), 128 + 40 * M.sin(turn)) : new V4(128, 128, 128, 128), color = red, shape = new V4(12, 5, (float)g, turn) } }; var b = Powers.Bounds(one); Renderer.Shared.Draw(one, to, 256, 256, new V4(0, 0, 256, 256));
                for (int y = 0; y < 256; y += 3) for (int x = 0; x < 256; x += 3) if (Alpha(x, y) > 0 && (x < b.l - 1 || x > b.r + 1 || 255 - y < b.b - 1 || 255 - y > b.t + 1)) inside = false;
            }
            Check("sparks are never cut off", inside);
        }
    }
    /// The panda, birds, dragons and wild ones are built differently from the cat, and some of them fly. Hats and clothes have to fit all of them.
    static void Creatures()
    {
        int animals = Enum.GetNames(typeof(Animal)).Length; bool words = true; foreach (Animal a in Enum.GetValues(typeof(Animal))) words &= !string.IsNullOrEmpty(Style.Word(a));
        Check("every animal has a name and a word", Style.AnimalLabels.Length == animals && words); Check("five creatures and six wild ones", Style.Builtins.Count(x => Style.Marked(x.animal) && !Style.Wild(x.animal)) == 5 && Style.Builtins.Count(x => Style.Wild(x.animal)) == 6);
        Check("every hat has a colour", ((Hat[])Enum.GetValues(typeof(Hat))).All(x => Style.HatTint(x).Length == 6)); Check("only real clothes can be picked", !Style.Clothes.Contains(Accessory.santa) && Style.Clothes.Length == Style.AccessoryLabels.Length && Style.HatLabels.Length == Enum.GetNames(typeof(Hat)).Length);
        int most = 0; string which = ""; var acts = (Act[])Enum.GetValues(typeof(Act));
        foreach (Animal a in Enum.GetValues(typeof(Animal))) foreach (Accessory x in Enum.GetValues(typeof(Accessory))) foreach (var act in acts)
        {
            if (a == Animal.picture) continue;
            var n = new Animator(); n.play(act); n.seek(0.2f);
            foreach (Hat y in act == Act.idle || act == Act.run ? Enum.GetValues(typeof(Hat)) : new[] { Hat.none }) { int c = Rig.Build(n.pose, new Style { animal = a, accessory = x, hat = y }, n.heading, n.eyes, -1, 0.2f, 1, n.wind).prims.Count; if (c > most) { most = c; which = $"{a} with {x} and {y}"; } }
        }
        Check("everything fits in one drawing", most <= Rig.Most, $"{most} bones: {which}");
        // The same busy mouse for all of them: nothing may stick out of the picture, or jump from one frame to the next.
        double cat = 0; float least = 0;
        Style In(string id, Hat hat, Accessory wear) { var s = Style.Builtins.First(x => x.id == id).Copy(); s.name += $" in {hat} and {wear}"; s.id += "+"; s.hat = hat; s.accessory = wear; return s; }
        var dressed = new[] { In("midnight", Hat.leaf, Accessory.scarf), In("bear", Hat.wizard, Accessory.skirt), In("penguin", Hat.crown, Accessory.skirt), In("husky", Hat.beanie, Accessory.hoodie), In("tiger", Hat.cap, Accessory.star), In("dragon", Hat.leaf, Accessory.sweater), In("loong", Hat.headphones, Accessory.scarf), In("phoenix", Hat.flowers, Accessory.overalls) };
        foreach (var s in Style.Builtins.Where(x => x.id == "midnight" || Style.Marked(x.animal)).Concat(dressed))
        {
            float room = 999, jump = 0; string where = "", when = ""; V4[] last = null;
            void See(RigFrame f, string what) { foreach (var p in f.prims) foreach (var e in new[] { p.a, p.b }) { float m = new[] { e.x - e.w, Rig.CanvasW - e.x - e.w, e.y - e.w, Rig.CanvasH - e.y - e.w }.Min() - 3.4f * s.outlineWidth; if (!(m >= room)) { room = m; where = what; } } }
            foreach (var act in acts) for (int h = 0; h < 8; h++) for (int i = 0; i < 12; i++) { var n = new Animator { heading = h * M.PI / 4 }; n.play(act); n.seek(i * 0.23f); See(Rig.Build(n.pose, s, n.heading + n.spin, n.eyes, -1, n.time, 1, n.wind), act + " " + h * 45); }
            var g = Fresh(); g.anim.time = 5000;       // as if it had been running for hours: nothing may depend on how long
            for (int i = 0; i < 240 * 40; i++)         // small steps: a quick move gets smaller with them, a jump doesn't
            {
                double t = i / 240.0; var m = t < 12 ? At(500 + 500 * Math.Sin(t * 2.2), 500 + 260 * Math.Cos(t * 1.7)) : t < 16 ? At(500, 500) : t < 20 ? At(500 + 80 * (t - 16), 500) : t < 23 ? At(820 + 150 * Math.Sin(t * 25), 500) : At(820, 500);
                m.leftClicks = i % 680 == 0 && t < 21 ? 1 : 0; m.scroll = t > 14 && t < 15 ? 5 : 0; if (i == 240 * 27) m.volume = 0.8f;
                g.step(1 / 240.0, m); var f = Rig.Build(g.anim.pose, s, g.anim.heading + g.anim.spin, g.anim.eyes, -1, g.anim.time, 1, g.anim.wind); See(f, "live " + g.anim.act);
                f = Rig.Build(g.anim.pose, s, 0, g.anim.eyes, -1, g.anim.time, 1, g.anim.wind); var now = f.prims.Select(p => p.b).ToArray(); if (last != null && g.anim.act != Act.roll) for (int k = 0; k < now.Length; k++) { float d = M.hypot(now[k].x - last[k].x, now[k].y - last[k].y); if (!(d <= jump)) { jump = d; when = $"{g.anim.act} at {t:0.0}, bone {k}"; } } last = now;
            }
            if (s.id == "midnight") cat = jump;
            // "Surprise me" makes longer tails and bigger heads. They may not come closer to the edge than the cat's.
            float normal = room; string at = where; room = 999; var big = s.Copy(); big.tail = 1.2f; big.ears = 1.25f; big.head = 1.15f; big.chub = 1.22f; big.fluff = 1.9f;
            foreach (var act in acts) for (int h = 0; h < 16; h++) for (int i = 0; i < 12; i++) { var n = new Animator { heading = h * M.PI / 8 }; n.play(act); n.seek(i * 0.23f); See(Rig.Build(n.pose, big, n.heading + n.spin, n.eyes, -1, n.time, 1, n.wind), act + " " + h * 22.5); }
            if (s.id == "midnight") least = Math.Min(0, room); Check(s.name + ": so does a big one", s.id == "midnight" || room >= least, $"{room:0.0} to spare, {where}"); room = normal; where = at;
            Check(s.name + ": stays in the picture", room >= 0, $"{room:0.0} to spare, {where}"); Check(s.name + ": moves smoothly", jump < 22, $"{jump:0.0} in one frame, the cat {cat:0.0}, {when}");
        }
    }
    /// The window takes its colours from the character, so its words have to be readable for every one of them.
    static void Colours()
    {
        double text = 99, button = 99; string worst = ""; var all = Style.Builtins.Concat(Enumerable.Range(0, 400).Select(i => Style.Surprise())).Concat(new[] { "000000", "FFFFFF", "808080", "FF0000", "00FF00", "0000FF", "FFFF00" }.Select(c => new Style { name = c, fur = c, fur2 = c, eye = c, accent = c }));
        foreach (var s in all)
        {
            var m = Mood.Of(s); double a = Math.Min(Mood.Contrast(m[Mood.Part.soft], m[Mood.Part.panel]), Mood.Contrast(m[Mood.Part.ink], m[Mood.Part.raised])), b = Mood.Contrast(m[Mood.Part.onaccent], m[Mood.Part.accent]);
            if (Math.Min(a, b) < Math.Min(text, button)) worst = s.name; text = Math.Min(text, a); button = Math.Min(button, b);
        }
        Check("the window's words are readable for every character", text >= 4.5 && button >= 4.5, $"text {text:0.0}, buttons {button:0.0}, worst for {worst}");
        Check("the light follows the character", Mood.Of(Style.Builtins.First(x => x.id == "frostbun"))[Mood.Part.glow].B > 100 && Mood.Of(Style.Builtins.First(x => x.id == "emberfox"))[Mood.Part.glow].R > 90);
    }

    /// Light has to make the picture smaller, not just emptier: over a network every pixel of it is sent.
    static void Levels()
    {
        foreach (var s in Style.Builtins.Where(x => x.hero != Power.none))
        {
            (double area, double count, bool any) Run(PowerLevel level)
            {
                var p = new Powers(); var f = Fresh(); double area = 0, count = 0; int n = 0; bool any = false;
                for (int i = 0; i < 1800; i++)
                {
                    double t = i / 120.0; var m = At(500 + 700 * Math.Sin(t * 4), 500 + 300 * Math.Cos(t * 5)); m.leftClicks = i % 300 == 0 ? 1 : 0;
                    f.step(1 / 120.0, m); p.Step(1 / 120.0, s.hero, s, f.pos, 0.72, f.anim.act, f.cue, f.pos, level: level); any |= !p.Empty; var all = p.Sparks(s, 0.72); n++; count += all.Count;
                    if (all.Count > 0) { var b = Powers.Bounds(all); area += (b.r - b.l) * (b.t - b.b); }
                }
                return (area / n, count / n, any);
            }
            var full = Run(PowerLevel.full); var light = Run(PowerLevel.light);
            Check(s.name + ": light is much smaller", light.any && light.area < full.area * 0.6 && light.count < full.count, $"area {light.area:0} of {full.area:0}, sparks {light.count:0} of {full.count:0}"); Check(s.name + ": off shows nothing", !Run(PowerLevel.off).any);
        }
        var q = new Powers(); var g = Fresh(); var h = Style.Builtins.First(x => x.hero == Power.fire); for (int i = 0; i < 60; i++) { g.step(1 / 60.0, At(500 + 20 * i, 500)); q.Step(1 / 60.0, h.hero, h, g.pos, 0.72, g.anim.act, g.cue, g.pos); }
        bool before = !q.Empty; q.Step(1 / 60.0, h.hero, h, g.pos, 0.72, g.anim.act, null, g.pos, level: PowerLevel.off); Check("turning powers off clears the trail at once", before && q.Empty);
    }

    /// The windows made here are never shown.
    static void FullScreen()
    {
        var s = new Native.RECT { l = 1920, t = 0, r = 3840, b = 1080 }; const int popup = unchecked((int)0x90000000), normal = 0x10CF0000, edges = unchecked((int)0x90040000);
        bool F(int l, int t, int r, int b, int style, bool told = false) => Native.Fills(new Native.RECT { l = l, t = t, r = r, b = b }, s, style, told);
        Check("a borderless window that fills the screen", F(1920, 0, 3840, 1080, popup)); Check("one that is a little too big", F(1912, -8, 3848, 1088, popup)); Check("a slightly smaller one is not full screen", !F(1920, 0, 3840, 1040, popup) && !F(1920, 0, 3839, 1080, popup));
        Check("nor is one on another screen", !F(0, 0, 1920, 1080, popup)); Check("nor a maximized window without a taskbar", !F(1912, -8, 3848, 1088, normal) && !F(1912, -8, 3848, 1088, edges)); Check("unless Windows says so", F(1920, 0, 3840, 1080, normal, true) && !F(1920, 0, 3840, 1040, normal, true));
        var on = Native.MonitorFromPoint(new Native.POINT(), 1); var i = new Native.MONITORINFO { size = 40 }; Native.GetMonitorInfo(on, ref i); Check("the desktop is not a full-screen app", !Native.FullScreen(Native.GetShellWindow(), on, true)); Check("no window at all", !Native.FullScreen(IntPtr.Zero, on, true));
        bool Real(int style, int grow)
        {
            var w = new System.Windows.Forms.NativeWindow(); w.CreateHandle(new System.Windows.Forms.CreateParams { Style = style, ExStyle = 0x08000080, X = i.all.l - grow, Y = i.all.t - grow, Width = i.all.r - i.all.l + 2 * grow, Height = i.all.b - i.all.t + 2 * grow });
            try { return Native.FullScreen(w.Handle, on, false); } finally { w.DestroyHandle(); }
        }
        Check("a real borderless window", Real(unchecked((int)0x80000000), 0)); Check("a real window with a title bar", !Real(0x00CF0000, 8));
    }
    static MouseSample Still500(Action<int, Box> c, int i) { var b = new Box { m = At(500, 500) }; c(i, b); return b.m; }

    /// Every hero on the real screen, in front of a plain card. The pointer is scripted, so the real mouse is left alone.
    public static bool HeroScreen(string dir)
    {
        Directory.CreateDirectory(dir); var area = System.Windows.Forms.Screen.PrimaryScreen.Bounds; double S = Native.Scale(new Native.POINT { x = area.Width / 2, y = area.Height / 2 }), cx = area.Width / 2.0 / S, cy = -area.Height / 2.0 / S;
        var model = new Model(); model.set.sounds = false; model.set.hideTyping = false; model.set.powers = PowerLevel.full; var list = new[] { Style.Builtins[1] }.Concat(Style.Builtins.Where(x => x.hero != Power.none)).ToArray();
        using (var card = new System.Windows.Forms.Form { FormBorderStyle = System.Windows.Forms.FormBorderStyle.None, StartPosition = System.Windows.Forms.FormStartPosition.Manual, ShowInTaskbar = false, TopMost = true, BackColor = Style.Rgb("F4F4F2"), Bounds = new Rectangle((int)((cx - 380) * S), (int)((-cy - 210) * S), (int)(760 * S), (int)(420 * S)) })
        {
            card.Show(); bool slow = Renderer.Shared.Software;       // the first use compiles the shaders, which takes longer than the first picture can wait
            void Snap(string name) { using (var i = new Bitmap(card.Width, card.Height)) { using (var g = Graphics.FromImage(i)) g.CopyFromScreen(card.Left, card.Top, 0, 0, i.Size); i.Save(Path.Combine(dir, name + ".png"), ImageFormat.Png); } }
            void Play(Style s, bool wide, PowerLevel level = PowerLevel.full)
            {
                model.Select(s.id); model.set.powers = level; var end = new ManualResetEvent(false); var o = new Overlay(model) { done = () => end.Set() }; int frames = 0, shown = 0; var big = new Size(); double worst = 0, before = 0, total = 0, clicked = 0, pixels = 0; var w = System.Diagnostics.Stopwatch.StartNew();
                o.script = t => t > 3.2 ? (MouseSample?)null : wide ? At(cx + area.Width / S * 0.45 * Math.Sin(t * 7), cy + area.Height / S * 0.4 * Math.Cos(t * 5)) : t < 1.9 ? At(cx + 260 * Math.Sin(t * 4), cy + 90 * Math.Cos(t * 4)) : new MouseSample { p = new P2(cx, cy), leftClicks = t > 2.7 && clicked++ == 0 ? 1 : 0 };
                o.watch = (t, c, f) => { double now = w.Elapsed.TotalMilliseconds; if (frames++ > 5) { total += now - before; worst = Math.Max(worst, now - before); } before = now; var z = o.power.Area; if (o.power.Showing) shown++; pixels += z.Width * (double)z.Height; if (z.Width * z.Height > big.Width * big.Height) big = z; };
                o.Start(); bool run = false, tap = false;
                while (!end.WaitOne(10)) { System.Windows.Forms.Application.DoEvents(); double t = w.Elapsed.TotalSeconds; if (!wide && !run && t > 1.6) { run = true; Snap(s.id + "-run"); } if (!wide && !tap && clicked > 0) { tap = true; Thread.Sleep(90); Snap(s.id + "-tap"); } if (t > 20) break; }
                o.Stop(); Check(s.name + (wide ? ": all over the screen" : ": on screen") + (level == PowerLevel.full ? "" : ", " + level), o.failed == null && frames > 60 && (s.hero == Power.none || level == PowerLevel.off ? shown == 0 : shown > 40), $"{frames} frames, software drawing: {slow}, {total / Math.Max(1, frames - 6):0.0} ms each (8 of them waiting), longest {worst:0} ms, power shown in {shown}, biggest window {big.Width} x {big.Height}, {pixels / Math.Max(1, frames):0} pixels on average {o.failed}");
            }
            foreach (var s in list) Play(s, false); card.Hide(); foreach (var s in list.Take(3)) Play(s, true); Play(list[2], true, PowerLevel.light); Play(list[2], true, PowerLevel.off);
        }
        File.WriteAllText(Path.Combine(dir, "heroes.txt"), log.ToString()); return ok;
    }
    sealed class Box { public MouseSample m; }

    static void Shot(string path) { var b = System.Windows.Forms.Screen.PrimaryScreen.Bounds; using (var i = new Bitmap(b.Width, b.Height)) { using (var g = Graphics.FromImage(i)) g.CopyFromScreen(b.X, b.Y, 0, 0, b.Size); i.Save(path, ImageFormat.Png); } }

    /// Puts the real overlay on the real screen, first with a scripted pointer, then with simulated mouse input.
    public static bool Screen(string dir)
    {
        var area = System.Windows.Forms.Screen.PrimaryScreen.Bounds; double cx = area.Width / 2.0, cy = -area.Height / 2.0; var seen = new HashSet<Act>(); int n = 0, frames = 0; double next = 0; var end = new ManualResetEvent(false);
        var model = new Model(); model.set.sounds = false; model.Select("marmalade");
        var o = new Overlay(model) { done = () => end.Set() };
        o.script = t =>
        {
            var m = At(cx, cy);
            if (t < 1.5) m.p = new P2(cx + 300 * Math.Cos(t * 3), cy + 160 * Math.Sin(t * 3));
            else if (t < 3) m.leftClicks = t > 2.2 && !seen.Contains(Act.leftPaw) ? 1 : 0;
            else if (t < 4) m.scroll = 5;
            else if (t < 5.5) m.volume = t > 4.4 && !seen.Contains(Act.meow) ? 0.8f : (float?)null;
            else if (t < 7) m.p = new P2(cx + 160 * Math.Sin(t * 25), cy);
            else if (t > 10) return null;
            return m;
        };
        o.watch = (t, s, f) => { frames++; seen.Add(f.anim.act); if (t > next) { next = t + 0.5; s.bmp.Save(Path.Combine(dir, $"frame{++n:00}.png"), ImageFormat.Png); } };
        var w = System.Diagnostics.Stopwatch.StartNew(); o.Start(); Thread.Sleep(4800); Shot(Path.Combine(dir, "screen.png")); end.WaitOne(20000); double secs = w.Elapsed.TotalSeconds; o.Stop();
        Check("the cat runs on screen", o.failed == null && frames > 50, $"{frames} frames in {secs:0.0} s, software drawing: {Renderer.Shared.Software} {o.failed}");
        foreach (var a in new[] { Act.run, Act.leftPaw, Act.roll, Act.meow, Act.fall }) Check("shows " + a, seen.Contains(a));

        // Real input, sent through Windows itself
        long arrow = SystemPointer.Fingerprint(); seen.Clear(); o = new Overlay(model); o.watch = (t, s, f) => { lock (seen) seen.Add(f.anim.act); };
        o.Start(); Thread.Sleep(1500); long dot = SystemPointer.Fingerprint(); Check("the arrow turns into a dot", dot != arrow);
        void Send(int x, int y, int data, int flags) => Native.SendInput(1, new[] { new Native.MOUSEINPUT { dx = x, dy = y, data = data, flags = flags } }, System.Runtime.InteropServices.Marshal.SizeOf(typeof(Native.MOUSEINPUT)));
        void Move(double x, double y) => Send((int)(x * 65535), (int)(y * 65535), 0, 0x8001);
        bool Saw(Act a) { lock (seen) return seen.Contains(a); }
        for (int i = 0; i < 40; i++) { Move(0.3 + i * 0.01, 0.5); Thread.Sleep(15); } Thread.Sleep(900); Native.GetCursorPos(out var at); Check("simulated mouse moves the pointer", Math.Abs(at.x - 0.69 * area.Width) < 5, at.x); Check("follows the real pointer", Saw(Act.run) || Saw(Act.walk)); double S = Native.Scale(at);
        Check("stands at the real pointer", M.hypot(o.follower.pos.x - at.x / S, o.follower.pos.y + at.y / S) < 45, $"{o.follower.pos.x:0},{o.follower.pos.y:0} pointer {at.x},{at.y}"); Shot(Path.Combine(dir, "live.png"));
        Send(0, 0, 0, 0x8); Send(0, 0, 0, 0x10); Thread.Sleep(600); Check("hears a right click", Saw(Act.rightPaw));
        for (int i = 0; i < 6; i++) { Send(0, 0, -120, 0x800); Thread.Sleep(60); } Thread.Sleep(300); Check("hears scrolling", Saw(Act.roll));
        o.ToggleYarn(); Thread.Sleep(500); Check("throws the yarn", o.HasYarn && o.failed == null); Shot(Path.Combine(dir, "yarn.png")); o.ToggleYarn(); Thread.Sleep(300); Check("puts the yarn away", !o.HasYarn);
        model.set.hidePointer = false; Thread.Sleep(500); Check("shows the arrow when asked", SystemPointer.Fingerprint() == arrow); model.set.hidePointer = true; Thread.Sleep(500);
        // Typing hides everything, but clicks in an administrator program must not be mistaken for typing.
        void Key() { foreach (int up in new[] { 0, 2 }) Native.SendInput(1, new[] { new Native.MOUSEINPUT { type = (IntPtr)1, dx = 0x10, dy = up } }, System.Runtime.InteropServices.Marshal.SizeOf(typeof(Native.MOUSEINPUT))); }
        bool Soon(Func<bool> f) => SpinWait.SpinUntil(() => { Thread.Sleep(30); return f(); }, 3000);
        Check("asks Windows what it may hear", Reach.Now() == Hearing.all, Reach.Now());
        Key(); Check("typing hides the dot", Soon(() => SystemPointer.Fingerprint() != dot && SystemPointer.Fingerprint() != arrow));
        o.hearing = () => Hearing.administrator; Check("the dot is back in an administrator program", Soon(() => SystemPointer.Fingerprint() == dot));
        Key(); Thread.Sleep(700); Check("and stays there", SystemPointer.Fingerprint() == dot);
        o.hearing = () => Hearing.elsewhere; Check("the permission screen gets the normal arrow", Soon(() => SystemPointer.Fingerprint() == arrow));
        o.hearing = () => Hearing.all; Check("and the dot returns after it", Soon(() => SystemPointer.Fingerprint() == dot));
        o.Stop(); Check("gives the arrow back", SystemPointer.Fingerprint() == arrow); Check("no errors", o.failed == null, o.failed);
        File.WriteAllText(Path.Combine(dir, "screen.txt"), log.ToString()); return ok;
    }

    /// If a test gets stuck, writes down what every step was doing instead of just timing out.
    static string step = "start";
    static void Watch(string file, int seconds)
    {
        var main = Thread.CurrentThread;
        new Thread(() =>
        {
            Thread.Sleep(seconds * 1000);
#pragma warning disable 618
            string where; try { main.Suspend(); where = new System.Diagnostics.StackTrace(main, false).ToString(); } catch (Exception e) { where = e.Message; } finally { try { main.Resume(); } catch (ThreadStateException) { } }
#pragma warning restore 618
            File.WriteAllText(file, log + "FAIL stuck at " + step + "\n" + where); Environment.Exit(4);
        }) { IsBackground = true }.Start();
    }

    public static bool StudioTest(string dir)
    {
        Directory.CreateDirectory(dir); Watch(Path.Combine(dir, "studio.txt"), 240);
        var app = new System.Windows.Application { ShutdownMode = System.Windows.ShutdownMode.OnExplicitShutdown }; var model = new Model(); model.set.sounds = false; model.set.powers = PowerLevel.full; model.Select("tuxedo");
        var s = new Studio(model); s.Show(); Exception bad = null; app.DispatcherUnhandledException += (o, e) => { bad = e.Exception; e.Handled = true; };
        void Wait(double secs) { var f = new DispatcherFrame(); var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(secs) }; t.Tick += (o, e) => { t.Stop(); f.Continue = false; }; t.Start(); Dispatcher.PushFrame(f); }
        Wait(1.5); s.Snap(Path.Combine(dir, "studio-style.png")); Shot(Path.Combine(dir, "studio-screen.png")); int steps = 0;
        foreach (var now in s.ClickEverything()) { step = now; Wait(0.06); steps++; if (now == "cursor tab") { Wait(0.4); s.Snap(Path.Combine(dir, "studio-cursor.png")); } if (now == "style Emoji") { Wait(0.4); s.Snap(Path.Combine(dir, "studio-emoji.png")); } if (now == "style Voltpaw") { s.Do(Act.run, true); Wait(0.8); s.Snap(Path.Combine(dir, "studio-hero.png")); } if (bad != null) { Check(now, false, bad); break; } }
        Check("every button works", bad == null, steps + " presses");
        var picked = s.Paint(Mood.Part.accent); model.Select("frostbun"); Wait(0.8); Check("the window takes the character's colours", s.Paint(Mood.Part.accent) == Mood.Of(model.Current)[Mood.Part.accent] && s.Paint(Mood.Part.accent) != picked && bad == null, bad);
        foreach (var l in Lang.All)
        {
            step = "language " + l.id; model.Speak(l.id); var on = new[] { "bear", "phoenix", "marmalade", "dragon", "emberfox", "penguin", "midnight" };
            for (int i = 0; i < on.Length; i++) { model.Select(on[i]); s.OpenTab(i); Wait(0.15); if (l.id == "en" || l.id == "vi" || i == 6) s.Snap(Path.Combine(dir, l.id + "-" + i + ".png")); }
        }
        Check("switches languages while open", bad == null && model.custom.Count == 0, bad); step = "language list"; s.OpenLanguages(true); Wait(0.3); Check("the list of languages opens", s.LanguagesOpen); s.OpenLanguages(false); Wait(0.3); Check("and closes", !s.LanguagesOpen && bad == null, bad); model.Speak("en");
        step = "every setting"; int pressed = 0; for (int i = 0; i < 7; i++) { model.Select("tuxedo"); pressed += s.ClickForm(i); Wait(0.05); } Check("every setting moves", pressed > 60 && bad == null, pressed + " " + bad); foreach (var x in model.custom.ToList()) model.Remove(x); s.OpenTab(0);
        step = "colour picker"; var picker = s.OpenPicker(); Wait(0.3); Check("the colour picker opens", picker != null && picker.IsOpen && bad == null, bad); if (picker != null) picker.IsOpen = false;
        step = "own styles"; model.Select("fox"); model.Edit(x => x.fur = "3366FF"); model.Add(Style.Surprise()); Wait(0.6); s.Snap(Path.Combine(dir, "studio-own.png")); Check("own styles appear", model.custom.Count == 2 && bad == null, bad);
        step = "closing"; s.Close(); Wait(0.2); Check("closes", bad == null, bad); File.WriteAllText(Path.Combine(dir, "studio.txt"), log.ToString()); return ok;
    }
}
