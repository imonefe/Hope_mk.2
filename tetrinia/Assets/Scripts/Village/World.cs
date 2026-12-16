using System;
using System.Collections.Generic;
using Tetrinia.Battle;

namespace Tetrinia.Village
{
    public enum TileState { Soil, Digging, Open }

    /// <summary>지하의 땅 한 칸. 처음에는 전부 흙이고, 지형 수정 모드에서 파야 열린다. 판 땅에 괴물이 숨어 있었으면 그 칸에 남는다.</summary>
    public class Tile
    {
        public int Col, Row;
        public TileState State;
        public bool LadderUp;      // 위층(또는 지상)으로 올라가는 사다리가 있다
        public int Danger;         // 숨어 있는 지하 괴물 수 (만나기 전까지는 알 수 없다)
        public int Vein = -1;      // 묻혀 있는 광맥의 자원 종류 (없으면 -1). 파야 드러난다
        public bool RuinEntrance;  // 유적 입구 타일 (흙이면 파야 열리고, 열리면 입구가 된다)
        public DigJob Job;
        public HuntJob Hunt;       // 남은 괴물을 치러 가는 토벌대
    }

    public enum ResourceType { Wood = 0, Stone = 1, Iron = 2 }

    /// <summary>맵에 있는 자원: 지상의 나무와 바위, 지하의 광맥. 캐면 줄고 시간이 지나면 다시 찬다.</summary>
    public class ResourceNode
    {
        public ResourceType Type;
        public float X;
        public int Level = -1;
        public int Amount, Max;
        public float Regen;
        public GatherJob Job;
    }

    public enum WallState { Empty, Building, Built }

    /// <summary>성벽 자리 하나. 자원만 써서 짓고, 쓴 자원이 내구와 겉모습을 정한다.</summary>
    public class Wall
    {
        public float X;
        public WallState State;
        public ResourceType Material;
        public float Hp, MaxHp;
        public int[,] Cells;                  // 쌓인 벽돌 (가로 WallCols × 세로 WallRows, 0이면 빈칸)
        public int Version;                   // 모습이 바뀌면 오른다
        public BuildJob Job;
    }

    /// <summary>주민에게 맡긴 일의 공통 부분.</summary>
    public abstract class Job
    {
        public readonly List<Villager> Workers = new List<Villager>();
        public abstract string Label { get; }
    }

    /// <summary>자원 수집: 자원이 바닥날 때까지 캔다. 캔 만큼 바로 창고 재고가 된다.</summary>
    public class GatherJob : Job
    {
        public ResourceNode Node;
        public float Progress;
        public override string Label { get { return "수집"; } }
    }

    /// <summary>성벽 쌓기: 일꾼이 자리에 서면 정해진 시간 동안 한 줄씩 올라간다.</summary>
    public class BuildJob : Job
    {
        public Wall Wall;
        public int Placed;                    // 쌓은 줄 수
        public float Timer;
        public override string Label { get { return "성벽 쌓기"; } }
    }

    /// <summary>성벽 뒤의 뒷줄 주민이 맵에서 쏜 투사체.</summary>
    public class MapShot
    {
        public float X, Y, Damage;
        public Raider Target;
    }

    /// <summary>땅 파기 한 건 (지형 수정 모드): 어떤 땅을 누가 파고 있는지.</summary>
    public class DigJob : Job
    {
        public Tile Tile;
        public override string Label { get { return "땅 파기"; } }
        public float Progress, Required;     // 일꾼 한 명이 1초에 1씩 채운다
        public int EntryLevel;               // 일꾼이 서서 파는 자리의 층 (-1 = 지상)
        public float EntryX;
        public bool FromAbove;               // 위에서 파 내려가는 중 (완료되면 사다리가 생긴다)
    }

    /// <summary>
    /// 유적 탐험대. 입구까지 걸어간 뒤(Inside = false) 유적 안으로 사라지고(Inside = true),
    /// 그 뒤로는 맵이 아니라 유적의 방(Room) 사이를 오간다.
    /// </summary>
    public class Expedition : Job
    {
        public Tile Entrance;
        public bool Inside;
        public Ruin Ruin;                    // 들어갈 때 새로 만든다
        public RuinRoom Room;                // 지금 있는 방
        public readonly List<RuinRoom> Route = new List<RuinRoom>();   // 가는 중인 방들 (Route[0]이 다음 방)
        public float Step;                   // 다음 방까지 간 정도 (0~1)
        public Encounter Fight;              // 크리처와 싸우는 중이면 그 교전
        public Relic Relic;                  // 얻은 유물 (없으면 null)
        public override string Label { get { return "유적 탐험"; } }
    }

    public struct Waypoint { public float X, Y; public int Level; }

    /// <summary>
    /// 마을 주민. 평소에는 돌아다니고, 플레이어가 옮기면 그 자리를 지킨다.
    /// 아이로 태어나 ChildDays일이 지나면 성인이 된다. 아이는 작업과 전투에 나가지 않고, 시설에서 일하며 능력치가 두 배로 자란다.
    /// 직업은 성인에게 준 직업 아이템이 정한다. Def(전투용 정의)는 능력치와 직업에서 다시 만든다.
    /// </summary>
    public class Villager
    {
        public string Name;
        public UnitDef Def;
        public bool Child;
        public int AgeDays;
        public readonly float[] Stats = new float[People.StatCount];
        public string ClassId;            // 직업 (null = 무직). 직업 아이템을 주면 정해진다
        public readonly Dictionary<string, float> ClassExp = new Dictionary<string, float>();   // 직업마다 따로 쌓이는 경험치
        public float R = 0.8f, G = 0.8f, B = 0.8f;
        public float SkinR = Looks.BaseR, SkinG = Looks.BaseG, SkinB = Looks.BaseB;   // 피부색 (외형 커스터마이징, Looks 참고)
        public float EyeR = 150f / 255f, EyeG = 95f / 255f, EyeB = 60f / 255f;           // 눈 색 (기본 갈색)
        public string SpriteId;           // 이 사람만의 맵 도트 그림 (없으면 직업 그림, 그것도 없으면 박스). 아이 때는 쓰지 않는다
        public string PortraitId;         // 캐릭터 시트의 초상화 그림 (없으면 임시 얼굴)
        public bool Sheltered;            // 밤에 숙소(거주구)에 들어가 있다 (맵에서 사라진다)
        public bool GoingHome;            // 숙소로 가는 중
        public Facility Home;             // 밤에 들어가는 숙소 (없으면 신상에 숨는다)
        public bool Dirty;                // 능력치가 올라 Def를 다시 만들어야 한다 (교전이 끝난 뒤에)
        public float X, Y;
        public int Level = -1;            // -1 = 지상, 0부터는 지하 층
        public readonly List<Waypoint> Path = new List<Waypoint>();
        public float Idle, Speed;
        public float Hp;
        public bool Downed;               // 쓰러짐 (다음 아침에 회복)
        public bool HasOrder;             // 플레이어가 보낸 자리에서 대기 중
        public Job Job;                   // 맡은 일 (땅 파기, 수집, 성벽 쌓기, 유적 탐험, 토벌, 아이의 시설 일)
        public bool InRuin;               // 유적 안에 있다 (맵에서 사라지고, 맵의 교전·사격에 끼지 않는다)
        public float ShotTimer;           // 성벽 뒤에서 쏘는 간격
        public Encounter Encounter;
        public float Lift;                // 전투 중 점프로 뜬 높이 (맵 단위)
        public float Lunge;               // 격돌 연출용 타이머

        public ClassInfo Class { get { return ClassId == null || Child ? People.None : People.ClassOf(ClassId); } }
        public int StatValue(Stat s) { return (int)Stats[(int)s]; }
        public bool Hidden { get { return InRuin || Sheltered; } }

        public float ExpOf(string classId)
        {
            float e;
            return classId != null && ClassExp.TryGetValue(classId, out e) ? e : 0f;
        }

        public int ClassLevelOf(string classId) { return People.ClassLevel(ExpOf(classId)); }

        public void AddStat(Stat s, float amount)
        {
            if (amount <= 0f) return;
            int before = (int)Stats[(int)s];
            Stats[(int)s] += amount;
            if ((int)Stats[(int)s] != before) Dirty = true;
        }

        public void AddExp(string classId, float amount)
        {
            if (classId == null || amount <= 0f) return;
            float e = ExpOf(classId);
            int before = People.ClassLevel(e);
            ClassExp[classId] = e + amount;
            if (People.ClassLevel(e + amount) != before) Dirty = true;
        }

        /// <summary>능력치와 직업에서 전투용 정의를 다시 만든다. 체력은 비율을 지킨다.</summary>
        public void Rebuild()
        {
            float frac = Def == null || Def.MaxHp <= 0f ? 1f : Hp / Def.MaxHp;
            Def = People.BuildDef(this);
            Hp = frac * Def.MaxHp;
            Speed = Def.MoveSpeed * World.VillagerSpeedFactor;
            Dirty = false;
        }
    }

    /// <summary>적. 밤에 지상 양쪽에서 몰려오는 습격자이거나, 지하에 숨어 있던 괴물이다.</summary>
    public class Raider
    {
        public UnitDef Def;
        public float X, Y;
        public int Level = -1;
        public float Hp;
        public bool AtCore;
        public bool Lurking;              // 지하 괴물: 걸어 다니지 않고 자기 굴을 지킨다
        public Wall AtWall;               // 성벽에 막혀 벽을 부수는 중이면 그 성벽
        public Tile Lair;
        public Encounter Encounter;
        public float Lunge;
        public float Lift;                // 전투 중 점프로 뜬 높이 (맵 단위)
    }

    /// <summary>
    /// 맵 위에서 벌어지는 교전 한 건. 내부에서는 전투 규칙(BattleSim)이 그대로 돌아가고,
    /// 전투의 칸은 맵의 자리와 1:1로 이어진다(칸 하나 = BattleCellWidth). 따로 전투 화면은 없다.
    /// </summary>
    public class Encounter
    {
        public BattleSim Sim;
        public float CenterX, Y;
        public int Level;
        public int EnemySide;     // 적이 서는 쪽 (-1 왼쪽, +1 오른쪽)
        public readonly List<Villager> Villagers = new List<Villager>();  // Sim.Allies와 같은 순서
        public readonly List<Raider> Raiders = new List<Raider>();        // Sim.Enemies와 같은 순서
        public float Spark;
        public bool Finished;
        public bool Won;          // 끝났을 때 주민 쪽이 이겼는지
        public bool InRuin;       // 유적 안의 교전 (맵에는 그리지 않고, 근처 유닛이 합류하지 않는다)
    }

    /// <summary>마을 전체의 진행: 시간, 주민, 밤의 습격, 땅 파기와 시설, 아이와 성장, 교전. 화면과 분리된 순수 C#이다.</summary>
    public partial class World
    {
        // 지형: 지상 한 줄과, 그 아래 Cols × Rows 칸의 땅
        public const float MapHalfWidth = 200f;
        public const float SurfaceY = 4.0f;
        public const float SurfaceLimit = 190f;
        public const int Cols = 50, Rows = 4;
        public const float TileWidth = 8f;
        public const float RowSpacing = 6.0f, RoomHeight = 4.0f, FirstFloorY = -0.8f;   // 굴 높이 4칸(64px): 키 3칸(48px) 캐릭터가 들어간다
        public const float WanderRange = 45f;       // 주민이 스스로 돌아다니는 범위 (신상 기준)
        // 주민의 걷는 속도 배율 (이동 속도 10 × 이 값 = 초당 칸 수). 게임 안의 '속도 조절' 창에서 바꿀 수 있어서 상수가 아니다
        public const float DefaultVillagerSpeedFactor = 0.1125f;
        public static float VillagerSpeedFactor = DefaultVillagerSpeedFactor;

