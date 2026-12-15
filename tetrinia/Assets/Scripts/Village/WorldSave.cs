using System;
using System.Collections.Generic;
using Tetrinia.Battle;

namespace Tetrinia.Village
{
    /// <summary>
    /// 저장 파일의 내용. 유니티의 JsonUtility로 그대로 글자로 바꿀 수 있게 단순한 필드와 배열만 쓴다.
    /// 저장하지 않는 것: 진행 중인 일(땅 파기·수집·성벽 쌓기·시설 일·토벌), 교전, 지상의 습격자, 유적 탐험.
    /// 그래서 저장은 적과 교전이 없고 탐험대가 없을 때만 한다 (World.CheckSave).
    /// </summary>
    [Serializable]
    public class SaveData
    {
        public int Version = 1;
        public string SavedAt;
        public int Day;
        public float Hour, CoreHp;
        public int PendingSpawns;
        public int[] Stock, Items;
        public bool AwaitingOmen;
        public int[] OmenOffer;
        public int OmenPick;
        public float[] RuinOdds;
        public TileSave[] Tiles;
        public NodeSave[] Nodes;
        public WallSave[] Walls;
        public RelicSave[] Relics;
        public FacilitySave[] Buildings;
        public VillagerSave[] Villagers;
        public LairSave[] Lairs;
    }

    [Serializable] public class TileSave { public int State; public bool Ladder; public int Danger, Vein; public bool Ruin; }
    [Serializable] public class NodeSave { public int Type; public float X; public int Level, Amount, Max; public float Regen; }
    [Serializable] public class WallSave { public int State, Material; public float Hp, MaxHp; public int[] Cells; }
    [Serializable] public class RelicSave { public string Name; public int Kind, Day; }
    [Serializable] public class FacilitySave { public int Type, Level, Col = -1, Row = -1; public float X; }
    [Serializable] public class LairSave { public string Name; public float Hp; public int Col, Row; }

    [Serializable]
    public class VillagerSave
    {
        public string Name, ClassId, SpriteId, PortraitId;
        public bool Child, Downed;
        public int Age, Level, Home = -1;
        public float[] Stats;
        public string[] ExpIds;
        public float[] ExpValues;
        public float R, G, B, Hp, X, Y;
        public float EyeR, EyeG, EyeB;         // 눈 색 (없으면 기본 갈색)
        public float SkinR, SkinG, SkinB;      // 피부색 (예전 저장에는 없어서 0이다: 불러올 때 기본색으로 둔다)
    }

    public partial class World
    {
        /// <summary>지금 저장할 수 있는지. 되면 null, 아니면 이유.</summary>
        public string CheckSave()
        {
            if (Fallen) return "신상이 무너져 저장할 수 없습니다";
            if (Expedition != null) return "유적 탐험 중에는 저장할 수 없습니다";
            if (!Calm) return "적이 있거나 전투 중에는 저장할 수 없습니다";
            return null;
        }

