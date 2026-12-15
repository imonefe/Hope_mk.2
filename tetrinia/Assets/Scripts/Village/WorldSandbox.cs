using System;
using System.Collections.Generic;
using Tetrinia.Battle;

namespace Tetrinia.Village
{
    /// <summary>
    /// 실험용 맵: 전투·시설·지하를 바로 시험해 볼 수 있게, 어느 정도 플레이한 마을을 만들어 준다.
    /// 주민 10명(직업 5종 × 2명), 시설 전부(지상 9채, 지하 4채), 성벽 4개, 지하 1층 10칸·2층 5칸, 열린 유적 입구 2개, 넉넉한 자원.
    /// 판 칸에는 괴물이 숨어 있지 않다. 시작 화면의 '실험용 맵'으로 연다.
    /// </summary>
    public partial class World
    {
        /// <summary>실험용 맵이면 true (맵 화면에 '적 불러오기' 같은 시험 버튼이 보인다). 저장하지 않는다.</summary>
        public bool Sandbox;

        public static World CreateSandbox(int seed)
        {
            var w = new World(seed);
            w.BuildSandbox();
            return w;
        }

        void BuildSandbox()
        {
            Sandbox = true;
            Notices.Clear();
            LookQueue.Clear();                          // 실험용 맵은 외형을 묻지 않고 바로 시작한다 (주민을 눌러 고칠 수 있다)
            Day = 6; Hour = 9f;

            // 지하: 1층은 가운데 10칸(열 20~29), 2층은 5칸(열 22~26). 판 칸에는 괴물이 없다
            for (int c = 20; c <= 29; c++) OpenSandboxTile(Tiles[c, 0], c == 23 || c == 27);
            for (int c = 22; c <= 26; c++) OpenSandboxTile(Tiles[c, 1], c == 24);
            // 열린 유적 입구 2개: 1층 왼쪽 끝 옆, 2층 오른쪽 끝 옆
            OpenSandboxEntrance(Tiles[19, 0]);
            OpenSandboxEntrance(Tiles[27, 1]);

            // 자원은 넉넉히
            Stock[0] = 999; Stock[1] = 999; Stock[2] = 999;

            // 시설: 지상에 하나씩 (숙소는 둘), 지하에 숙소 둘·훈련장·대장간 (지상은 나무·바위 사이가 좁다)
            var surface = new[]
            {
                FacilityType.Guild, FacilityType.RelicVault, FacilityType.Lodging, FacilityType.Lodging,
                FacilityType.Training, FacilityType.School, FacilityType.Church, FacilityType.Dining,
                FacilityType.Playground,
            };
            foreach (var type in surface) PlaceSandboxFacility(type);
            PlaceFacility(FacilityType.Lodging, TileCenter(21), LevelY(0) + 1f);
            PlaceFacility(FacilityType.Training, TileCenter(28), LevelY(0) + 1f);
            PlaceFacility(FacilityType.Forge, TileCenter(25), LevelY(0) + 1f);
            PlaceFacility(FacilityType.Lodging, TileCenter(25), LevelY(1) + 1f);

            // 성벽: 안쪽 둘은 돌, 바깥 둘은 철
            for (int i = 0; i < Walls.Count; i++)
            {
                var wall = Walls[i];
                wall.Material = Math.Abs(wall.X) < 70f ? ResourceType.Stone : ResourceType.Iron;
                wall.Cells = new int[WallCols, WallRows];
                for (int y = 0; y < WallPieces; y++)
                    for (int x = 0; x < WallCols; x++) wall.Cells[x, y] = 1 + rng.Next(2);
                wall.MaxHp = WallBaseHp[(int)wall.Material];
                wall.Hp = wall.MaxHp;
                wall.State = WallState.Built;
                wall.Version++;
            }

            Stock[0] = 999; Stock[1] = 999; Stock[2] = 999;      // 짓고 남은 자원도 다시 채운다

            // 주민: 아델(검사) + 9명. 직업 5종이 두 명씩, 직업 경험치도 조금 쌓여 있다
            var adel = Villagers[0];
            adel.ClassId = "sword";
            adel.ClassExp["sword"] = 900f;
            string[] names = { "브란", "미라", "카이", "토비", "루나", "세라", "오웬", "니나", "루카" };
            string[] classes = { "tank", "tank", "rogue", "rogue", "mage", "mage", "archer", "archer", "sword" };
            for (int i = 0; i < names.Length; i++)
            {
                var stats = new float[People.StatCount];
                for (int s = 0; s < stats.Length; s++) stats[s] = 140f + rng.Next(160);
                var v = AddVillager(names[i], classes[i], -1, stats,
                    0.35f + (float)rng.NextDouble() * 0.6f, 0.35f + (float)rng.NextDouble() * 0.6f, 0.35f + (float)rng.NextDouble() * 0.6f);
                v.ClassExp[classes[i]] = 300f + rng.Next(1200);
                v.X = -24f + 5f * i;
                Looks.SetSkin(v, rng.Next(Looks.NaturalCount));
                Looks.SetEye(v, rng.Next(Looks.Eyes.Length));
            }
            foreach (var v in Villagers) { v.Rebuild(); v.Hp = v.Def.MaxHp; }

            // 창고: 직업 아이템 몇 개, 유물 두 개
            for (int i = 0; i < Items.Length; i++) Items[i] = 2;
            if (RuinCatalog.Kinds.Length > 0)
            {
                Relics.Add(new Relic { Name = RuinCatalog.Kinds[0].Relics[0], Kind = 0, Day = 3 });
                Relics.Add(new Relic { Name = RuinCatalog.Kinds[1 % RuinCatalog.Kinds.Length].Relics[0], Kind = 1 % RuinCatalog.Kinds.Length, Day = 5 });
            }

            Notices.Add("실험용 맵입니다. 왼쪽의 시험 버튼으로 전투와 출생을 시험하고, 주민 카드의 '외형 수정'으로 외형을 고칠 수 있습니다.");
        }