        // 시간: 하루 24시간이 DaySeconds초. 밤은 20시부터 6시까지.
        public const float DaySeconds = 540f;       // 1배속에서 하루가 실제 9분
        public const float NightStart = 20f, NightEnd = 6f;
        public const float StartHour = 17f;

        // 습격
        public const float SpawnX = 197f;
        public const float SpawnGap = 4f;
        public const float MarchSpeedFactor = 0.35f;
        public const float ContactRange = 2.0f;     // 맵의 유닛은 폭 약 2칸(32px)이라 이만큼 다가오면 맞닿는다
        public const float JoinRange = 4.0f;
        public const float FightGap = 1.1f, FightSpacing = 1.6f;    // 교전 중 마주 선 간격 (중심에서 첫 줄까지, 같은 편끼리)
        public const float WallStandOff = 1.3f;     // 습격자가 성벽 가장자리에서 이만큼 떨어져 멈춘다
        // 밤 난이도: 낮의 행동과 상관없이 날마다 일정하게 오른다 (임시 수치)
        public const int WaveEvery = 2, WaveMax = 10;         // 적 수 = 일차 ÷ WaveEvery (첫날 밤은 없고, 이틀마다 한 마리씩 는다), 최대 WaveMax
        public const float WaveGrowth = 0.08f;                // 적 수가 WaveMax를 넘는 날부터 하루마다 체력·공격력 +8% (복리)
        public const float BattleCellWidth = 1.5f;            // 전투 칸 하나의 맵 크기 (가로세로 같다). 유닛의 몸 폭에 맞췄다: 유닛은 가로 1칸 × 세로 2칸
        public const float BattleSlide = 14f;                 // 맵의 유닛이 전투 칸 자리로 따라가는 빠르기 (합류할 때 순간이동하지 않게)
        public const float CoreMaxHp = 100f;
        public const float CoreDamagePerSecond = 1.5f;
        public const float CoreDawnRepair = 25f;

        // 땅 파기: 층(0부터)마다의 조건
        static readonly int[] DigSlots = { 2, 2, 3, 3 };          // 넣을 수 있는 인원
        static readonly int[] DigRequired = { 1, 1, 2, 2 };       // 최소 인원
        static readonly float[] DigDanger = { 0.25f, 0.45f, 0.65f, 0.8f };   // 지하 괴물이 숨어 있을 확률
        public static int SlotsFor(int row) { return DigSlots[row]; }
        public static int RequiredFor(int row) { return DigRequired[row]; }
        public static bool NeedsFront(int row) { return row >= 2; }           // 깊은 층은 앞줄(탱커)이 한 명 있어야 한다
        public static float DigSeconds(int row) { return 20f + 15f * row; }   // 한 명이 팔 때 걸리는 시간
        public static string DangerName(int row) { return row == 0 ? "낮음" : row == 1 ? "보통" : row == 2 ? "높음" : "매우 높음"; }

        // 자원과 성벽
        public static readonly string[] ResourceNames = { "나무", "돌", "철" };
        public static readonly float[] WallBaseHp = { 300f, 600f, 1000f };    // 재료별 기본 내구
        static readonly float[] VeinIronChance = { 0.2f, 0.35f, 0.5f, 0.65f }; // 층별로 철 광맥이 묻혀 있을 확률
        public const float VeinStoneChance = 0.25f;
        public const int GatherSlots = 2;
        public const float GatherSeconds = 3f;      // 한 명이 자원 1을 캐는 시간
        public const float RegenSeconds = 15f;      // 자원 1이 다시 차는 시간
        public const int WallCost = 10;             // 성벽 하나에 드는 자원
        public const int WallPieces = 8;            // 성벽 하나에 쌓는 줄 수 (키 약 80px, 캐릭터의 1.7배)
        public const float WallRowSeconds = 2.5f;   // 한 줄을 쌓는 시간
        public const int WallCols = 10;             // 성벽의 가로 벽돌 수
        public const int WallRows = 14;             // 맵에 그려지는 성벽 그림의 높이 (벽돌 줄)
        public const float WallHalfWidth = 3.125f;  // 벽돌 한 칸 10px × 가로 10칸 = 100px
        public const float VolleyRange = 12f;       // 뒷줄 주민이 성벽 너머로 쏘는 거리
        public const float ShotSpeed = 14f;
        public static readonly float[] WallSites = { -96f, -52f, 52f, 96f };

        // 유적 (임시 규칙)
        public const int HuntMax = 3;              // 토벌대 인원
        public const float BuildRange = 90f;       // 지상 시설을 지을 수 있는 범위 (신상 기준)
        // 처음부터 있는 건물은 가운데의 신상(플레이어의 상) 하나뿐이다. 지상 시설은 이 자리와 겹칠 수 없다.
        public static readonly string[] FixedNames = { "신상" };
        public static readonly float[] FixedX = { 0f };
        public static readonly float[] FixedHalfWidth = { 1.6f };     // 신상 그림 47px의 절반쯤
        // 이주민 (임시): 결혼·출생이 생기기 전까지, 숙소에 빈 침대가 있으면 며칠마다 새 주민이 찾아온다
        public const int ImmigrantEvery = 2;
        static readonly string[] ImmigrantNames = { "브란", "미라", "카이", "토비", "루나", "세라", "오웬", "니나", "루카", "엘라", "테오", "하린", "도윤", "이브", "펠릭스", "로사" };
        public const int RuinEntranceEvery = 5;    // 이 일차마다(5, 10, ...) 새벽에 입구 타일이 하나 생긴다
        public const int ExpeditionMin = 1, ExpeditionMax = 3;

        public int Day = 1;
        public float Hour = StartHour;
        public float CoreHp = CoreMaxHp;
        public bool Fallen;                          // 신상이 무너짐
        public int PendingSpawns;

        public readonly Tile[,] Tiles = new Tile[Cols, Rows];
        public readonly List<Villager> Villagers = new List<Villager>();
        public readonly List<Raider> Raiders = new List<Raider>();
        public readonly List<Encounter> Encounters = new List<Encounter>();
        public readonly List<Job> Jobs = new List<Job>();
        public readonly int[] Stock = new int[3];                 // 창고 재고 (나무, 돌, 철)
        public readonly List<ResourceNode> Nodes = new List<ResourceNode>();
        public readonly List<Wall> Walls = new List<Wall>();
        public readonly List<MapShot> Shots = new List<MapShot>();
        public readonly List<Relic> Relics = new List<Relic>();      // 창고의 유물 목록
        public readonly List<Facility> Buildings = new List<Facility>();   // 플레이어가 지은 시설 (숙소, 훈련장, 학교, 교회)
        public readonly int[] Items = new int[People.Classes.Length];     // 창고의 직업 아이템 (People.Classes 순서)
        public readonly List<string> Notices = new List<string>();        // 화면에 띄울 알림 (화면이 꺼내 간다)

        // 새벽 문구: 6시에 시간을 멈추고 고르기를 기다린다. 고른 결과가 그날 들어가는 유적의 종류 확률이 된다.
        public bool AwaitingOmen;

        // 외형 정하기: 새 게임의 첫 주민과 태어난 아이는 플레이어가 외형(지금은 피부색)을 정한다.
        // 줄에 누가 있는 동안은 시간이 멈추고, 화면이 한 명씩 보여 주고 ConfirmLook으로 넘긴다. 저장하지 않는다.
        public readonly List<Villager> LookQueue = new List<Villager>();
        public bool AwaitingLook { get { return LookQueue.Count > 0; } }
        public int[] OmenOffer = new int[0];       // 오늘 나온 문구 (RuinCatalog.Kinds 번호 5개)
        public int OmenPick = -1;                  // 고른 유적 (-1 = 고르지 않음)
        public float[] RuinOdds = RuinCatalog.EvenOdds();
        public Expedition Expedition;              // 유적에 간 탐험대 (한 번에 하나)

        readonly List<Tile> openTiles = new List<Tile>();
        readonly Random rng;
        readonly UnitDef[] enemyPool, cavePool;
        float spawnTimer;

        public World(int seed)
        {
            rng = new Random(seed);
            enemyPool = SampleUnits.EnemyPool();
            cavePool = SampleUnits.CaveMonsters();

            for (int c = 0; c < Cols; c++)
                for (int r = 0; r < Rows; r++)
                {
                    var t = new Tile();
                    t.Col = c; t.Row = r;
                    if (rng.NextDouble() < DigDanger[r]) t.Danger = Math.Min(BattleSim.MaxPerSide, 1 + rng.Next(r + 1));
                    if (rng.NextDouble() < VeinIronChance[r]) t.Vein = (int)ResourceType.Iron;
                    else if (rng.NextDouble() < VeinStoneChance) t.Vein = (int)ResourceType.Stone;
                    Tiles[c, r] = t;
                }

            // 지상 자원: 마을 바깥쪽에 나무와 바위가 흩어져 있다
            // (나무는 폭 4칸, 바위는 2칸 남짓. 마을 안쪽은 건물 사이 빈자리에 둔다: MapController의 건물 자리와 맞출 것)
            float[] trees = { -170f, -128f, -84f, -66f, -58f, -20.4f, 20f, 36f, 62f, 80f, 122f, 164f };
            float[] rocks = { -146f, -104f, -34.5f, 44f, 108f, 150f };
            for (int i = 0; i < trees.Length; i++) AddNode(ResourceType.Wood, trees[i], -1, 6);
            for (int i = 0; i < rocks.Length; i++) AddNode(ResourceType.Stone, rocks[i], -1, 5);

            for (int i = 0; i < WallSites.Length; i++)
            {
                var wall = new Wall();
                wall.X = WallSites[i];
                Walls.Add(wall);
            }

            // 처음에는 아무것도 지어져 있지 않다: 가운데의 신상과 주민 한 명뿐. 창고에 직업 아이템이 하나씩 있다 (임시)
            //                                       힘   지능  체력  민첩  강인함 정신력
            var first = AddVillager("아델", null, -1, new float[] { 130, 70, 140, 180, 120, 90 }, 0.95f, 0.75f, 0.45f);
            first.SpriteId = "unit_adel";
            first.PortraitId = "portrait_adel";
            LookQueue.Add(first);                        // 첫 주민의 외형은 플레이어가 정한다
            first.Rebuild();
            for (int i = 0; i < Items.Length; i++) Items[i] = 1;
            Notices.Add("신상 곁에 주민 한 명뿐입니다. 자원을 모아 숙소를 지으면 새 주민이 찾아옵니다.");
        }

        /// <summary>childAge가 0 이상이면 그 나이의 아이, -1이면 성인.</summary>
        Villager AddVillager(string name, string classId, int childAge, float[] stats, float r, float g, float b)
        {
            var v = new Villager();
            v.Name = name;
            v.Child = childAge >= 0;
            v.AgeDays = Math.Max(0, childAge);
            v.ClassId = v.Child ? null : classId;
            for (int i = 0; i < People.StatCount; i++) v.Stats[i] = stats[i];
            v.R = r; v.G = g; v.B = b;
            v.Rebuild();
            v.Hp = v.Def.MaxHp;
            v.X = 3f + 3f * Villagers.Count;
            v.Y = SurfaceY;
            v.Idle = 0.2f + (float)rng.NextDouble();
            Villagers.Add(v);
            return v;
        }

        Facility AddFacility(FacilityType type, int level, float x, Tile tile)
        {
            var f = new Facility();
            f.Type = type; f.Level = level; f.X = x; f.Tile = tile;
            Buildings.Add(f);
            return f;
        }