        public SaveData ToSave()
        {
            var d = new SaveData();
            d.SavedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
            d.Day = Day; d.Hour = Hour; d.CoreHp = CoreHp; d.PendingSpawns = PendingSpawns;
            d.Stock = (int[])Stock.Clone();
            d.Items = (int[])Items.Clone();
            d.AwaitingOmen = AwaitingOmen; d.OmenOffer = (int[])OmenOffer.Clone(); d.OmenPick = OmenPick;
            d.RuinOdds = (float[])RuinOdds.Clone();

            d.Tiles = new TileSave[Cols * Rows];
            for (int c = 0; c < Cols; c++)
                for (int r = 0; r < Rows; r++)
                {
                    var t = Tiles[c, r];
                    d.Tiles[c * Rows + r] = new TileSave
                    {
                        State = t.State == TileState.Open ? (int)TileState.Open : (int)TileState.Soil,   // 파던 땅은 흙으로 돌아간다
                        Ladder = t.LadderUp, Danger = t.Danger, Vein = t.Vein, Ruin = t.RuinEntrance,
                    };
                }

            d.Nodes = new NodeSave[Nodes.Count];
            for (int i = 0; i < Nodes.Count; i++)
            {
                var n = Nodes[i];
                d.Nodes[i] = new NodeSave { Type = (int)n.Type, X = n.X, Level = n.Level, Amount = n.Amount, Max = n.Max, Regen = n.Regen };
            }

            d.Walls = new WallSave[Walls.Count];
            for (int i = 0; i < Walls.Count; i++)
            {
                var w = Walls[i];
                var ws = new WallSave { State = (int)WallState.Empty, Material = (int)w.Material };
                if (w.State == WallState.Built)
                {
                    ws.State = (int)WallState.Built; ws.Hp = w.Hp; ws.MaxHp = w.MaxHp;
                    ws.Cells = new int[WallCols * WallRows];
                    for (int x = 0; x < WallCols; x++) for (int y = 0; y < WallRows; y++) ws.Cells[x * WallRows + y] = w.Cells[x, y];
                }
                else if (w.State == WallState.Building) d.Stock[(int)w.Material] += WallCost;   // 쌓다 만 성벽은 자원으로 돌려받는다
                d.Walls[i] = ws;
            }

            d.Relics = new RelicSave[Relics.Count];
            for (int i = 0; i < Relics.Count; i++) d.Relics[i] = new RelicSave { Name = Relics[i].Name, Kind = Relics[i].Kind, Day = Relics[i].Day };

            d.Buildings = new FacilitySave[Buildings.Count];
            for (int i = 0; i < Buildings.Count; i++)
            {
                var b = Buildings[i];
                d.Buildings[i] = new FacilitySave { Type = (int)b.Type, Level = b.Level, X = b.X, Col = b.Tile != null ? b.Tile.Col : -1, Row = b.Tile != null ? b.Tile.Row : -1 };
            }

            d.Villagers = new VillagerSave[Villagers.Count];
            for (int i = 0; i < Villagers.Count; i++)
            {
                var v = Villagers[i];
                var vs = new VillagerSave
                {
                    Name = v.Name, ClassId = v.ClassId ?? "", SpriteId = v.SpriteId ?? "", PortraitId = v.PortraitId ?? "", Child = v.Child, Age = v.AgeDays,
                    Stats = (float[])v.Stats.Clone(), R = v.R, G = v.G, B = v.B, Hp = v.Hp, Downed = v.Downed,
                    SkinR = v.SkinR, SkinG = v.SkinG, SkinB = v.SkinB, EyeR = v.EyeR, EyeG = v.EyeG, EyeB = v.EyeB,
                    X = v.X, Y = LevelY(v.Level), Level = v.Level, Home = v.Home != null ? Buildings.IndexOf(v.Home) : -1,
                };
                if (!Grounded(v) && v.Path.Count > 0) { vs.Level = v.Path[0].Level; vs.X = v.Path[0].X; vs.Y = LevelY(vs.Level); }   // 사다리 중간이면 그 끝에 세운다
                var ids = new List<string>(); var vals = new List<float>();
                foreach (var kv in v.ClassExp) { ids.Add(kv.Key); vals.Add(kv.Value); }
                vs.ExpIds = ids.ToArray(); vs.ExpValues = vals.ToArray();
                d.Villagers[i] = vs;
            }

            var lairs = new List<LairSave>();
            for (int i = 0; i < Raiders.Count; i++)
            {
                var r = Raiders[i];
                if (r.Lair == null) continue;
                lairs.Add(new LairSave { Name = r.Def.Name, Hp = r.Hp, Col = r.Lair.Col, Row = r.Lair.Row });
            }
            d.Lairs = lairs.ToArray();
            return d;
        }

