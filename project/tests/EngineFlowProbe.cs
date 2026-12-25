using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Godot;
using UniversalRPG.App.Library;
using UniversalRPG.App.Ui;

namespace UniversalRPG.Tests;

/// <summary>
/// Drives the real launcher window through one game: import, engine choice, launch, scripted keys,
/// screenshots, stop, launch again (continue). Used for the per-engine end-to-end check (scripts/engine_flow.sh).
/// Environment: URPG_FLOW_GAME (directory), URPG_FLOW_ENGINE (plugin id), URPG_FLOW_OUTPUT (scratch + screenshots),
/// URPG_FLOW_STEPS (comma list: w60 wait frames, kEnter press key then wait 25 frames, kEnter:60 wait 60, cNAME screenshot,
/// launch, stop, saves = list files under the save root).
/// </summary>
public partial class EngineFlowProbe : Node
{
    private Main _main = null!;
    private string _out = "";

    public override async void _Ready()
    {
        try
        {
            var game = Env("URPG_FLOW_GAME"); var engine = Env("URPG_FLOW_ENGINE"); _out = Env("URPG_FLOW_OUTPUT");
            Directory.CreateDirectory(_out);
            var library = new GameLibrary(pSettingsPath: Path.Combine(_out, "library.cfg"));
            library.SetRootPath(Path.Combine(_out, "games"));
            _main = new Main();
            typeof(Main).GetField("_library", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(_main, library);
            if (Directory.Exists(GameLibrary.SaveRoot)) Directory.Delete(GameLibrary.SaveRoot, true);   // start from clean saves
            _main.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
            AddChild(_main);
            GetWindow().Size = new Vector2I(1100, 800);
            await Frames(10);
            var entry = library.Import(game, false) ?? throw new InvalidOperationException("not imported");
            GD.Print($"IMPORTED {entry.Detection.Title}: detected {entry.Detection.Engine} ({entry.Detection.Confidence})");
            if (!library.TrySelectEngine(entry, engine, out var error)) throw new InvalidOperationException(error);
            Invoke("DisplayLibrary");
            typeof(Main).GetField("_selectedGame", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(_main, entry);
            foreach (var raw in Env("URPG_FLOW_STEPS").Split(',', StringSplitOptions.RemoveEmptyEntries))
            {
                var s = raw.Trim();
                if (s == "launch") { Invoke("LaunchSelectedGame"); await Frames(30); }
                else if (s == "status")
                {
                    var st = typeof(Main).GetField("_status", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(_main) as Godot.Label;
                    GD.Print("STATUS: " + st?.Text);
                }
                else if (s == "stop") { Invoke("StopActiveRuntime"); await Frames(30); GD.Print("STOPPED"); }
                else if (s == "rm2kinfo")
                {
                    var l = typeof(Main).GetField("_launcher", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(_main)!;
                    var rt = l.GetType().GetProperty("ActiveRuntime")!.GetValue(l) as UniversalRPG.Plugins.Rm2kEngineRuntime;
                    GD.Print(rt == null ? "RM2K INFO: no runtime" : $"RM2K INFO: titleName='{rt.TitleImageName}' titleVisible={rt.TitleVisible} problem='{rt.TitleProblem}' menu={rt.MenuVisible} commands=[{string.Join(",", rt.MenuCommands)}] titleCmds=[{string.Join(",", rt.TitleCommands)}] report='{rt.MenuReport}' party={string.Join(",", rt.Simulation.PartyMemberIds)} hp2={(rt.Simulation.PartyMemberIds.Count > 1 ? rt.Simulation.GetActorCurrentHp(rt.Simulation.PartyMemberIds[1]) : -1)} pos=({rt.Simulation.MapX},{rt.Simulation.MapY}) map={rt.Simulation.MapId} hp={rt.Simulation.GetActorCurrentHp(1)} sp={rt.Simulation.GetActorCurrentSp(1)} weapon={rt.Simulation.GetEquipment(1, UniversalRPG.Rm2k.Simulation.GameSimulationState.EquipmentSlot.Weapon)} club={(rt.Simulation.ItemCounts.TryGetValue(17, out var c17) ? c17 : 0)} potion={(rt.Simulation.ItemCounts.TryGetValue(1, out var c1) ? c1 : 0)}");
                }
                else if (s == "rm2kauto")
                {
                    var l = typeof(Main).GetField("_launcher", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(_main)!;
                    var rt = l.GetType().GetProperty("ActiveRuntime")!.GetValue(l) as UniversalRPG.Plugins.Rm2kEngineRuntime;
                    GD.Print("RM2K RENDER: " + rt!.RenderDiagnostic + " fb=" + (rt.Framebuffer != null));
                    GD.Print("RM2K SWITCHES ON: " + string.Join(",", rt!.Simulation.Switches.Select((v, i) => v ? (i + 1).ToString() : null).Where(x => x != null).Take(40)));
                    var evs = (System.Collections.Generic.List<UniversalRPG.Rm2k.Rm2kMap.Event>)typeof(UniversalRPG.Plugins.Rm2kEngineRuntime).GetField("_mapEvents", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(rt)!;
                    foreach (var ev in evs)
                        for (var pi = 0; pi < ev.Pages.Count; pi++)
                        {
                            var pg = ev.Pages[pi];
                            if (pg.Conditions.TryGetValue("switch_a_id", out var qa) && pg.Conditions.TryGetValue("switch_a_enabled", out var qe) && qe is bool qb && qb && (qa is int qi) && (qi == 3 || qi == 9 || qi == 459)) GD.Print($"RM2K AUTO: ev{ev.Id}@{ev.X},{ev.Y} page{pi} trig={pg.Trigger} cmds={pg.Commands.Count} cond={string.Join(",", pg.Conditions.Where(c => c.Key.EndsWith("_enabled") && c.Value is bool bb && bb).Select(c => c.Key))} sw={(pg.Conditions.TryGetValue("switch_a_id", out var sa) ? sa : "-")}/{(pg.Conditions.TryGetValue("switch_b_id", out var sb) ? sb : "-")}");
                        }
                }
                else if (s == "rm2kev16")
                {
                    var l = typeof(Main).GetField("_launcher", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(_main)!;
                    var rt = l.GetType().GetProperty("ActiveRuntime")!.GetValue(l) as UniversalRPG.Plugins.Rm2kEngineRuntime;
                    var evs = (System.Collections.Generic.List<UniversalRPG.Rm2k.Rm2kMap.Event>)typeof(UniversalRPG.Plugins.Rm2kEngineRuntime).GetField("_mapEvents", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(rt)!;
                    var e16 = evs.First(e => e.Id == 16);
                    var n = 0;
                    foreach (var c in e16.Pages[0].Commands) GD.Print($"RM2K E16: {n++} code={c.Code} i={c.Indent} p=[{string.Join(",", c.Parameters)}] '{c.Text}'");
                }
                else if (s.StartsWith("rm2ksw") && s.Length > 6 && char.IsDigit(s[6]))
                {
                    var l = typeof(Main).GetField("_launcher", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(_main)!;
                    var rt = l.GetType().GetProperty("ActiveRuntime")!.GetValue(l) as UniversalRPG.Plugins.Rm2kEngineRuntime;
                    var id = int.Parse(s[6..]);
                    while (rt!.Simulation.Switches.Count < id) rt.Simulation.Switches.Add(false);
                    rt.Simulation.Switches[id - 1] = true;
                }
                else if (s == "rm2kdump")
                {
                    var l = typeof(Main).GetField("_launcher", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(_main)!;
                    var rt = l.GetType().GetProperty("ActiveRuntime")!.GetValue(l) as UniversalRPG.Plugins.Rm2kEngineRuntime;
                    var parser = new UniversalRPG.Rm2k.Parser.Rm2kParser();
                    var r = parser.ParseMap(System.IO.Path.Combine(rt!.GameDirectory, "Map0350.lmu"));
                    foreach (var evv in (Godot.Collections.Array<Godot.Collections.Dictionary>)r.Data!["events"])
                    {
                        if (evv["id"].AsInt32() != 1) continue;
                        foreach (var pgv in (Godot.Collections.Array<Godot.Collections.Dictionary>)evv["pages"])
                        {
                            GD.Print($"RM2K DUMP page trig={pgv["trigger"]}");
                            var n = 0;
                            foreach (var cv in (Godot.Collections.Array<Godot.Collections.Dictionary>)pgv["commands"])
                                GD.Print($"RM2K DUMP {n++} code={cv["code"]} i={cv["indent"]} p=[{string.Join(",", (Godot.Collections.Array<long>)cv["parameters"])}] '{cv["text"]}'");
                        }
                    }
                }
                else if (s == "rm2kscan")
                {
                    var l = typeof(Main).GetField("_launcher", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(_main)!;
                    var rt = l.GetType().GetProperty("ActiveRuntime")!.GetValue(l) as UniversalRPG.Plugins.Rm2kEngineRuntime;
                    var parser = new UniversalRPG.Rm2k.Parser.Rm2kParser();
                    var root = rt!.GameDirectory;
                    foreach (var f in System.IO.Directory.GetFiles(root, "Map*.lmu").OrderBy(x => x))
                    {
                        var r = parser.ParseMap(f);
                        if (!r.Success) { GD.Print("RM2K SCAN fail " + f); continue; }
                        foreach (var evv in (Godot.Collections.Array<Godot.Collections.Dictionary>)r.Data!["events"])
                            foreach (var pgv in (Godot.Collections.Array<Godot.Collections.Dictionary>)evv["pages"])
                                foreach (var cv in (Godot.Collections.Array<Godot.Collections.Dictionary>)pgv["commands"])
                                {
                                    var code = cv["code"].AsInt32();
                                    if (code != 10210) continue;
                                    var ps = (Godot.Collections.Array<long>)cv["parameters"];
                                    if (ps.Count < 4) continue;
                                    var hit = ps[0] == 0 ? ps[1] == 4 : ps[0] == 1 ? (ps[1] <= 4 && ps[2] >= 4) : ps[0] == 2;
                                    if (hit) GD.Print($"RM2K SCAN {System.IO.Path.GetFileName(f)} ev{evv["id"]} p=[{string.Join(",", ps)}]");
                                }
                    }
                }
                else if (s == "rm2kcommon")
                {
                    var l = typeof(Main).GetField("_launcher", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(_main)!;
                    var rt = l.GetType().GetProperty("ActiveRuntime")!.GetValue(l) as UniversalRPG.Plugins.Rm2kEngineRuntime;
                    var list = (System.Collections.Generic.List<UniversalRPG.Rm2k.Parser.Rm2kCommonEvent>)typeof(UniversalRPG.Plugins.Rm2kEngineRuntime).GetMethod("ReadCommonEvents", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(rt, null)!;
                    foreach (var c in list)
                        GD.Print($"RM2K COMMON: {c.Id} '{c.Name}' trig={c.Trigger} sw={(c.UsesSwitch ? c.SwitchId : 0)} cmds={c.Commands.Count} sets4={c.Commands.Count(x => x.Code == 10210 && x.Parameters.Count > 3 && x.Parameters[1] <= 4 && x.Parameters[2] >= 4)} tint={string.Join("|", c.Commands.Where(x => x.Code == 11030).Select(x => string.Join(",", x.Parameters)))}");
                }
                else if (s == "rm2ksched")
                {
                    var l = typeof(Main).GetField("_launcher", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(_main)!;
                    var rt = l.GetType().GetProperty("ActiveRuntime")!.GetValue(l) as UniversalRPG.Plugins.Rm2kEngineRuntime;
                    GD.Print("RM2K SCHED: " + rt?.SchedulerReport);
                }
                else if (s == "rgssinfo")
                {
                    var l = typeof(Main).GetField("_launcher", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(_main)!;
                    if (l.GetType().GetProperty("ActiveRuntime")!.GetValue(l) is UniversalRPG.Plugins.RgssVmRuntime vm)
                    {
                        GD.Print($"RGSS INFO: state={vm.State} frames={vm.Frames} ended={vm.GameEnded} saveProblem='{vm.SaveProblem}'");
                        foreach (var m in vm.ScriptProblems.Take(10)) GD.Print("RGSS PROBLEM: " + m);
                        foreach (var m in vm.Messages.TakeLast(10)) GD.Print("RGSS MSG: " + m);
                        foreach (var m in vm.AudioProblems.Take(3)) GD.Print("RGSS AUDIO: " + m);
                    }
                    else GD.Print("RGSS INFO: no vm runtime: " + l.GetType().GetProperty("ActiveRuntime")!.GetValue(l)?.GetType().Name);
                }
                else if (s == "rm2kdiag")
                {
                    var l = typeof(Main).GetField("_launcher", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(_main)!;
                    if (l.GetType().GetProperty("ActiveRuntime")!.GetValue(l) is UniversalRPG.Plugins.Rm2kEngineRuntime rt)
                    { GD.Print("RM2K PICS: " + string.Join(",", rt.Presentation.Pictures.Values.Select(q => q.Id + "=" + q.Name + "@" + q.X + "," + q.Y))); GD.Print("RM2K SCHED: " + rt.SchedulerReport); GD.Print("RM2K RENDER: dirty? colours=" + (rt.RenderedMap == null ? -1 : rt.RenderedMap.Pixels.Where((b, i) => i % 4 == 0 && b != 0).Count()));
                        foreach (var d in rt.Simulation.Diagnostics.TakeLast(80)) GD.Print("RM2K DIAG: " + d); }
                }
                else if (s == "pad")
                {
                    var ps = typeof(Main).GetField("_playerSettings", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(_main)!;
                    ps.GetType().GetProperty("Gamepad")!.SetValue(ps, Enum.Parse(ps.GetType().GetProperty("Gamepad")!.PropertyType, "Always"));
                    Invoke("UpdateGamepadVisibility"); await Frames(5);
                }
                else if (s.StartsWith('t') && Enum.TryParse<GamepadTarget>(s[1..].Split(':')[0], out var target))
                {
                    var size = GetViewport().GetVisibleRect().Size;
                    var pos = target is GamepadTarget.Up or GamepadTarget.Down or GamepadTarget.Left or GamepadTarget.Right
                        ? VirtualGamepadLayout.DpadCenter(size, 1f, false) + target switch
                        {
                            GamepadTarget.Up => new Vector2(0, -1), GamepadTarget.Down => new Vector2(0, 1),
                            GamepadTarget.Left => new Vector2(-1, 0), _ => new Vector2(1, 0),
                        } * VirtualGamepadLayout.DpadRadius(size, 1f) * 0.7f
                        : VirtualGamepadLayout.ButtonCenter(target, size, 1f, false);
                    var after = s.Contains(':') ? int.Parse(s.Split(':')[1]) : 25;
                    Input.ParseInputEvent(new InputEventScreenTouch { Index = 0, Position = pos, Pressed = true });
                    await Frames(3);
                    Input.ParseInputEvent(new InputEventScreenTouch { Index = 0, Position = pos, Pressed = false });
                    await Frames(after);
                }
                else if (s == "mzinfo")
                {
                    var l = typeof(Main).GetField("_launcher", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(_main)!;
                    var rt = (UniversalRPG.Plugins.MzEngineRuntime)l.GetType().GetProperty("ActiveRuntime")!.GetValue(l)!;
                    GD.Print($"MZ INFO: map={rt.CurrentMapId} stopped={rt.Stopped} reason='{rt.StopReason}' stops=[{string.Join(" | ", rt.Stops)}] battleProblem='{rt.BattleProblem}' menuReport='{rt.MenuReport}' lastActions={rt.LastActions.Count} msg={rt.MessageVisible} last=[{string.Join(" | ", rt.LastActions.TakeLast(8).Select(a => a.Command.Code + ":" + a.What))}]");
                    GD.Print("MZ RUNNING: " + rt.RunningPagesReport + " transfer=[" + rt.LastTransfer + "] pics=" + rt.PicturesDrawn + " picCount=" + rt.Facts.Screen.Pictures.Count() + " bright=" + rt.Facts.Screen.Brightness + " fadeIn=" + rt.Facts.Screen.FadeInDuration + " fadeOut=" + rt.Facts.Screen.FadeOutDuration + " choice=" + rt.ChoicePending + " paint=[" + rt.PaintReason + "]");
                    foreach (var pp in rt.Facts.Screen.Pictures) GD.Print($"MZ PIC {pp.Key}: {pp.Value.Name} origin={pp.Value.Origin} x={pp.Value.X} y={pp.Value.Y} sc={pp.Value.ScaleX}/{pp.Value.ScaleY} op={pp.Value.Opacity} sheet={(rt.PictureSheet(pp.Value.Name) != null)}");
                    foreach (var pe in rt.PluginReport) GD.Print("MZ PLUGIN: " + pe);
                }
                else if ((s.StartsWith("g") || s.StartsWith("s")) && s.Length > 1 && char.IsDigit(s[1]))
                {
                    // g<x>:<y>[:wait] -- a left click at a game pixel; "G" prefix variant below is the right click
                    var parts = s[1..].Split(':');
                    var screen = (UniversalRPG.App.Ui.Rm2kGameScreen)typeof(Main).GetField("_gameScreen", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(_main)!;
                    var pos = screen.FromGamePixel(int.Parse(parts[0]), int.Parse(parts[1]));
                    if (s[0] == 's') pos = new Vector2(int.Parse(parts[0]), int.Parse(parts[1]));
                    Input.ParseInputEvent(new InputEventMouseMotion { Position = pos, GlobalPosition = pos });
                    await Frames(2);
                    Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, Position = pos, GlobalPosition = pos, ButtonMask = MouseButtonMask.Left });
                    await Frames(3);
                    Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = false, Position = pos, GlobalPosition = pos });
                    await Frames(parts.Length > 2 ? int.Parse(parts[2]) : 40);
                }
                else if (s == "mzbt")
                {
                    var l = typeof(Main).GetField("_launcher", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(_main)!;
                    var rt = (UniversalRPG.Plugins.MzEngineRuntime)l.GetType().GetProperty("ActiveRuntime")!.GetValue(l)!;
                    GD.Print($"MZ BT: active={rt.BattleActive} log={rt.BattleShowsLog} idx={rt.BattleIndex} cmds={string.Join(",", rt.BattleCommands)} text='{rt.BattleText.Replace("\n", " | ")}'");
                }
                else if (s == "mzbattle")
                {
                    var l = typeof(Main).GetField("_launcher", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(_main)!;
                    var rt = (UniversalRPG.Plugins.MzEngineRuntime)l.GetType().GetProperty("ActiveRuntime")!.GetValue(l)!;
                    GD.Print("MZ BATTLE: " + rt.Facts.StartBattle(1, true, false));
                    await Frames(30);
                    GD.Print($"MZ BATTLE STATE: active={rt.BattleActive} cmds={string.Join(",", rt.BattleCommands)} idx={rt.BattleIndex} text='{rt.BattleText.Replace("\n"," | ")}' win={rt.BattleWindow.X},{rt.BattleWindow.Y},{rt.BattleWindow.Width},{rt.BattleWindow.Height} problem='{rt.BattleProblem}'");
                }
                else if (s == "mzpos")
                {
                    var l = typeof(Main).GetField("_launcher", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(_main)!;
                    var rt = (UniversalRPG.Plugins.MzEngineRuntime)l.GetType().GetProperty("ActiveRuntime")!.GetValue(l)!;
                    GD.Print($"MZ POS: map={rt.CurrentMapId} player={rt.PlayerX},{rt.PlayerY} msg={rt.MessageVisible} choice={rt.ChoicePending} menu={rt.MenuVisible}:{rt.CurrentMenuIndex} report={rt.MenuReport} title={rt.TitleVisible} event={rt.EventRunning} run=[{rt.RunningPagesReport}] stops={rt.Stops.Count} par={rt.ParallelRunning} arrays={string.Join(";", rt.Facts.ArrayVariables.Select(kv => kv.Key + "=" + string.Join(",", kv.Value)))} vars={string.Join(",", rt.Facts.Variables.Select(kv => kv.Key + ":" + kv.Value))} sw={string.Join(",", rt.Facts.Switches.Where(kv => kv.Value).Select(kv => kv.Key))}");
                }
                else if (s == "mzsave" || s == "mzload" || s == "mzmenu")
                {
                    var l = typeof(Main).GetField("_launcher", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(_main)!;
                    var rt = (UniversalRPG.Plugins.MzEngineRuntime)l.GetType().GetProperty("ActiveRuntime")!.GetValue(l)!;
                    if (s == "mzsave") GD.Print("MZ SAVE: " + rt.Speichern(1) + " problem='" + rt.SaveProblem + "'");
                    else if (s == "mzload") GD.Print("MZ LOAD: " + rt.Laden(1) + " problem='" + rt.SaveProblem + "' map=" + rt.CurrentMapId);
                    else { rt.OpenMenu(); GD.Print("MZ MENU: " + string.Join(",", rt.MenuCommands) + " visible=" + rt.MenuVisible); }
                    await Frames(10);
                }
                else if (s == "rm2kbattle")
                {
                    var l = typeof(Main).GetField("_launcher", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(_main)!;
                    var rt = (UniversalRPG.Plugins.Rm2kEngineRuntime)l.GetType().GetProperty("ActiveRuntime")!.GetValue(l)!;
                    var sim = rt.Simulation; string err = "";
                    for (int tid = 1; tid < 80; tid++)
                    {
                        if (UniversalRPG.Rm2k.Simulation.Rm2kBegegnungAufbauen.Versuche(sim.DatabaseData, tid, out var beg, out err))
                        { sim.ActiveTroopId = tid; sim.TroopMembers.Clear(); foreach (var g in beg) sim.TroopMembers.Add(g); sim.IsBattleActive = true; sim.BattleTurn = 0; sim.BattlePhase = 1; GD.Print("RM2K BATTLE troop " + tid); break; }
                    }
                }
                else if (s == "rm2ksave" || s == "rm2kload")
                {
                    var l = typeof(Main).GetField("_launcher", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(_main)!;
                    var rt = (UniversalRPG.Plugins.Rm2kEngineRuntime)l.GetType().GetProperty("ActiveRuntime")!.GetValue(l)!;
                    string e; bool ok = s == "rm2ksave" ? rt.TrySaveSlot("1", out e) : rt.TryLoadSlot("1", out e);
                    GD.Print("RM2K " + s + " ok=" + ok + " " + e);
                }
                else if (s == "rm2kko")
                {
                    var l = typeof(Main).GetField("_launcher", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(_main)!;
                    var rt = (UniversalRPG.Plugins.Rm2kEngineRuntime)l.GetType().GetProperty("ActiveRuntime")!.GetValue(l)!;
                    var sim = rt.Simulation; var h = sim.PartyMemberIds[0];
                    sim.CurrentHp[h] = 0; sim.ConditionsOf(h).Add(1);
                }
                else if (s == "rm2kgive")
                {
                    var l = typeof(Main).GetField("_launcher", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(_main)!;
                    var rt = (UniversalRPG.Plugins.Rm2kEngineRuntime)l.GetType().GetProperty("ActiveRuntime")!.GetValue(l)!;
                    var sim = rt.Simulation; bool med = false, wpn = false, shield = false;
                    foreach (var rawItem in sim.DatabaseData["items"].AsGodotArray())
                    {
                        var it = rawItem.AsGodotDictionary(); if (!it.ContainsKey("type")) continue;
                        var t = it["type"].AsInt32(); var id = it["id"].AsInt32();
                        if (t == 6 && !med && it.ContainsKey("recover_hp") && it["recover_hp"].AsInt32() > 0) { sim.ItemCounts[id] = 2; med = true; }
                        if (t == 1 && !wpn) { sim.ItemCounts[id] = 2; wpn = true; }
                        if (t == 2 && !shield) { sim.ItemCounts[id] = 1; shield = true; }
                    }
                    foreach (var rawKo in sim.DatabaseData["items"].AsGodotArray())
                    {
                        var ko = rawKo.AsGodotDictionary();
                        if (ko.ContainsKey("type") && ko["type"].AsInt32() == 6 && ko.ContainsKey("ko_only") && ko["ko_only"].AsInt32() != 0) { sim.ItemCounts[ko["id"].AsInt32()] = 2; GD.Print("RM2K KO item " + ko["id"] + " " + ko["name"]); break; }
                    }
                    if (sim.PartyMemberIds.Count > 1) { var h2 = sim.PartyMemberIds[1]; sim.CurrentHp[h2] = 0; sim.ConditionsOf(h2).Add(1); }
                    GD.Print("RM2K PARTY " + string.Join(",", sim.PartyMemberIds));
                    var hero = sim.PartyMemberIds[0]; sim.CurrentHp[hero] = 1;
                    foreach (var rawSk in sim.DatabaseData["skills"].AsGodotArray())
                    {
                        var sk = rawSk.AsGodotDictionary();
                        if (sk.ContainsKey("affect_hp") && sk["affect_hp"].AsInt32() != 0 && sk.ContainsKey("scope") && sk["scope"].AsInt32() >= 2 && sk.ContainsKey("type") && sk["type"].AsInt32() == 0)
                        { sim.SkillsOf(hero).Add(sk["id"].AsInt32()); sim.CurrentSp[hero] = 99; break; }
                    }
                    GD.Print($"RM2K GIVE: items={string.Join(",", sim.ItemCounts.Select(e => e.Key + "x" + e.Value))} skills={string.Join(",", sim.SkillsOf(hero))} hero={hero}");
                }
                else if (s == "rm2kmidi") await Rm2kMidiCheck();
                else if (s == "saves")
                {
                    var root = GameLibrary.SaveRoot;
                    var files = Directory.Exists(root) ? Directory.GetFiles(root, "*", SearchOption.AllDirectories) : Array.Empty<string>();
                    GD.Print("SAVES: " + (files.Length == 0 ? "(none)" : string.Join("; ", files.Select(f => Path.GetRelativePath(root, f) + " " + new FileInfo(f).Length + "B"))));
                }
                else if (s.StartsWith('w')) await Frames(int.Parse(s[1..]));
                else if (s.StartsWith('c')) await Capture(s[1..]);
                else if (s.StartsWith('k'))
                {
                    var parts = s[1..].Split(':');
                    await Press(Enum.Parse<Key>(parts[0]), parts.Length > 1 ? int.Parse(parts[1]) : 25);
                }
                else throw new InvalidOperationException("unknown step " + s);
            }
            GD.Print("FLOW DONE");
            GetTree().Quit(0);
        }
        catch (Exception e) { GD.PushError(e.ToString()); GetTree().Quit(1); }
    }

    /// <summary>RM2000/2003 music: a .mid in BGM/ must play through the SoundFont synthesizer and stop again.</summary>
    private async Task Rm2kMidiCheck()
    {
        var root = Path.Combine(_out, "midi-game"); Directory.CreateDirectory(Path.Combine(root, "BGM"));
        File.WriteAllBytes(Path.Combine(root, "BGM", "song.mid"), UniversalRPG.Tests.Core.TestMidiSynth.MakeMidi(9600));
        var node = new Rm2kAudioOutput(); AddChild(node); await Frames(2);
        node.SetzeWurzel(root, "");
        var state = new UniversalRPG.Rm2k.Simulation.Rm2kAudioState();
        state.Play(UniversalRPG.Rm2k.Simulation.Rm2kChannel.BackgroundMusic, "song", 100, 100, 50, 0);
        node.SetzeKanaele(state); await Frames(30);
        var playing = node.Traegt(0);
        node.SetzeKanaele(state); await Frames(10);
        var still = node.Traegt(0);
        node.StoppeAlle();
        GD.Print($"RM2K MIDI: playing={playing} sameNameKeeps={still} afterStop={node.Traegt(0)}");
        node.QueueFree();
    }

    private static string Env(string n) => System.Environment.GetEnvironmentVariable(n) ?? throw new InvalidOperationException("Set " + n);
    private async Task Frames(int n) { for (var i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
    private async Task Press(Key key, int after)
    {
        GetWindow().PushInput(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = true });
        await Frames(3);
        GetWindow().PushInput(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = false });
        await Frames(after);
    }
    private async Task Capture(string name)
    {
        await Frames(3);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        var err = GetViewport().GetTexture().GetImage().SavePng(Path.Combine(_out, name + ".png"));
        if (err != Error.Ok) throw new IOException($"capture {name}: {err}");
    }
    private void Invoke(string name) => typeof(Main).GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(_main, null);
}