        void AddNode(ResourceType type, float x, int level, int max)
        {
            var n = new ResourceNode();
            n.Type = type; n.X = x; n.Level = level; n.Max = max; n.Amount = max;
            Nodes.Add(n);
        }

        // ───────── 지형 계산 ─────────

        public static float LevelY(int level) { return level < 0 ? SurfaceY : FirstFloorY - RowSpacing * level; }
        public static float TileLeft(int col) { return -MapHalfWidth + TileWidth * col; }
        public static float TileCenter(int col) { return TileLeft(col) + TileWidth / 2f; }

        public static int ColAt(float x)
        {
            int c = (int)Math.Floor((x + MapHalfWidth) / TileWidth);
            return c < 0 ? 0 : c >= Cols ? Cols - 1 : c;
        }

        /// <summary>세로 위치가 어느 층에 해당하는지. 지상이면 -1.</summary>
        public static int LevelAt(float y)
        {
            float top = FirstFloorY + RoomHeight + (RowSpacing - RoomHeight) / 2f;   // 지하 1층 칸의 위쪽 경계
            if (y >= SurfaceY - 0.4f) return -1;                  // 지표면 바로 아래까지는 지상으로 친다
            int row = (int)Math.Floor((top - y) / RowSpacing);
            return row >= Rows ? Rows - 1 : row;
        }

        public Tile TileAt(float x, float y)
        {
            int level = LevelAt(y);
            return level < 0 ? null : Tiles[ColAt(x), level];
        }

        bool Passable(int col, int level)
        {
            return level < 0 || Usable(Tiles[col, level]);
        }

        /// <summary>열려 있고 괴물이 남아 있지 않은 땅 (주민이 다니고, 시설을 지을 수 있다).</summary>
        public bool Usable(Tile t) { return t.State == TileState.Open && !Infested(t); }

        /// <summary>판 땅에 숨어 있던 괴물이 아직 남아 있다 (길드의 토벌 의뢰로 물리친다).</summary>
        public bool Infested(Tile t)
        {
            for (int i = 0; i < Raiders.Count; i++) if (Raiders[i].Lair == t) return true;
            return false;
        }

        /// <summary>괴물이 남아 있는 칸의 괴물 목록.</summary>
        public List<Raider> LairOf(Tile t)
        {
            var list = new List<Raider>();
            for (int i = 0; i < Raiders.Count; i++) if (Raiders[i].Lair == t) list.Add(Raiders[i]);
            return list;
        }

        public bool IsNight { get { return Hour >= NightStart || Hour < NightEnd; } }

        /// <summary>지상을 걸어오는 습격자 수 (숨어 있는 지하 괴물은 세지 않는다).</summary>
        public int SurfaceRaiders
        {
            get
            {
                int n = 0;
                for (int i = 0; i < Raiders.Count; i++) if (!Raiders[i].Lurking) n++;
                return n;
            }
        }

        /// <summary>적도 교전도 없어서 시간을 빨리 돌려도 되는 상태.</summary>
        public bool Calm { get { return SurfaceRaiders == 0 && Encounters.Count == 0 && PendingSpawns == 0; } }

        /// <summary>0 = 한낮, 1 = 한밤. 해 질 녘과 새벽에 서서히 바뀐다.</summary>
        public float Darkness
        {
            get
            {
                if (Hour >= 18f && Hour < 20f) return (Hour - 18f) / 2f;
                if (Hour >= 5f && Hour < 7f) return 1f - (Hour - 5f) / 2f;
                return Hour >= 20f || Hour < 5f ? 1f : 0f;
            }
        }

        public void Update(float dt)
        {
            if (Fallen || AwaitingOmen || AwaitingLook) return;   // 새벽 문구나 새 주민의 외형을 고를 때까지 시간이 멈춘다
            StepClock(dt);
            if (AwaitingOmen) return;                    // 방금 새벽이 됐다: 문구를 고른 뒤에 나머지를 진행한다
            StepSpawns(dt);
            for (int i = 0; i < Villagers.Count; i++) StepVillager(Villagers[i], dt);
            for (int i = 0; i < Raiders.Count; i++) StepRaider(Raiders[i], dt);
            FindContacts();
            StepCombatClock(dt);
            for (int i = Encounters.Count - 1; i >= 0; i--) StepEncounter(Encounters[i], dt);
            for (int i = Jobs.Count - 1; i >= 0; i--)
            {
                var job = Jobs[i];
                if (job is DigJob) StepJob((DigJob)job, dt);
                else if (job is GatherJob) StepGather((GatherJob)job, dt);
                else if (job is Expedition) StepExpedition((Expedition)job, dt);
                else if (job is StudyJob) StepStudy((StudyJob)job, dt);
                else if (job is HuntJob) StepHunt((HuntJob)job, dt);
                else StepBuild((BuildJob)job, dt);
            }
            StepNodes(dt);
            StepVolleys(dt);
        }

        // ───────── 시간과 습격 ─────────

        void StepClock(float dt)
        {
            float prev = Hour;
            Hour += dt * 24f / DaySeconds;
            if (prev < NightStart && Hour >= NightStart) StartWave();
            if (Hour >= 24f) Hour -= 24f;
            if (prev < NightEnd && Hour >= NightEnd) Dawn();
        }

        void StartWave()
        {
            PendingSpawns = WaveSize(Day);
            spawnTimer = 0f;
        }

        /// <summary>그날 밤에 오는 적 수.</summary>
        public static int WaveSize(int day) { return Math.Min(day / WaveEvery, WaveMax); }

        /// <summary>그날 밤 적의 체력·공격력 배율. 적 수가 최대를 넘는 날부터 8%씩 오른다.</summary>
        public static float WaveStrength(int day)
        {
            int over = day / WaveEvery - WaveMax;
            return over > 0 ? (float)Math.Pow(1f + WaveGrowth, over) : 1f;
        }

        void Dawn()
        {
            Day++;
            CoreHp = Math.Min(CoreMaxHp, CoreHp + CoreDawnRepair);   // 아침마다 신상을 조금 고친다
            for (int i = 0; i < Villagers.Count; i++)
            {
                var v = Villagers[i];
                v.HasOrder = false;
                GrowOlder(v);
                if (v.Sheltered || v.GoingHome) WakeUp(v);
                if (v.Encounter != null || v.InRuin) continue;   // 유적 안의 탐험대는 회복하지 않는다 (임시)
                v.Hp = v.Def.MaxHp;
                v.Downed = false;
            }
            if (Day % RuinEntranceEvery == 0) SpawnRuinEntrance();
            if (Day % ImmigrantEvery == 0) TryImmigrant();

            // 새벽 문구: 유적 종류 중 5종이 나오고, 고를 때까지 시간이 멈춘다
            OmenOffer = RuinCatalog.DrawOffer(rng);
            OmenPick = -1;
            RuinOdds = RuinCatalog.Odds(OmenOffer, -1);
            AwaitingOmen = true;
        }

        /// <summary>새벽 문구 고르기. kind는 RuinCatalog.Kinds 번호, -1이면 고르지 않음.</summary>
        public void ChooseOmen(int kind)
        {
            if (!AwaitingOmen) return;
            if (kind >= 0 && Array.IndexOf(OmenOffer, kind) < 0) kind = -1;
            OmenPick = kind;
            RuinOdds = RuinCatalog.Odds(OmenOffer, kind);
            AwaitingOmen = false;
        }

        void StepSpawns(float dt)
        {
            if (PendingSpawns <= 0) return;
            spawnTimer -= dt;
            if (spawnTimer > 0f) return;
            spawnTimer = SpawnGap;
            PendingSpawns--;
            var r = new Raider();
            float strength = WaveStrength(Day);
            r.Def = enemyPool[rng.Next(enemyPool.Length)].Scaled(strength, strength);
            r.Hp = r.Def.MaxHp;
            r.X = rng.Next(2) == 0 ? -SpawnX : SpawnX;   // 맵의 양쪽 끝에서 나타난다
            r.Y = SurfaceY;
            Raiders.Add(r);
        }

        // ───────── 주민: 이동과 길 찾기 ─────────

        public static bool Grounded(Villager v) { return Math.Abs(v.Y - LevelY(v.Level)) < 0.001f; }
        public static bool OnSurface(Villager v) { return v.Level < 0 && Grounded(v); }

        /// <summary>지금 옮길 수 있는 상태인지 (교전 중, 쓰러짐, 일하는 중, 숙소에 있으면 안 된다).</summary>
        public static bool Movable(Villager v) { return v.Encounter == null && !v.Downed && v.Job == null && !v.Sheltered && !v.GoingHome; }

        /// <summary>플레이어의 이동 지시. 갈 수 없는 곳(흙 속, 이어지지 않은 굴)이면 false.</summary>
        public bool Order(Villager v, float x, float y)
        {
            if (!Movable(v)) return false;
            if (!SetDestination(v, LevelAt(y), x)) return false;
            v.HasOrder = true;
            return true;
        }

        /// <summary>그 자리가 주민이 설 수 있는 곳인지 (끌어다 놓을 때 표시용).</summary>
        public bool CanStandAt(float x, float y)
        {
            int level = LevelAt(y);
            return Math.Abs(x) <= MapHalfWidth && Passable(ColAt(x), level);
        }

        bool SetDestination(Villager v, int level, float x)
        {
            x = Math.Max(-SurfaceLimit, Math.Min(SurfaceLimit, x));
            int col = ColAt(x);
            if (!Passable(col, level)) return false;

            // 사다리를 타는 중이면 타던 구간은 마저 간 뒤 새 길로 간다
            float fromX = v.X; int fromLevel = v.Level;
            bool midClimb = !Grounded(v) && v.Path.Count > 0;
            Waypoint keep = midClimb ? v.Path[0] : new Waypoint();
            if (midClimb) { fromX = keep.X; fromLevel = keep.Level; }

            var route = FindRoute(ColAt(fromX), fromLevel, col, level);
            if (route == null) return false;
            v.Path.Clear();
            if (midClimb) v.Path.Add(keep);
            for (int i = 0; i + 1 < route.Count; i++)
            {
                int aLevel = route[i] / Cols - 1, bLevel = route[i + 1] / Cols - 1;
                if (aLevel == bLevel) continue;                 // 같은 층은 곧장 걸어간다
                float ladderX = TileCenter(route[i] % Cols);
                AddWaypoint(v, ladderX, aLevel);
                AddWaypoint(v, ladderX, bLevel);
            }
            AddWaypoint(v, x, level);
            return true;
        }

        static void AddWaypoint(Villager v, float x, int level)
        {
            var w = new Waypoint();
            w.X = x; w.Y = LevelY(level); w.Level = level;
            v.Path.Add(w);
        }

        /// <summary>칸 단위 최단 경로. 같은 층의 열린 칸끼리, 그리고 사다리로 위아래가 이어진다.</summary>
        List<int> FindRoute(int fromCol, int fromLevel, int toCol, int toLevel)
        {
            int total = Cols * (Rows + 1);
            int start = (fromLevel + 1) * Cols + fromCol, goal = (toLevel + 1) * Cols + toCol;
            var prev = new int[total];
            for (int i = 0; i < total; i++) prev[i] = -2;
            var queue = new Queue<int>();
            prev[start] = -1;
            queue.Enqueue(start);
            while (queue.Count > 0)
            {
                int node = queue.Dequeue();
                if (node == goal) break;
                int col = node % Cols, level = node / Cols - 1;
                if (col > 0 && Passable(col - 1, level)) Visit(node, node - 1, prev, queue);
                if (col < Cols - 1 && Passable(col + 1, level)) Visit(node, node + 1, prev, queue);
                if (level >= 0 && Tiles[col, level].LadderUp) Visit(node, node - Cols, prev, queue);
                if (level + 1 < Rows && Tiles[col, level + 1].State == TileState.Open && Tiles[col, level + 1].LadderUp)
                    Visit(node, node + Cols, prev, queue);
            }
            if (prev[goal] == -2) return null;
            var route = new List<int>();
            for (int n = goal; n != -1; n = prev[n]) route.Add(n);
            route.Reverse();
            return route;
        }