        /// <summary>저장 파일에서 세계를 다시 만든다. 땅속에 숨은 괴물·광맥처럼 아직 드러나지 않은 것도 그대로 돌아온다.</summary>
        public static World FromSave(SaveData d, int seed)
        {
            var w = new World(seed);
            w.Villagers.Clear(); w.Buildings.Clear(); w.Notices.Clear(); w.Nodes.Clear(); w.Relics.Clear(); w.Raiders.Clear(); w.openTiles.Clear();
            w.LookQueue.Clear();
            w.Day = d.Day; w.Hour = d.Hour; w.CoreHp = d.CoreHp; w.PendingSpawns = d.PendingSpawns;
            Copy(d.Stock, w.Stock);
            Copy(d.Items, w.Items);
            w.AwaitingOmen = d.AwaitingOmen;
            w.OmenOffer = d.OmenOffer ?? new int[0];
            w.OmenPick = d.OmenPick;
            if (d.RuinOdds != null && d.RuinOdds.Length == RuinCatalog.Kinds.Length) w.RuinOdds = d.RuinOdds;

            if (d.Tiles != null && d.Tiles.Length == Cols * Rows)
                for (int c = 0; c < Cols; c++)
                    for (int r = 0; r < Rows; r++)
                    {
                        var ts = d.Tiles[c * Rows + r];
                        var t = w.Tiles[c, r];
                        t.State = (TileState)ts.State; t.LadderUp = ts.Ladder; t.Danger = ts.Danger; t.Vein = ts.Vein; t.RuinEntrance = ts.Ruin;
                        if (t.State == TileState.Open) w.openTiles.Add(t);
                    }

            if (d.Nodes != null)
                foreach (var ns in d.Nodes)
                {
                    w.AddNode((ResourceType)ns.Type, ns.X, ns.Level, ns.Max);
                    var n = w.Nodes[w.Nodes.Count - 1];
                    n.Amount = ns.Amount; n.Regen = ns.Regen;
                }

            if (d.Walls != null)
                for (int i = 0; i < d.Walls.Length && i < w.Walls.Count; i++)
                {
                    var ws = d.Walls[i];
                    var wall = w.Walls[i];
                    wall.Material = (ResourceType)ws.Material;
                    if (ws.State != (int)WallState.Built || ws.Cells == null) continue;
                    wall.State = WallState.Built; wall.Hp = ws.Hp; wall.MaxHp = ws.MaxHp;
                    wall.Cells = new int[WallCols, WallRows];
                    for (int x = 0; x < WallCols; x++) for (int y = 0; y < WallRows; y++) wall.Cells[x, y] = ws.Cells[x * WallRows + y];
                    wall.Version++;
                }

            if (d.Relics != null)
                foreach (var rs in d.Relics) w.Relics.Add(new Relic { Name = rs.Name, Kind = rs.Kind, Day = rs.Day });

            if (d.Buildings != null)
                foreach (var fs in d.Buildings)
                {
                    Tile tile = fs.Col >= 0 && fs.Row >= 0 ? w.Tiles[fs.Col, fs.Row] : null;
                    w.AddFacility((FacilityType)fs.Type, fs.Level, fs.X, tile);
                }

            if (d.Villagers != null)
                foreach (var vs in d.Villagers)
                {
                    var v = new Villager();
                    v.Name = vs.Name;
                    v.ClassId = string.IsNullOrEmpty(vs.ClassId) ? null : vs.ClassId;
                    v.Child = vs.Child; v.AgeDays = vs.Age;
                    v.SpriteId = string.IsNullOrEmpty(vs.SpriteId) ? null : vs.SpriteId;
                    v.PortraitId = string.IsNullOrEmpty(vs.PortraitId) ? null : vs.PortraitId;
                    Copy(vs.Stats, v.Stats);
                    if (vs.ExpIds != null)
                        for (int i = 0; i < vs.ExpIds.Length && i < vs.ExpValues.Length; i++) v.ClassExp[vs.ExpIds[i]] = vs.ExpValues[i];
                    v.R = vs.R; v.G = vs.G; v.B = vs.B;
                    if (vs.SkinR + vs.SkinG + vs.SkinB > 0.01f) { v.SkinR = vs.SkinR; v.SkinG = vs.SkinG; v.SkinB = vs.SkinB; }
                    if (vs.EyeR + vs.EyeG + vs.EyeB > 0.01f) { v.EyeR = vs.EyeR; v.EyeG = vs.EyeG; v.EyeB = vs.EyeB; }
                    v.Rebuild();
                    v.Hp = Math.Min(vs.Hp, v.Def.MaxHp); v.Downed = vs.Downed;
                    v.Level = vs.Level; v.X = vs.X; v.Y = LevelY(vs.Level);
                    if (vs.Home >= 0 && vs.Home < w.Buildings.Count) v.Home = w.Buildings[vs.Home];
                    v.Idle = 0.5f;
                    w.Villagers.Add(v);
                }

            if (d.Lairs != null)
                foreach (var ls in d.Lairs)
                {
                    var t = w.Tiles[ls.Col, ls.Row];
                    UnitDef def = w.cavePool[0];
                    for (int i = 0; i < w.cavePool.Length; i++) if (w.cavePool[i].Name == ls.Name) def = w.cavePool[i];
                    var r = new Raider { Def = def, Hp = ls.Hp, Lurking = true, Lair = t, Level = t.Row, Y = LevelY(t.Row) };
                    w.Raiders.Add(r);
                }
            for (int c = 0; c < Cols; c++)
                for (int r = 0; r < Rows; r++)
                {
                    var lair = w.LairOf(w.Tiles[c, r]);
                    for (int i = 0; i < lair.Count; i++) lair[i].X = LairX(w.Tiles[c, r], i, lair.Count);
                }
            return w;
        }

        static void Copy(int[] from, int[] to)
        {
            if (from == null) return;
            for (int i = 0; i < from.Length && i < to.Length; i++) to[i] = from[i];
        }

        static void Copy(float[] from, float[] to)
        {
            if (from == null) return;
            for (int i = 0; i < from.Length && i < to.Length; i++) to[i] = from[i];
        }
    }
}