        void OpenSandboxTile(Tile t, bool ladder)
        {
            t.State = TileState.Open;
            t.LadderUp = ladder;                        // 위층(1층이면 지상)과 잇는 사다리는 층마다 한 곳
            t.Danger = 0;
            t.Job = null;
            if (!openTiles.Contains(t)) openTiles.Add(t);
            if (t.Vein >= 0) AddNode((ResourceType)t.Vein, TileCenter(t.Col) + 2.2f, t.Row, 8);
            t.Vein = -1;
        }

        void OpenSandboxEntrance(Tile t)
        {
            t.RuinEntrance = true;
            t.Vein = -1;
            OpenSandboxTile(t, false);
        }

        /// <summary>신상에서 가까운 빈자리부터 찾아 짓는다.</summary>
        void PlaceSandboxFacility(FacilityType type)
        {
            for (float d = 4f; d <= BuildRange; d += 0.5f)
                for (int s = -1; s <= 1; s += 2)
                    if (PlaceFacility(type, s * d, SurfaceY + 1f) != null) return;
        }

        /// <summary>시험용: 지상에 있는 성인 둘을 무작위로 골라 아이가 태어나게 한다. 성인이 둘보다 적으면 null.</summary>
        public Villager SpawnTestBirth()
        {
            var adults = new List<Villager>();
            foreach (var v in Villagers) if (!v.Child && !v.Hidden && v.Level < 0 && v.Encounter == null) adults.Add(v);
            if (adults.Count < 2) return null;
            int i = rng.Next(adults.Count), j = rng.Next(adults.Count - 1);
            if (j >= i) j++;
            return BirthChild(adults[i], adults[j]);
        }

        /// <summary>
        /// 시험용: 지상의 x 근처에 적 count마리를 불러온다. 적은 평소처럼 신상 쪽으로 걸어가다 주민과 닿으면 싸운다.
        /// 성벽 안쪽에서 바로 싸움을 보려고 쓴다.
        /// </summary>
        public void SpawnTestRaiders(float x, int count)
        {
            float strength = WaveStrength(Day);
            for (int i = 0; i < count; i++)
            {
                var r = new Raider();
                r.Def = enemyPool[rng.Next(enemyPool.Length)].Scaled(strength, strength);
                r.Hp = r.Def.MaxHp;
                r.X = x + 2.5f * i * Math.Sign(x == 0f ? 1f : x);
                r.Y = SurfaceY;
                Raiders.Add(r);
            }
        }
    }
}