        static void Visit(int from, int to, int[] prev, Queue<int> queue)
        {
            if (prev[to] != -2) return;
            prev[to] = from;
            queue.Enqueue(to);
        }

        void StepVillager(Villager v, float dt)
        {
            if (v.Lunge > 0f) v.Lunge -= dt;
            if (v.Dirty && v.Encounter == null) v.Rebuild();     // 오른 능력치는 교전이 끝난 뒤에 반영한다
            if (v.Encounter != null || v.Downed || v.InRuin || v.Sheltered) return;

            // 아이는 밤이 되면 숙소로 들어간다
            if (v.Child && IsNight && !v.GoingHome) GoHome(v);

            if (v.Path.Count > 0)
            {
                var w = v.Path[0];
                bool climbing = Math.Abs(w.Y - v.Y) > 0.001f;
                if (climbing) v.Y = MoveTowards(v.Y, w.Y, v.Speed * 0.8f * dt);   // 사다리 오르내리기
                else v.X = MoveTowards(v.X, w.X, v.Speed * dt);
                if (Math.Abs(v.X - w.X) < 0.001f && Math.Abs(v.Y - w.Y) < 0.001f)
                {
                    v.X = w.X; v.Y = w.Y; v.Level = w.Level;
                    v.Path.RemoveAt(0);
                    if (v.Path.Count == 0 && v.GoingHome) { v.GoingHome = false; v.Sheltered = true; }
                }
                return;
            }
            if (v.GoingHome) { v.GoingHome = false; v.Sheltered = true; return; }

            if (v.Job != null || v.HasOrder) return;     // 일하는 중이거나 지시받은 자리에서 대기
            v.Idle -= dt;
            if (v.Idle > 0f) return;
            v.Idle = 0.6f + 2.2f * (float)rng.NextDouble();

            // 돌아다니기: 대체로 지상의 마을 근처, 가끔 열린 굴로 내려간다
            if (openTiles.Count > 0 && rng.NextDouble() < 0.4)
            {
                var t = openTiles[rng.Next(openTiles.Count)];
                float x = TileLeft(t.Col) + 1.2f + (TileWidth - 2.4f) * (float)rng.NextDouble();
                if (Usable(t) && Math.Abs(x) <= WanderRange * 2f && SetDestination(v, t.Row, x)) return;
            }
            SetDestination(v, -1, -WanderRange + 2f * WanderRange * (float)rng.NextDouble());
        }

        // ───────── 적 ─────────

        void StepRaider(Raider r, float dt)
        {
            if (r.Lunge > 0f) r.Lunge -= dt;
            if (r.Encounter != null || r.Lurking) { r.AtWall = null; return; }

            // 성벽이 앞을 막고 있으면 부숴야 지나갈 수 있다
            var wall = BlockingWall(r.X);
            float goal = 0f;
            if (wall != null) goal = wall.X + Math.Sign(r.X) * (WallHalfWidth + WallStandOff);
            r.AtWall = null;
            if (wall != null && Math.Abs(r.X - goal) < 0.01f)
            {
                r.AtWall = wall;
                r.Lunge = r.Lunge > 0f ? r.Lunge : 0.6f;       // 벽을 두드리는 동작
                wall.Hp -= r.Def.Attack / r.Def.AttackInterval * dt;
                if (wall.Hp <= 0f) ClearWall(wall);
                return;
            }
            if (wall != null || Math.Abs(r.X) > 0.6f)
            {
                r.AtCore = false;
                r.X = MoveTowards(r.X, goal, r.Def.MoveSpeed * MarchSpeedFactor * dt);
            }
            else
            {
                // 신상에 닿으면 신상을 부순다
                r.AtCore = true;
                CoreHp -= CoreDamagePerSecond * dt;
                if (CoreHp <= 0f) { CoreHp = 0f; Fallen = true; }
            }
        }

        /// <summary>적의 앞길(신상 쪽)을 막고 있는 가장 가까운 성벽.</summary>
        Wall BlockingWall(float x)
        {
            Wall best = null;
            for (int i = 0; i < Walls.Count; i++)
            {
                var w = Walls[i];
                if (w.State != WallState.Built) continue;
                if (Math.Sign(w.X) != Math.Sign(x) || Math.Abs(w.X) >= Math.Abs(x)) continue;
                if (best == null || Math.Abs(w.X) > Math.Abs(best.X)) best = w;
            }
            return best;
        }

        /// <summary>두 지점 사이에 서 있는 성벽이 있는지. 주민은 성벽을 지나다니지만, 싸움은 성벽 너머로 번지지 않는다.</summary>
        public bool WallBetween(float x1, float x2)
        {
            float lo = Math.Min(x1, x2), hi = Math.Max(x1, x2);
            for (int i = 0; i < Walls.Count; i++)
                if (Walls[i].State == WallState.Built && Walls[i].X > lo && Walls[i].X < hi) return true;
            return false;
        }

        void ClearWall(Wall w)
        {
            w.State = WallState.Empty;
            w.Hp = 0f; w.MaxHp = 0f; w.Cells = null; w.Job = null;
            w.Version++;
        }

        // ───────── 일 맡기기 공통 ─────────

        /// <summary>인원수와 보낼 수 있는 상태인지만 보는 기본 검사.</summary>
        static string CheckWorkers(IList<Villager> party, int min, int max)
        {
            if (party.Count < min) return "최소 " + min + "명이 필요합니다";
            if (party.Count > max) return "슬롯보다 많습니다";
            for (int i = 0; i < party.Count; i++)
            {
                if (party[i].Child) return party[i].Name + "은(는) 아이라서 일할 수 없습니다";
                if (!Movable(party[i])) return party[i].Name + "은(는) 지금 보낼 수 없습니다";
            }
            return null;
        }

        static bool AtWork(Villager v) { return !v.Downed && v.Encounter == null && v.Path.Count == 0; }

        /// <summary>작업 속도 배율: 기준 능력치 100에서 1당 0.3%씩. 최소 0.3배.</summary>
        static float WorkSpeed(Villager v, Stat s)
        {
            return Math.Max(0.3f, 1f + People.WorkPerPoint * (v.StatValue(s) - 100));
        }

        /// <summary>일꾼들을 일할 자리로 보낸다. 길이 없는 주민은 빠진다.</summary>
        void SendWorkers(Job job, IList<Villager> party, int level, float x, float spacing)
        {
            for (int i = 0; i < party.Count; i++)
            {
                var v = party[i];
                if (!SetDestination(v, level, x + (i - (party.Count - 1) / 2f) * spacing)) continue;
                v.Job = job; v.HasOrder = false;
                job.Workers.Add(v);
            }
        }

        static int WorkingCount(Job job)
        {
            int n = 0;
            for (int i = 0; i < job.Workers.Count; i++)
            {
                var v = job.Workers[i];
                if (!v.Downed && v.Encounter == null && v.Path.Count == 0) n++;
            }
            return n;
        }

        void Release(Job job)
        {
            if (job is StudyJob) ((StudyJob)job).Facility.Job = null;
            for (int i = 0; i < job.Workers.Count; i++) { job.Workers[i].Job = null; job.Workers[i].Idle = 2f; }
            Jobs.Remove(job);
        }

        /// <summary>맡긴 일을 그만둔다.</summary>
        public void CancelJob(Job job)
        {
            if (job is DigJob) { CancelDig((DigJob)job); return; }
            if (job is StudyJob) { Release(job); return; }
            if (job is HuntJob)
            {
                var h = (HuntJob)job;
                if (h.Fight != null) return;                     // 싸우는 중에는 그만둘 수 없다
                h.Tile.Hunt = null;
                Release(job);
                return;
            }
            if (job is Expedition)
            {
                var x = (Expedition)job;
                if (x.Inside || Expedition != x) return;          // 유적 안에서는 그만둘 수 없다 (유물을 얻고 입구에서 나가기)
                for (int i = 0; i < x.Workers.Count; i++) x.Workers[i].Path.Clear();   // 입구로 가던 걸음을 멈춘다
                Expedition = null;
                Release(job);
                return;
            }
            if (job is GatherJob)
            {
                var g = (GatherJob)job;
                if (g.Node.Job == g) g.Node.Job = null;
            }
            else
            {
                var b = (BuildJob)job;
                if (b.Wall.Job != b) return;
                Stock[(int)b.Wall.Material] += WallCost;      // 쌓다 만 성벽의 자원은 돌려받는다
                ClearWall(b.Wall);
            }
            Release(job);
        }

        // ───────── 자원 수집 ─────────

        public string CheckGather(ResourceNode node, IList<Villager> party)
        {
            if (node.Job != null) return "이미 캐는 중입니다";
            if (node.Amount <= 0) return "다 캐서 다시 차기를 기다려야 합니다";
            return CheckWorkers(party, 1, GatherSlots);
        }

        public GatherJob StartGather(ResourceNode node, IList<Villager> party)
        {
            if (CheckGather(node, party) != null) return null;
            var job = new GatherJob();
            job.Node = node;
            SendWorkers(job, party, node.Level, node.X, 1.6f);
            if (job.Workers.Count == 0) return null;
            node.Job = job;
            Jobs.Add(job);
            return job;
        }

        void StepGather(GatherJob job, float dt)
        {
            var node = job.Node;
            for (int i = 0; i < job.Workers.Count; i++)
            {
                var v = job.Workers[i];
                if (!AtWork(v)) continue;
                job.Progress += WorkSpeed(v, Stat.Agility) * dt;          // 민첩할수록 빨리 캔다
                Grow(v, Activity.Gather, dt);
            }
            while (job.Progress >= GatherSeconds && node.Amount > 0)
            {
                job.Progress -= GatherSeconds;
                node.Amount--;
                Stock[(int)node.Type]++;                       // 캔 자원은 바로 창고로 들어간다
            }
            bool anyAble = false;
            for (int i = 0; i < job.Workers.Count; i++) if (!job.Workers[i].Downed) anyAble = true;
            if (node.Amount <= 0 || !anyAble) { node.Job = null; Release(job); }
        }

        void StepNodes(float dt)
        {
            for (int i = 0; i < Nodes.Count; i++)
            {
                var n = Nodes[i];
                if (n.Amount >= n.Max || n.Job != null) { n.Regen = 0f; continue; }
                n.Regen += dt;
                if (n.Regen >= RegenSeconds) { n.Regen = 0f; n.Amount++; }   // 자원은 시간이 지나면 다시 찬다
            }
        }

        // ───────── 성벽 쌓기 ─────────

        public string CheckBuild(Wall wall, ResourceType material, IList<Villager> party)
        {
            if (wall.State != WallState.Empty) return "이미 성벽이 있습니다";
            if (Stock[(int)material] < WallCost) return ResourceNames[(int)material] + "이(가) " + WallCost + "개 필요합니다";
            return CheckWorkers(party, 1, 1);
        }

        public BuildJob StartBuild(Wall wall, ResourceType material, IList<Villager> party)
        {
            if (CheckBuild(wall, material, party) != null) return null;
            var job = new BuildJob();
            job.Wall = wall;
            SendWorkers(job, party, -1, wall.X - Math.Sign(wall.X) * (WallHalfWidth + 1.3f), 0f);   // 성벽 안쪽에 서서 쌓는다
            if (job.Workers.Count == 0) return null;
            Stock[(int)material] -= WallCost;
            wall.Cells = new int[WallCols, WallRows];
            wall.State = WallState.Building;
            wall.Material = material;
            wall.Job = job;
            Jobs.Add(job);
            return job;
        }

        /// <summary>일꾼이 자리에 있는 동안 한 줄씩 올라간다. 다 쌓으면 재료의 기본 내구를 그대로 가진다.</summary>
        void StepBuild(BuildJob job, float dt)
        {
            var builder = job.Workers[0];
            if (builder.Downed) { CancelJob(job); return; }
            if (WorkingCount(job) == 0) return;

            if (AtWork(builder))
            {
                job.Timer += WorkSpeed(builder, Stat.Toughness) * dt;     // 강인할수록 빨리 쌓는다
                Grow(builder, Activity.Build, dt);
            }
            if (job.Timer < WallRowSeconds) return;
            job.Timer = 0f;
            var wall = job.Wall;
            for (int x = 0; x < WallCols; x++) wall.Cells[x, job.Placed] = 1 + rng.Next(2);   // 벽돌마다 색을 살짝 다르게
            job.Placed++;
            wall.Version++;
            if (job.Placed < WallPieces) return;

            wall.MaxHp = WallBaseHp[(int)wall.Material];
            wall.Hp = wall.MaxHp;
            wall.State = WallState.Built;
            wall.Job = null;
            wall.Version++;
            Release(job);
        }

        /// <summary>성벽을 허문다 (다시 쌓으려면 자원이 또 든다).</summary>
        public void Demolish(Wall wall)
        {
            if (wall.State == WallState.Built) ClearWall(wall);
        }

        // ───────── 성벽 너머 지원 사격 ─────────

        /// <summary>뒷줄 주민은 성벽 뒤에 선 채로, 성벽 바깥의 적을 쏜다.</summary>
        void StepVolleys(float dt)
        {
            for (int i = 0; i < Villagers.Count; i++)
            {
                var v = Villagers[i];
                if (!v.Def.Ranged || v.Encounter != null || v.Downed || v.Job != null || !OnSurface(v)) continue;
                v.ShotTimer += dt;
                if (v.ShotTimer < v.Def.AttackInterval) continue;
                Raider target = null; float best = VolleyRange;
                for (int j = 0; j < Raiders.Count; j++)
                {
                    var r = Raiders[j];
                    if (r.Lurking || r.Level >= 0) continue;
                    float d = Math.Abs(r.X - v.X);
                    if (d <= best && WallBetween(v.X, r.X)) { best = d; target = r; }
                }
                if (target == null) { v.ShotTimer = v.Def.AttackInterval; continue; }
                v.ShotTimer = 0f;
                v.Lunge = 0.15f;
                var shot = new MapShot();
                shot.X = v.X; shot.Y = SurfaceY + 1.5f; shot.Target = target; shot.Damage = v.Def.Attack;
                Shots.Add(shot);
            }

            for (int i = Shots.Count - 1; i >= 0; i--)
            {
                var s = Shots[i];
                if (!Raiders.Contains(s.Target)) { Shots.RemoveAt(i); continue; }
                float step = ShotSpeed * dt;
                if (Math.Abs(s.Target.X - s.X) <= step + 0.2f)
                {
                    Shots.RemoveAt(i);
                    DamageRaider(s.Target, s.Damage);
                }
                else s.X = MoveTowards(s.X, s.Target.X, step);
            }
        }

        void DamageRaider(Raider r, float damage)
        {
            damage = damage * 100f / (100f + r.Def.Defense);
            if (r.Encounter != null)
            {
                // 교전 중인 적이면 그 전투 안에서 피해를 준다
                int idx = r.Encounter.Raiders.IndexOf(r);
                if (idx >= 0) r.Encounter.Sim.Enemies[idx].TakeDamage(damage);
                return;
            }
            r.Hp -= damage;
            if (r.Hp <= 0f) Raiders.Remove(r);
        }

        // ───────── 땅 파기 (지형 수정 모드) ─────────

        /// <summary>닿을 수 있는 흙인지: 지하 1층은 지상에서 바로, 그 아래는 위나 옆 칸이 열려 있어야 한다 (괴물이 남은 칸은 안 된다).</summary>
        public bool CanDig(Tile t)
        {
            if (t.State != TileState.Soil) return false;
            if (t.Row == 0) return true;
            if (Usable(Tiles[t.Col, t.Row - 1])) return true;
            return SideOpen(t, -1) || SideOpen(t, 1);
        }

        bool SideOpen(Tile t, int dir)
        {
            int c = t.Col + dir;
            return c >= 0 && c < Cols && Usable(Tiles[c, t.Row]);
        }

        /// <summary>슬롯에 넣은 인원이 조건에 맞는지. 맞으면 null, 아니면 이유.</summary>
        public string CheckParty(Tile t, IList<Villager> party)
        {
            if (!CanDig(t)) return "아직 닿을 수 없는 땅입니다";
            string problem = CheckWorkers(party, RequiredFor(t.Row), SlotsFor(t.Row));
            if (problem != null) return problem;
            bool front = false;
            for (int i = 0; i < party.Count; i++) if (party[i].Def.Role == Role.Front) front = true;
            if (NeedsFront(t.Row) && !front) return "앞줄(탱커)이 한 명 필요합니다";
            return null;
        }

        public DigJob StartDig(Tile t, IList<Villager> party)
        {
            if (CheckParty(t, party) != null) return null;
            var job = new DigJob();
            job.Tile = t;
            job.Required = DigSeconds(t.Row);

            // 서서 파는 자리: 옆 칸이 열려 있으면 옆에서, 아니면 위에서 파 내려간다
            if (SideOpen(t, -1)) { job.EntryLevel = t.Row; job.EntryX = TileLeft(t.Col) - 1.2f; }
            else if (SideOpen(t, 1)) { job.EntryLevel = t.Row; job.EntryX = TileLeft(t.Col) + TileWidth + 1.2f; }
            else { job.EntryLevel = t.Row - 1; job.EntryX = TileCenter(t.Col); job.FromAbove = true; }

            for (int i = 0; i < party.Count; i++)
            {
                var v = party[i];
                float spot = job.EntryX + (job.FromAbove ? (i - (party.Count - 1) / 2f) * 1.4f : (job.EntryX < TileCenter(t.Col) ? -1.4f * i : 1.4f * i));
                if (!SetDestination(v, job.EntryLevel, spot)) continue;    // 길이 없는 주민은 빠진다
                v.Job = job; v.HasOrder = false;
                job.Workers.Add(v);
            }
            if (job.Workers.Count == 0) return null;
            t.State = TileState.Digging;
            t.Job = job;
            Jobs.Add(job);
            return job;
        }

        /// <summary>땅 파기를 그만둔다. 진행한 만큼은 사라진다.</summary>
        public void CancelDig(DigJob job)
        {
            if (job.Tile.Job != job) return;
            job.Tile.State = TileState.Soil;
            job.Tile.Job = null;
            Release(job);
        }

        void StepJob(DigJob job, float dt)
        {
            bool anyAble = false;
            for (int i = 0; i < job.Workers.Count; i++)
            {
                var v = job.Workers[i];
                if (!v.Downed) anyAble = true;
                if (!AtWork(v)) continue;
                job.Progress += WorkSpeed(v, Stat.Strength) * dt;   // 힘이 셀수록 빨리 판다
                Grow(v, Activity.Dig, dt);
            }
            if (!anyAble) { CancelDig(job); return; }
            if (job.Progress >= job.Required) FinishDig(job);
        }

        /// <summary>다 판 땅이 열린다. 숨어 있던 괴물은 그 칸에 남고, 길드의 토벌 의뢰로 물리쳐야 그 칸을 쓸 수 있다.</summary>
        void FinishDig(DigJob job)
        {
            var t = job.Tile;
            t.State = TileState.Open;
            t.LadderUp = job.FromAbove;
            t.Job = null;
            openTiles.Add(t);
            if (t.Vein >= 0) AddNode((ResourceType)t.Vein, TileCenter(t.Col) + 2.2f, t.Row, 8);   // 묻혀 있던 광맥이 드러난다
            for (int i = 0; i < t.Danger; i++)
            {
                var r = new Raider();
                r.Def = cavePool[rng.Next(cavePool.Length)];
                r.Hp = r.Def.MaxHp;
                r.Lurking = true; r.Lair = t;
                r.Level = t.Row;
                r.X = LairX(t, i, t.Danger); r.Y = LevelY(t.Row);
                Raiders.Add(r);
            }
            if (t.Danger > 0) Notices.Add("지하 " + (t.Row + 1) + "층에서 괴물 " + t.Danger + "마리가 나왔습니다. 길드에서 토벌을 의뢰하세요.");
            t.Danger = 0;
            Release(job);
        }

        static float LairX(Tile t, int i, int count) { return TileCenter(t.Col) + (i - (count - 1) / 2f) * 1.8f; }

        // ───────── 길드: 토벌 의뢰 ─────────

        /// <summary>토벌대가 설 자리: 옆 칸이 열려 있으면 옆, 아니면 위(사다리가 있는 칸). 없으면 false.</summary>
        bool HuntEntry(Tile t, out int level, out float x)
        {
            level = t.Row; x = 0f;
            if (SideOpen(t, -1)) { x = TileLeft(t.Col) - 1.2f; return true; }
            if (SideOpen(t, 1)) { x = TileLeft(t.Col) + TileWidth + 1.2f; return true; }
            bool aboveOpen = t.Row == 0 || Usable(Tiles[t.Col, t.Row - 1]);
            if (t.LadderUp && aboveOpen) { level = t.Row - 1; x = TileCenter(t.Col); return true; }
            return false;
        }

        public string CheckHunt(Tile t, IList<Villager> party)
        {
            if (!HasGuild) return "길드가 없습니다 (지형 수정에서 지으세요)";
            if (!Infested(t)) return "남은 괴물이 없습니다";
            if (t.Hunt != null) return "이미 토벌대가 가고 있습니다";
            int level; float x;
            if (!HuntEntry(t, out level, out x)) return "토벌대가 설 자리가 없습니다 (옆이나 위의 땅이 열려 있어야 합니다)";
            return CheckWorkers(party, 1, HuntMax);
        }

        public HuntJob StartHunt(Tile t, IList<Villager> party)
        {
            if (CheckHunt(t, party) != null) return null;
            var job = new HuntJob();
            job.Tile = t;
            HuntEntry(t, out job.EntryLevel, out job.EntryX);
            int away = job.EntryLevel < t.Row ? 0 : (job.EntryX < TileCenter(t.Col) ? -1 : 1);   // 괴물 칸에서 멀어지는 쪽으로 줄을 선다
            for (int i = 0; i < party.Count; i++)
            {
                var v = party[i];
                float spot = away == 0 ? job.EntryX + (i - (party.Count - 1) / 2f) * 1.4f : job.EntryX + away * 1.4f * i;
                if (!SetDestination(v, job.EntryLevel, spot)) continue;
                v.Job = job; v.HasOrder = false;
                job.Workers.Add(v);
            }
            if (job.Workers.Count == 0) return null;
            t.Hunt = job;
            Jobs.Add(job);
            return job;
        }

        void StepHunt(HuntJob job, float dt)
        {
            var t = job.Tile;
            if (job.Fight != null)
            {
                if (!job.Fight.Finished) return;
                bool won = job.Fight.Won;
                job.Fight = null;
                ReturnToLair(t);
                if (!won || !Infested(t)) { t.Hunt = null; Release(job); }    // 다 물리쳤거나 졌다. 지면 괴물은 그 칸에 남는다
                if (won && !Infested(t)) Notices.Add("지하 " + (t.Row + 1) + "층의 괴물을 모두 물리쳤습니다.");
                return;                                          // 아직 남았으면 다음 걸음에 다시 싸운다
            }
            bool anyAble = false, present = false;
            for (int i = 0; i < job.Workers.Count; i++)
            {
                if (!job.Workers[i].Downed) anyAble = true;
                if (AtWork(job.Workers[i])) present = true;
            }
            if (!anyAble || !Infested(t)) { t.Hunt = null; Release(job); return; }
            if (present) BeginHuntFight(job);
        }

        void BeginHuntFight(HuntJob job)
        {
            var t = job.Tile;
            int side = job.EntryLevel < t.Row ? 1 : (job.EntryX < TileCenter(t.Col) ? 1 : -1);   // 괴물은 그 칸 쪽에 선다
            float y = LevelY(job.EntryLevel);
            var e = NewEncounter(job.EntryX + side * FightGap, y, job.EntryLevel, side);
            for (int i = 0; i < job.Workers.Count; i++)
                if (AtWork(job.Workers[i])) Join(e, job.Workers[i]);
            var lair = LairOf(t);
            for (int i = 0; i < lair.Count; i++)
            {
                var r = lair[i];
                if (r.Encounter != null) continue;
                r.Level = job.EntryLevel; r.Y = y;               // 위에서 내려다보는 토벌대에게는 사다리로 올라온다
                Join(e, r);
            }
            job.Fight = e;
        }

        /// <summary>싸움이 끝난 뒤 살아남은 괴물은 자기 칸으로 돌아간다.</summary>
        void ReturnToLair(Tile t)
        {
            var lair = LairOf(t);
            for (int i = 0; i < lair.Count; i++)
            {
                var r = lair[i];
                if (r.Encounter != null) continue;
                r.Level = t.Row; r.Y = LevelY(t.Row);
                r.X = LairX(t, i, lair.Count);
            }
        }

        // ───────── 시설 (지형 수정 모드) ─────────

        /// <summary>
        /// 시설을 지을 수 있는지. 마우스 위치(x, y)로 자리를 정한다: 지상이면 그 x에, 지하면 그 칸에.
        /// 지을 수 있으면 null, 아니면 이유. level·cx·tile에는 실제로 지을 자리가 들어간다.
        /// </summary>
        public string CheckPlace(FacilityType type, float x, float y, out int level, out float cx, out Tile tile)
        {
            var info = Facilities.Info(type);
            level = LevelAt(y);
            tile = null;
            cx = (float)Math.Round(x * 2f) / 2f;
            if (info.Unique)
            {
                for (int i = 0; i < Buildings.Count; i++) if (Buildings[i].Type == type) return info.Name + "은(는) 하나만 지을 수 있습니다";
                if (level >= 0) return info.Name + "은(는) 지상에만 지을 수 있습니다";
            }
            if (level < 0)
            {
                float half = info.Width / 2f;
                if (Math.Abs(cx) + half > BuildRange) return "신상에서 " + (int)BuildRange + "칸 안에만 지을 수 있습니다";
                for (int i = 0; i < FixedX.Length; i++)
                    if (Math.Abs(cx - FixedX[i]) < half + FixedHalfWidth[i]) return FixedNames[i] + "와(과) 겹칩니다";
                for (int i = 0; i < Walls.Count; i++)
                    if (Math.Abs(cx - Walls[i].X) < half + WallHalfWidth) return "성벽 자리와 겹칩니다";
                for (int i = 0; i < Buildings.Count; i++)
                {
                    var b = Buildings[i];
                    if (b.Level < 0 && Math.Abs(cx - b.X) < half + b.Info.Width / 2f) return b.Info.Name + "와(과) 겹칩니다";
                }
                for (int i = 0; i < Nodes.Count; i++)
                {
                    var n = Nodes[i];
                    float nh = n.Type == ResourceType.Wood ? 2f : 1.3f;
                    if (n.Level < 0 && Math.Abs(cx - n.X) < half + nh) return NodeLabel(n) + "와(과) 겹칩니다";
                }
            }
            else
            {
                tile = Tiles[ColAt(x), level];
                cx = TileCenter(tile.Col);
                if (tile.State != TileState.Open) return "판 땅에만 지을 수 있습니다";
                if (Infested(tile)) return "괴물이 남아 있습니다. 길드에서 토벌하세요";
                if (tile.RuinEntrance) return "유적 입구에는 지을 수 없습니다";
                for (int i = 0; i < Buildings.Count; i++) if (Buildings[i].Tile == tile) return "이미 시설이 있습니다";
            }
            for (int i = 0; i < info.Cost.Length; i++)
                if (Stock[i] < info.Cost[i]) return ResourceNames[i] + "이(가) " + info.Cost[i] + "개 필요합니다";
            return null;
        }

        static string NodeLabel(ResourceNode n) { return n.Type == ResourceType.Wood ? "나무" : "바위"; }

        public Facility PlaceFacility(FacilityType type, float x, float y)
        {
            int level; float cx; Tile tile;
            if (CheckPlace(type, x, y, out level, out cx, out tile) != null) return null;
            var info = Facilities.Info(type);
            for (int i = 0; i < info.Cost.Length; i++) Stock[i] -= info.Cost[i];
            return AddFacility(type, level, cx, tile);
        }

        /// <summary>시설을 허문다. 들인 자원의 절반을 돌려받는다.</summary>
        public void Demolish(Facility f)
        {
            if (!Buildings.Contains(f)) return;
            if (f.Job != null) CancelJob(f.Job);
            for (int i = 0; i < Villagers.Count; i++) if (Villagers[i].Home == f) Villagers[i].Home = null;
            var info = f.Info;
            for (int i = 0; i < info.Cost.Length; i++) Stock[i] += info.Cost[i] / 2;
            Buildings.Remove(f);
        }

        public Facility FacilityAt(float x, float y)
        {
            int level = LevelAt(y);
            for (int i = 0; i < Buildings.Count; i++)
            {
                var b = Buildings[i];
                if (b.Level != level) continue;
                float half = b.Level < 0 ? b.Info.Width / 2f : TileWidth / 2f;
                if (Math.Abs(x - b.X) <= half) return b;
            }
            return null;
        }

        /// <summary>숙소에 묵기로 한 인원.</summary>
        public int Residents(Facility f)
        {
            int n = 0;
            for (int i = 0; i < Villagers.Count; i++) if (Villagers[i].Home == f) n++;
            return n;
        }

        // ───────── 아이: 시설 일, 밤의 숙소, 자라기 ─────────

        public string CheckStudy(Facility f, Villager v)
        {
            if (f.Info.Work == null) return f.Info.Name + "에서는 아이가 일할 수 없습니다";
            if (!v.Child) return v.Name + "은(는) 성인입니다 (시설 일은 아이만 합니다)";
            if (!Movable(v)) return v.Name + "은(는) 지금 보낼 수 없습니다";
            if (f.Job != null && f.Job.Workers.Count >= f.Info.Slots) return "자리가 다 찼습니다";
            return null;
        }

        /// <summary>아이를 시설로 보낸다. 시설에 서 있는 동안 능력치가 자란다 (밤에는 숙소에서 쉰다).</summary>
        public bool AddStudent(Facility f, Villager v)
        {
            if (CheckStudy(f, v) != null) return false;
            var job = f.Job ?? new StudyJob { Facility = f };
            int i = job.Workers.Count;
            if (!SetDestination(v, f.Level, StudySpot(f, i))) return false;
            v.Job = job; v.HasOrder = false;
            job.Workers.Add(v);
            if (f.Job == null) { f.Job = job; Jobs.Add(job); }
            return true;
        }

        public void RemoveStudent(Facility f, Villager v)
        {
            var job = f.Job;
            if (job == null || !job.Workers.Remove(v)) return;
            v.Job = null; v.Idle = 1f;
            if (!v.GoingHome) v.Path.Clear();
            if (job.Workers.Count == 0) { f.Job = null; Jobs.Remove(job); }
        }

        static float StudySpot(Facility f, int i) { return f.X + (i - 0.5f) * 1.8f; }

        void StepStudy(StudyJob job, float dt)
        {
            if (IsNight) return;
            for (int i = 0; i < job.Workers.Count; i++)
            {
                var v = job.Workers[i];
                if (v.Sheltered || v.GoingHome || !AtWork(v)) continue;
                Grow(v, job.Facility.Info.Activity, dt);
            }
        }

        /// <summary>밤: 아이는 자기 숙소로 간다 (자리가 없으면 다른 숙소, 숙소가 하나도 없으면 신상).</summary>
        void GoHome(Villager v)
        {
            if (v.Home == null || !Buildings.Contains(v.Home) || Residents(v.Home) > v.Home.Info.Slots) v.Home = null;
            if (v.Home == null)
                for (int i = 0; i < Buildings.Count; i++)
                {
                    var b = Buildings[i];
                    if (b.Type == FacilityType.Lodging && Residents(b) < b.Info.Slots) { v.Home = b; break; }
                }
            bool ok = v.Home != null && SetDestination(v, v.Home.Level, v.Home.X + (float)(rng.NextDouble() - 0.5) * 2f);
            if (!ok) SetDestination(v, -1, 0f);
            v.GoingHome = true;
            v.HasOrder = false;
        }

        void WakeUp(Villager v)
        {
            v.Sheltered = false;
            v.GoingHome = false;
            v.Path.Clear();
            v.Idle = 0.5f + (float)rng.NextDouble();
            var job = v.Job as StudyJob;
            if (job != null) SetDestination(v, job.Facility.Level, StudySpot(job.Facility, job.Workers.IndexOf(v)));
        }

        /// <summary>숙소의 침대 수 (주민 수의 상한).</summary>
        public int Beds
        {
            get
            {
                int n = 0;
                for (int i = 0; i < Buildings.Count; i++) if (Buildings[i].Type == FacilityType.Lodging) n += Buildings[i].Info.Slots;
                return n;
            }
        }

        public bool HasGuild
        {
            get
            {
                for (int i = 0; i < Buildings.Count; i++) if (Buildings[i].Type == FacilityType.Guild) return true;
                return false;
            }
        }

        /// <summary>이주민 (임시): 침대가 남으면 성인이나 아이 한 명이 맵 가장자리에서 걸어 들어온다.</summary>
        void TryImmigrant()
        {
            if (Villagers.Count >= Beds) return;
            string name = null;
            for (int tries = 0; tries < 20 && name == null; tries++)
            {
                string pick = ImmigrantNames[rng.Next(ImmigrantNames.Length)];
                bool used = false;
                for (int i = 0; i < Villagers.Count; i++) if (Villagers[i].Name == pick) used = true;
                if (!used) name = pick;
            }
            if (name == null) name = "주민 " + (Villagers.Count + 1);
            bool child = rng.NextDouble() < 0.5;
            var stats = new float[People.StatCount];
            for (int i = 0; i < stats.Length; i++) stats[i] = child ? 50f : 60f + rng.Next(150);
            var v = AddVillager(name, null, child ? rng.Next(3) : -1, stats,
                0.35f + 0.6f * (float)rng.NextDouble(), 0.35f + 0.6f * (float)rng.NextDouble(), 0.35f + 0.6f * (float)rng.NextDouble());
            v.X = (rng.Next(2) == 0 ? -1f : 1f) * (WanderRange + 15f);
            Looks.SetSkin(v, rng.Next(Looks.NaturalCount));     // 이주민의 외형은 무작위
            Looks.SetEye(v, rng.Next(Looks.Eyes.Length));
            Notices.Add(name + "(" + (child ? "아이" : "성인") + ")이(가) 마을에 찾아왔습니다.");
        }

        /// <summary>VillagerSpeedFactor를 바꾼 뒤에 부른다: 모든 주민의 걷는 속도를 다시 계산한다.</summary>
        public void ApplyVillagerSpeed()
        {
            for (int i = 0; i < Villagers.Count; i++)
                if (Villagers[i].Def != null) Villagers[i].Speed = Villagers[i].Def.MoveSpeed * VillagerSpeedFactor;
        }

        /// <summary>외형을 다 정했다: 줄에서 빼고 시간을 다시 흐르게 한다.</summary>
        public void ConfirmLook(Villager v)
        {
            LookQueue.Remove(v);
        }

        /// <summary>
        /// 두 성인 사이에서 아이가 태어난다 (임시: 결혼·출생의 조건은 아직 없어서, 지금은 실험용 맵의 시험 버튼만 이 함수를 부른다).
        /// 아이의 능력치는 기본 50에 부모 평균이 100을 넘는 만큼의 10%를 더한다. 피부색은 부모의 중간색으로 두고, 플레이어가 고쳐 정한다.
        /// </summary>
        public Villager BirthChild(Villager a, Villager b)
        {
            if (a == null || b == null || a == b || a.Child || b.Child) return null;
            string name = null;
            for (int tries = 0; tries < 30 && name == null; tries++)
            {
                string pick = ImmigrantNames[rng.Next(ImmigrantNames.Length)];
                bool used = false;
                for (int i = 0; i < Villagers.Count; i++) if (Villagers[i].Name == pick) used = true;
                if (!used) name = pick;
            }
            if (name == null) name = "아이 " + (Villagers.Count + 1);
            var stats = new float[People.StatCount];
            for (int i = 0; i < stats.Length; i++) stats[i] = 50f + Math.Max(0f, ((a.Stats[i] + b.Stats[i]) / 2f - 100f) * 0.1f);
            var v = AddVillager(name, null, 0, stats, (a.R + b.R) / 2f, (a.G + b.G) / 2f, (a.B + b.B) / 2f);
            v.SkinR = (a.SkinR + b.SkinR) / 2f; v.SkinG = (a.SkinG + b.SkinG) / 2f; v.SkinB = (a.SkinB + b.SkinB) / 2f;
            var eyes = rng.Next(2) == 0 ? a : b;          // 눈 색은 부모 중 한 사람을 닮는다
            v.EyeR = eyes.EyeR; v.EyeG = eyes.EyeG; v.EyeB = eyes.EyeB;
            v.X = a.X; v.Y = a.Y; v.Level = a.Level;
            LookQueue.Add(v);
            Notices.Add(a.Name + "와(과) " + b.Name + " 사이에서 " + name + "이(가) 태어났습니다.");
            return v;
        }

        /// <summary>아침마다 하루씩 나이를 먹고, ChildDays일이 지나면 성인이 된다.</summary>
        void GrowOlder(Villager v)
        {
            if (!v.Child) return;
            v.AgeDays++;
            if (v.AgeDays < People.ChildDays) return;
            if (v.Job is StudyJob) RemoveStudent(((StudyJob)v.Job).Facility, v);
            v.Child = false;
            v.Rebuild();
            Notices.Add(v.Name + "이(가) 성인이 되었습니다. 이제 직업 아이템을 줄 수 있습니다.");
        }

        /// <summary>활동한 시간만큼 능력치가 자란다. 아이는 두 배. 성인이 직업을 가진 채 작업·전투를 하면 그 직업의 경험치도 쌓인다.</summary>
        void Grow(Villager v, Activity a, float dt)
        {
            float k = v.Child ? People.ChildGrowth : 1f;
            for (int s = 0; s < People.StatCount; s++) v.AddStat((Stat)s, People.Rate(a, (Stat)s) * k * dt);
            if (a == Activity.Combat) v.AddStat(People.AttackStat(v.Class), People.CombatMainRate * k * dt);
            bool work = a == Activity.Dig || a == Activity.Gather || a == Activity.Build || a == Activity.Combat;
            if (!v.Child && work) v.AddExp(v.ClassId, dt);
        }

        // ───────── 직업 아이템 ─────────

        public string CheckGiveItem(Villager v, int item)
        {
            if (v.Child) return "아이에게는 직업 아이템을 줄 수 없습니다";
            if (v.Encounter != null || v.InRuin) return "지금은 바꿀 수 없습니다";
            if (item < 0 || item >= Items.Length) return "없는 아이템입니다";
            if (v.ClassId == People.Classes[item].Id) return "이미 그 직업입니다";
            if (Items[item] <= 0) return People.Classes[item].Item + "이(가) 창고에 없습니다";
            return null;
        }

        /// <summary>직업 아이템을 준다. 들고 있던 아이템은 창고로 돌아온다. 직업 경험치는 직업마다 따로 남는다.</summary>
        public bool GiveItem(Villager v, int item)
        {
            if (CheckGiveItem(v, item) != null) return false;
            TakeItem(v);
            v.ClassId = People.Classes[item].Id;
            Items[item]--;
            v.Rebuild();
            return true;
        }

        /// <summary>직업 아이템을 거둔다 (무직이 된다).</summary>
        public bool TakeItem(Villager v)
        {
            if (v.ClassId == null || v.Encounter != null || v.InRuin) return false;
            int idx = People.ClassIndex(v.ClassId);
            if (idx >= 0) Items[idx]++;
            v.ClassId = null;
            v.Rebuild();
            return true;
        }

        // ───────── 유적 ─────────

        /// <summary>
        /// 유적 입구 타일을 하나 정한다: 이미 판 굴 옆의 (지금 팔 수 있는) 흙 중에서 무작위, 판 곳이 없으면 지하 1층에서.
        /// 입구도 일반 땅처럼 파야 열린다. 고를 흙이 없으면 null.
        /// </summary>
        public Tile SpawnRuinEntrance()
        {
            var near = new List<Tile>();
            var top = new List<Tile>();
            for (int c = 0; c < Cols; c++)
                for (int r = 0; r < Rows; r++)
                {
                    var t = Tiles[c, r];
                    if (t.State != TileState.Soil || t.RuinEntrance) continue;
                    if (Math.Abs(TileCenter(c)) > SurfaceLimit) continue;      // 맵 양 끝 칸은 주민이 닿지 못한다
                    if (r == 0) top.Add(t);
                    if (CanDig(t) && NextToOpen(t)) near.Add(t);
                }
            var pool = near.Count > 0 ? near : top;
            if (pool.Count == 0) return null;
            var pick = pool[rng.Next(pool.Count)];
            pick.RuinEntrance = true;
            pick.Danger = 0;                                  // 입구 칸에는 괴물이 숨어 있지 않다
            return pick;
        }

        bool NextToOpen(Tile t)
        {
            if (SideOpen(t, -1) || SideOpen(t, 1)) return true;
            if (t.Row > 0 && Tiles[t.Col, t.Row - 1].State == TileState.Open) return true;
            return t.Row + 1 < Rows && Tiles[t.Col, t.Row + 1].State == TileState.Open;
        }

        /// <summary>열린 유적 입구인지 (들어갈 수 있는 곳).</summary>
        public static bool IsOpenEntrance(Tile t) { return t != null && t.RuinEntrance && t.State == TileState.Open; }

        public string CheckExpedition(Tile t, IList<Villager> party)
        {
            if (!IsOpenEntrance(t)) return "입구를 먼저 파야 합니다";
            if (Expedition != null) return "이미 다른 탐험대가 유적에 있습니다";
            return CheckWorkers(party, ExpeditionMin, ExpeditionMax);
        }

        /// <summary>탐험대를 입구로 보낸다. 모두 도착하면 유적 안으로 들어간다.</summary>
        public Expedition StartExpedition(Tile t, IList<Villager> party)
        {
            if (CheckExpedition(t, party) != null) return null;
            var job = new Expedition();
            job.Entrance = t;
            SendWorkers(job, party, t.Row, TileCenter(t.Col), 1.4f);
            if (job.Workers.Count == 0) return null;
            Expedition = job;
            Jobs.Add(job);
            return job;
        }

        /// <summary>
        /// 유적 안의 다른 방으로 보낸다. 들어가 본 방, 또는 그와 이어진 이웃 방("?")만 고를 수 있다.
        /// 싸우는 중이거나 처음 가는 방으로 걷는 중이면 거부된다.
        /// </summary>
        public bool MoveExpedition(RuinRoom target)
        {
            var x = Expedition;
            if (x == null || !x.Inside || x.Fight != null || target == null) return false;
            if (x.Route.Count > 0)
            {
                // 걷던 한 칸은 마저 가고, 그다음부터 새 길로 간다 (그 칸이 처음 가는 방이면 바꿀 수 없다)
                var next = x.Route[0];
                if (!next.Visited) return false;
                var rest = target == next ? new List<RuinRoom>() : x.Ruin.Route(next, target);
                if (rest == null) return false;
                x.Route.RemoveRange(1, x.Route.Count - 1);
                x.Route.AddRange(rest);
                return true;
            }
            var route = x.Ruin.Route(x.Room, target);
            if (route == null) return false;
            x.Route.AddRange(route);
            x.Step = 0f;
            return true;
        }

        /// <summary>유물을 얻고 입구 방에 돌아와 있으면 나갈 수 있다.</summary>
        public bool CanLeaveRuin
        {
            get
            {
                var x = Expedition;
                return x != null && x.Inside && x.Relic != null && x.Fight == null && x.Route.Count == 0 && x.Room == x.Ruin.Entrance;
            }
        }

        /// <summary>나가기: 기지로 돌아오고, 입구 타일은 일반 열린 공간이 된다 (임시).</summary>
        public void LeaveRuin()
        {
            if (!CanLeaveRuin) return;
            var x = Expedition;
            x.Entrance.RuinEntrance = false;
            BringOut(x);
        }

        /// <summary>탐험대가 유적 밖 입구 타일로 나온다.</summary>
        void BringOut(Expedition x)
        {
            var t = x.Entrance;
            for (int i = 0; i < x.Workers.Count; i++)
            {
                var v = x.Workers[i];
                v.InRuin = false;
                v.Level = t.Row;
                v.Y = LevelY(t.Row);
                v.X = TileCenter(t.Col) + (i - (x.Workers.Count - 1) / 2f) * 1.4f;
                v.Path.Clear();
            }
            Expedition = null;
            Release(x);
        }

        /// <summary>탐험 한 걸음: 입구로 가는 중 → 들어가기 → 방 사이 이동 → 크리처 방의 교전.</summary>
        void StepExpedition(Expedition x, float dt)
        {
            if (!x.Inside)
            {
                // 가는 길에 쓰러진 주민은 빠진다
                for (int i = x.Workers.Count - 1; i >= 0; i--)
                    if (x.Workers[i].Downed) { x.Workers[i].Job = null; x.Workers[i].Path.Clear(); x.Workers.RemoveAt(i); }
                if (x.Workers.Count == 0) { Expedition = null; Release(x); return; }
                for (int i = 0; i < x.Workers.Count; i++)
                    if (x.Workers[i].Path.Count > 0 || x.Workers[i].Encounter != null) return;
                EnterRuin(x);
                return;
            }

            if (x.Fight != null)
            {
                if (!x.Fight.Finished) return;
                bool won = x.Fight.Won;
                x.Fight = null;
                if (!won) { BringOut(x); return; }               // 모두 쓰러짐: 입구로 실려 나온다. 입구는 남는다 (임시)
                x.Room.Cleared = true;
                x.Room.Creatures.Clear();
                if (x.Room.Type == RoomType.Relic)
                {
                    var info = x.Ruin.Info;
                    var relic = new Relic();
                    relic.Kind = x.Ruin.Kind;
                    relic.Name = info.Relics[rng.Next(info.Relics.Length)];
                    relic.Day = Day;
                    x.Relic = relic;
                    Relics.Add(relic);
                }
                return;
            }

            if (x.Route.Count == 0) return;
            float speed = float.MaxValue;                          // 가장 느린 사람에 맞춰 걷는다 (쓰러진 사람은 업고 간다)
            for (int i = 0; i < x.Workers.Count; i++) if (!x.Workers[i].Downed) speed = Math.Min(speed, x.Workers[i].Speed);
            if (speed == float.MaxValue) return;
            x.Step += dt * speed / TileWidth;
            if (x.Step < 1f) return;
            x.Step = 0f;
            x.Room = x.Route[0];
            x.Route.RemoveAt(0);
            x.Room.Visited = true;
            if (!x.Room.Cleared && x.Room.Creatures.Count > 0)
            {
                x.Route.Clear();
                BeginRuinFight(x);
            }
        }

        void EnterRuin(Expedition x)
        {
            x.Ruin = new Ruin(RuinCatalog.Roll(RuinOdds, rng), rng, cavePool);    // 그날의 문구 확률로 유적 종류를 정한다
            x.Room = x.Ruin.Entrance;
            x.Inside = true;
            for (int i = 0; i < x.Workers.Count; i++)
            {
                var v = x.Workers[i];
                v.InRuin = true;
                v.HasOrder = false;
                v.Path.Clear();
            }
        }

        /// <summary>크리처 방에 들어서면 맵의 교전과 같은 방식(Encounter, BattleSim)으로 싸운다.</summary>
        void BeginRuinFight(Expedition x)
        {
            var t = x.Entrance;
            var e = NewEncounter(TileCenter(t.Col), LevelY(t.Row), t.Row, 1);
            e.InRuin = true;
            e.Sim.FieldMin = 0; e.Sim.FieldMax = BattleConfig.FieldWidth - 1;   // 유적 안의 방은 필드 전체를 쓴다
            for (int i = 0; i < x.Workers.Count; i++)
                if (!x.Workers[i].Downed) Join(e, x.Workers[i]);
            for (int i = 0; i < x.Room.Creatures.Count; i++)
            {
                var r = new Raider();                             // 맵의 적 목록에는 넣지 않는다 (유적 안에만 있다)
                r.Def = x.Room.Creatures[i];
                r.Hp = r.Def.MaxHp;
                r.Lurking = true;
                r.Level = t.Row;
                r.X = e.CenterX + FightGap + FightSpacing * i; r.Y = e.Y;
                Join(e, r);
            }
            x.Fight = e;
        }

        // ───────── 교전 ─────────

        void FindContacts()
        {
            // 진행 중인 교전 근처에 온 유닛은 합류한다 (한쪽 최대 3명)
            for (int e = 0; e < Encounters.Count; e++) if (!Encounters[e].InRuin) Gather(Encounters[e], JoinRange);

            for (int i = 0; i < Raiders.Count; i++)
            {
                var r = Raiders[i];
                if (r.Encounter != null || r.Lurking) continue;
                for (int j = 0; j < Villagers.Count; j++)
                {
                    var v = Villagers[j];
                    if (v.Encounter != null || v.Downed || v.Hidden || v.Child || !OnSurface(v)) continue;
                    if (Math.Abs(v.X - r.X) > ContactRange || WallBetween(v.X, r.X)) continue;
                    var e = NewEncounter((v.X + r.X) / 2f, SurfaceY, -1, r.X < v.X ? -1 : 1);
                    Join(e, v);
                    Join(e, r);
                    Gather(e, JoinRange + 0.6f);
                    break;
                }
            }
        }

        Encounter NewEncounter(float centerX, float y, int level, int enemySide)
        {
            var e = new Encounter();
            e.CenterX = centerX; e.Y = y; e.Level = level; e.EnemySide = enemySide;
            e.Sim = new BattleSim(new UnitDef[0], new UnitDef[0], rng.Next(1, 60000));
            e.Sim.Attacked += (attacker, target, dmg, tile) => OnAttack(e, attacker);
            SetFieldBounds(e);
            Encounters.Add(e);
            return e;
        }

        // ───────── 전투 칸과 맵 자리 ─────────

        const float FieldMid = (BattleConfig.FieldWidth - 1) / 2f;

        /// <summary>전투 칸(소수 가능) → 맵의 x. 아군 쪽이 칸 번호가 작다.</summary>
        public static float CellToX(Encounter e, float cell) { return e.CenterX + e.EnemySide * (cell - FieldMid) * BattleCellWidth; }

        public static int XToCell(Encounter e, float x)
        {
            int c = (int)Math.Round(FieldMid + (x - e.CenterX) / (e.EnemySide * BattleCellWidth));
            return c < 0 ? 0 : c >= BattleConfig.FieldWidth ? BattleConfig.FieldWidth - 1 : c;
        }

        /// <summary>전투가 쓸 수 있는 칸: 교전 가운데에서 이어진 칸만. 지상은 맵 끝과 서 있는 성벽, 지하는 열린 굴 안.</summary>
        void SetFieldBounds(Encounter e)
        {
            int mid = (int)Math.Floor(FieldMid);
            int lo = mid, hi = mid;
            while (lo - 1 >= 0 && CellOpen(e, lo - 1)) lo--;
            while (hi + 1 < BattleConfig.FieldWidth && CellOpen(e, hi + 1)) hi++;
            // 너무 좁으면 (한쪽 1명씩도 못 서면) 그냥 둔다: 겹쳐 서더라도 싸움은 된다
            e.Sim.FieldMin = Math.Min(lo, hi); e.Sim.FieldMax = Math.Max(lo, hi);
        }

        bool CellOpen(Encounter e, int cell)
        {
            float x = CellToX(e, cell);
            if (e.Level < 0) return Math.Abs(x) <= SurfaceLimit && !WallBetween(x, e.CenterX);
            int col = (int)Math.Floor((x + MapHalfWidth) / TileWidth);
            if (col < 0 || col >= Cols) return false;
            return Tiles[col, e.Level].State == TileState.Open;
        }

        // ───────── 월드 턴: 모든 교전이 같은 1초 박자를 쓴다 ─────────

        /// <summary>지금 박자 안에서 흐른 시간 (0~1초). 교전이 하나도 없으면 0.</summary>
        public float CombatClock { get; private set; }
        /// <summary>교전이 시작된 뒤 지난 박자 수. 10박자마다 모든 유닛이 새 손패를 받는다.</summary>
        public int CombatBeats { get; private set; }
        public bool InCombat { get { return Encounters.Count > 0; } }

        void StepCombatClock(float dt)
        {
            if (Encounters.Count == 0) { CombatClock = 0f; CombatBeats = 0; return; }
            float left = dt;
            while (left > 0f)
            {
                float step = Math.Min(left, BattleConfig.SocketSeconds - CombatClock);
                for (int i = 0; i < Encounters.Count; i++) Encounters[i].Sim.Advance(step);
                CombatClock += step; left -= step;
                if (CombatClock < BattleConfig.SocketSeconds - 1e-5f) continue;
                CombatClock = 0f;
                bool refresh = CombatBeats > 0 && CombatBeats % BattleConfig.Sockets == 0;
                for (int i = 0; i < Encounters.Count; i++)
                {
                    if (refresh) Encounters[i].Sim.Refresh();
                    Encounters[i].Sim.Beat();
                }
                CombatBeats++;
            }
        }

        void Gather(Encounter e, float range)
        {
            for (int i = 0; i < Raiders.Count && e.Raiders.Count < BattleSim.MaxPerSide; i++)
            {
                var r = Raiders[i];
                if (r.Encounter == null && !r.Lurking && r.Level == e.Level && Math.Abs(r.X - e.CenterX) <= range
                    && !WallBetween(r.X, e.CenterX)) Join(e, r);
            }
            for (int i = 0; i < Villagers.Count && e.Villagers.Count < BattleSim.MaxPerSide; i++)
            {
                var v = Villagers[i];
                if (v.Encounter == null && !v.Downed && !v.Hidden && !v.Child && v.Level == e.Level && Grounded(v)
                    && Math.Abs(v.X - e.CenterX) <= range && !WallBetween(v.X, e.CenterX)) Join(e, v);
            }
        }

        void Join(Encounter e, Villager v)
        {
            var unit = e.Sim.AddUnit(v.Def, true, e.InRuin ? -1 : XToCell(e, v.X));
            if (unit == null) return;
            unit.Hp = v.Hp;
            v.Encounter = e;
            e.Villagers.Add(v);
        }

        void Join(Encounter e, Raider r)
        {
            var unit = e.Sim.AddUnit(r.Def, false, e.InRuin ? -1 : XToCell(e, r.X));
            if (unit == null) return;
            unit.Hp = r.Hp;
            r.Encounter = e;
            r.AtCore = false; r.AtWall = null;
            e.Raiders.Add(r);
        }

        void OnAttack(Encounter e, BattleUnit attacker)
        {
            e.Spark = 0.18f;
            if (attacker.IsAlly) e.Villagers[attacker.Index].Lunge = 0.22f;
            else e.Raiders[attacker.Index].Lunge = 0.22f;
        }

        void StepEncounter(Encounter e, float dt)
        {
            if (e.Spark > 0f) e.Spark -= dt;
            // 전투는 StepCombatClock이 박자에 맞춰 진행한다. 여기서는 맵의 자리와 체력을 전투에 맞춘다
            for (int i = 0; i < e.Villagers.Count; i++)
            {
                var v = e.Villagers[i];
                var u = e.Sim.Allies[i];
                v.Hp = u.Hp; v.Downed = u.Dead;
                if (!u.Dead) Grow(v, Activity.Combat, dt);        // 싸우는 동안 능력치와 직업 경험치가 자란다
                if (e.InRuin) continue;
                v.X = MoveTowards(v.X, CellToX(e, u.PosX), BattleSlide * dt);
                v.Lift = u.PosY * BattleCellWidth;
            }
            for (int i = 0; i < e.Raiders.Count; i++)
            {
                var r = e.Raiders[i];
                var u = e.Sim.Enemies[i];
                r.Hp = u.Hp;
                if (e.InRuin) continue;
                r.X = MoveTowards(r.X, CellToX(e, u.PosX), BattleSlide * dt);
                r.Lift = u.PosY * BattleCellWidth;
            }

            if (e.Sim.Result == BattleResult.Ongoing) return;

            // 교전 종료: 쓰러진 쪽을 정리하고 살아남은 쪽을 풀어 준다
            e.Finished = true;
            e.Won = e.Sim.Result == BattleResult.Victory;
            for (int i = 0; i < e.Villagers.Count; i++)
            {
                var v = e.Villagers[i];
                v.Encounter = null;
                v.Lift = 0f;
                v.Idle = 1.5f;
                if (v.Job == null) v.Path.Clear();    // 일하러 가던 길이면 마저 간다
            }
            for (int i = 0; i < e.Raiders.Count; i++)
            {
                var r = e.Raiders[i];
                r.Encounter = null;
                r.Lift = 0f;
                if (r.Hp <= 0f) Raiders.Remove(r);
            }
            Encounters.Remove(e);
        }

        static float MoveTowards(float from, float to, float step)
        {
            if (Math.Abs(to - from) <= step) return to;
            return from + Math.Sign(to - from) * step;
        }
    }
}
