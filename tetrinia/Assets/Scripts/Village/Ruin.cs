using System;
using System.Collections.Generic;
using Tetrinia.Battle;

namespace Tetrinia.Village
{
    /// <summary>유적 한 종류의 설정. 이름·문구·색조·유물 이름은 모두 임시라 RuinCatalog 표만 고치면 된다.</summary>
    public class RuinKind
    {
        public string Name;           // 유적 이름
        public string Omen;           // 새벽에 나오는 문구
        public uint[] Tint;           // 방 색조: 팔레트(ArtRef/palette.png) 한 줄의 4색, 어두운 색부터 0xRRGGBB
        public string[] Relics;       // 이 유적에서 나오는 유물 이름 (그중 하나)
    }

    /// <summary>얻은 유물. 지금은 효과 없이 기록만 한다.</summary>
    public class Relic
    {
        public string Name;
        public int Kind;              // RuinCatalog.Kinds의 번호
        public int Day;               // 얻은 날
    }

    public enum RoomType { Empty, Entrance, Creature, Relic }

    /// <summary>유적 안의 방 하나. 크기는 지하 땅 타일 한 칸과 같다.</summary>
    public class RuinRoom
    {
        public int X, Y;                                  // 0..Width-1 (왼쪽부터), 0..Height-1 (위부터)
        public RoomType Type;
        public bool Visited;                              // 들어가 본 방
        public bool Cleared;                              // 크리처를 모두 물리쳤다 (크리처가 없는 방은 처음부터 true)
        public readonly List<UnitDef> Creatures = new List<UnitDef>();
    }

    /// <summary>
    /// 유적 종류와 새벽 문구의 확률. 종류의 수와 이름·글은 모두 임시 값이다 (몇 종으로 할지는 아직 정하지 않았다).
    /// </summary>
    public static class RuinCatalog
    {
        public const int OmenCount = 5;                 // 새벽에 나오는 문구 수
        public const float OmenNone = 0.2f;             // 고르지 않았을 때 나온 5종 각각
        public const float OmenPicked = 0.6f;           // 고른 유적
        public const float OmenOthers = 0.1f;           // 고르지 않은 나머지 4종 각각

        public static readonly RuinKind[] Kinds =
        {
            new RuinKind { Name = "끊긴 지하철 터널", Omen = "끝없이 곧은 길",
                Tint = new uint[] { 0x3d3a42, 0x6d6a73, 0xa5a2ab, 0xf1eff2 },
                Relics = new[] { "멈춘 개찰기", "꺼진 전광판 조각", "녹슨 선로 전환기" } },
            new RuinKind { Name = "봉인된 벙커", Omen = "네 벽에 갇힌 방",
                Tint = new uint[] { 0x3b2a2a, 0x6e4e44, 0xa98371, 0xdcc0a8 },
                Relics = new[] { "녹슨 자동 포탑", "봉인된 단말기", "방독면 보관함" } },
            new RuinKind { Name = "신호 통제소", Omen = "세 갈래 길의 중심",
                Tint = new uint[] { 0x4a3d63, 0x7d6aa0, 0xb6a3d6, 0xe3d8f2 },
                Relics = new[] { "신호 증폭기", "세 갈래 송신 안테나", "멈춘 관제 화면" } },
            new RuinKind { Name = "침수된 정수장", Omen = "왼쪽으로 흘러내리는 물",
                Tint = new uint[] { 0x2b3048, 0x4e6190, 0x8aa6d6, 0xc9dbf3 },
                Relics = new[] { "멈춘 정수 펌프", "녹슨 수압 밸브", "젖은 수질 측정기" } },
            new RuinKind { Name = "무너진 연구동", Omen = "오른쪽으로 꺼진 바닥",
                Tint = new uint[] { 0x7a4552, 0xb86f7c, 0xe3a3ab, 0xf6d3d4 },
                Relics = new[] { "깨진 배양 캡슐", "봉인된 연구 기록 장치", "멈춘 원심 분리기" } },
            new RuinKind { Name = "버려진 채굴 갱도", Omen = "아래로 꺾인 갱도",
                Tint = new uint[] { 0x8a6a45, 0xc9a165, 0xecd193, 0xfbf0c9 },
                Relics = new[] { "멈춘 발전기", "자동 굴착 드릴 머리", "광석 탐지기" } },
            new RuinKind { Name = "기울어진 관측탑", Omen = "위로 솟은 탑",
                Tint = new uint[] { 0x3e5a4a, 0x6f9373, 0xa8c99a, 0xdcebc8 },
                Relics = new[] { "부서진 망원 렌즈", "기상 관측 드론", "꺼진 탐조등" } },
        };

        /// <summary>새벽에 나올 문구: 유적 종류 중 서로 다른 5종.</summary>
        public static int[] DrawOffer(Random rng)
        {
            var all = new List<int>();
            for (int i = 0; i < Kinds.Length; i++) all.Add(i);
            var offer = new int[OmenCount];
            for (int i = 0; i < OmenCount; i++)
            {
                int k = rng.Next(all.Count);
                offer[i] = all[k];
                all.RemoveAt(k);
            }
            return offer;
        }

        /// <summary>
        /// 문구 선택에 따른 유적 종류별 확률 (종류마다 한 칸, 합 1). picked가 -1이면 고르지 않음:
        /// 나온 5종이 각각 20%. 하나를 고르면 그 유적 60%, 나머지 4종 각각 10%. 나오지 않은 종류는 0%.
        /// </summary>
        public static float[] Odds(int[] offer, int picked)
        {
            var odds = new float[Kinds.Length];
            for (int i = 0; i < offer.Length; i++)
                odds[offer[i]] = picked < 0 ? OmenNone : offer[i] == picked ? OmenPicked : OmenOthers;
            return odds;
        }

        /// <summary>아직 새벽 문구가 한 번도 없었을 때: 모든 종류가 같은 확률.</summary>
        public static float[] EvenOdds()
        {
            var odds = new float[Kinds.Length];
            for (int i = 0; i < odds.Length; i++) odds[i] = 1f / odds.Length;
            return odds;
        }

        public static int Roll(float[] odds, Random rng)
        {
            float total = 0f;
            for (int i = 0; i < odds.Length; i++) total += odds[i];
            float x = (float)rng.NextDouble() * total;
            for (int i = 0; i < odds.Length; i++)
            {
                if (odds[i] <= 0f) continue;
                x -= odds[i];
                if (x < 0f) return i;
            }
            for (int i = odds.Length - 1; i >= 0; i--) if (odds[i] > 0f) return i;
            return 0;
        }
    }

    /// <summary>
    /// 유적 하나의 안쪽: 방 Width × Height 칸이 무작위 미로로 이어져 있다. 들어갈 때마다 새로 만든다.
    /// 화면과 분리된 순수 C#이다.
    /// </summary>
    public class Ruin
    {
        public const int Width = 6, Height = 4;
        public const float LoopChance = 0.12f;         // 미로에 없는 벽을 하나 더 터서 고리 길을 만들 확률 (벽마다)
        public const int MinCreatureRooms = 4, MaxCreatureRooms = 6;
        public const int MaxCreaturesPerRoom = 2;      // 크리처 방 하나에 1~이만큼
        public const float GuardianScale = 1.5f;       // 유물 방 수호자의 체력·공격력 배율
        public const int GuardianEscorts = 1;          // 수호자 곁에 있는 보통 크리처 수

        public readonly int Kind;
        public readonly RuinRoom[,] Rooms = new RuinRoom[Width, Height];
        public readonly bool[,] LinkRight = new bool[Width - 1, Height];   // (x,y)와 (x+1,y)가 이어져 있다
        public readonly bool[,] LinkDown = new bool[Width, Height - 1];    // (x,y)와 (x,y+1)이 이어져 있다
        public RuinRoom Entrance, RelicRoom;

        public Ruin(int kind, Random rng, UnitDef[] creaturePool)
        {
            Kind = kind;
            for (int x = 0; x < Width; x++)
                for (int y = 0; y < Height; y++)
                    Rooms[x, y] = new RuinRoom { X = x, Y = y, Cleared = true };

            // 입구는 맨 윗줄 (기지의 입구 타일에서 내려온다)
            Entrance = Rooms[rng.Next(Width), 0];
            Entrance.Type = RoomType.Entrance;
            Entrance.Visited = true;
            CarveMaze(rng);
            AddLoops(rng);

            // 유물 방: 입구에서 가장 먼 방 (같으면 무작위)
            var dist = Distances(Entrance);
            int far = 0;
            var farthest = new List<RuinRoom>();
            foreach (var r in Rooms)
            {
                int d = dist[r.X, r.Y];
                if (d > far) { far = d; farthest.Clear(); }
                if (d == far) farthest.Add(r);
            }
            RelicRoom = farthest[rng.Next(farthest.Count)];
            RelicRoom.Type = RoomType.Relic;
            RelicRoom.Cleared = false;
            var guardian = creaturePool[rng.Next(creaturePool.Length)];
            RelicRoom.Creatures.Add(guardian.Scaled(GuardianScale, GuardianScale));
            for (int i = 0; i < GuardianEscorts; i++) RelicRoom.Creatures.Add(creaturePool[rng.Next(creaturePool.Length)]);

            // 크리처 방: 나머지 방 중 무작위 4~6개
            var rest = new List<RuinRoom>();
            foreach (var r in Rooms) if (r.Type == RoomType.Empty) rest.Add(r);
            int count = MinCreatureRooms + rng.Next(MaxCreatureRooms - MinCreatureRooms + 1);
            for (int i = 0; i < count && rest.Count > 0; i++)
            {
                int k = rng.Next(rest.Count);
                var room = rest[k];
                rest.RemoveAt(k);
                room.Type = RoomType.Creature;
                room.Cleared = false;
                int n = 1 + rng.Next(MaxCreaturesPerRoom);
                for (int j = 0; j < n; j++) room.Creatures.Add(creaturePool[rng.Next(creaturePool.Length)]);
            }
        }

        public RuinKind Info { get { return RuinCatalog.Kinds[Kind]; } }

        /// <summary>무작위 깊이 우선 미로: 모든 방이 꼭 한 길로 이어진다.</summary>
        void CarveMaze(Random rng)
        {
            var seen = new bool[Width, Height];
            var stack = new Stack<RuinRoom>();
            seen[Entrance.X, Entrance.Y] = true;
            stack.Push(Entrance);
            var next = new List<RuinRoom>();
            while (stack.Count > 0)
            {
                var cur = stack.Peek();
                next.Clear();
                foreach (var n in Neighbors(cur)) if (!seen[n.X, n.Y]) next.Add(n);
                if (next.Count == 0) { stack.Pop(); continue; }
                var pick = next[rng.Next(next.Count)];
                SetLink(cur, pick, true);
                seen[pick.X, pick.Y] = true;
                stack.Push(pick);
            }
        }

        /// <summary>막힌 벽 몇 군데를 더 터서 가끔 고리 길이 생기게 한다.</summary>
        void AddLoops(Random rng)
        {
            for (int x = 0; x < Width - 1; x++)
                for (int y = 0; y < Height; y++)
                    if (!LinkRight[x, y] && rng.NextDouble() < LoopChance) LinkRight[x, y] = true;
            for (int x = 0; x < Width; x++)
                for (int y = 0; y < Height - 1; y++)
                    if (!LinkDown[x, y] && rng.NextDouble() < LoopChance) LinkDown[x, y] = true;
        }

        /// <summary>바로 옆(상하좌우)의 방들. 이어져 있는지는 보지 않는다.</summary>
        public IEnumerable<RuinRoom> Neighbors(RuinRoom r)
        {
            if (r.X > 0) yield return Rooms[r.X - 1, r.Y];
            if (r.X < Width - 1) yield return Rooms[r.X + 1, r.Y];
            if (r.Y > 0) yield return Rooms[r.X, r.Y - 1];
            if (r.Y < Height - 1) yield return Rooms[r.X, r.Y + 1];
        }

        /// <summary>두 방 사이에 길이 있는지 (바로 옆이 아니면 false).</summary>
        public bool Linked(RuinRoom a, RuinRoom b)
        {
            if (a.Y == b.Y && Math.Abs(a.X - b.X) == 1) return LinkRight[Math.Min(a.X, b.X), a.Y];
            if (a.X == b.X && Math.Abs(a.Y - b.Y) == 1) return LinkDown[a.X, Math.Min(a.Y, b.Y)];
            return false;
        }

        void SetLink(RuinRoom a, RuinRoom b, bool on)
        {
            if (a.Y == b.Y) LinkRight[Math.Min(a.X, b.X), a.Y] = on;
            else LinkDown[a.X, Math.Min(a.Y, b.Y)] = on;
        }

        /// <summary>길로 이어진 방까지 몇 칸인지 (닿지 않으면 -1).</summary>
        public int[,] Distances(RuinRoom from)
        {
            var dist = new int[Width, Height];
            for (int x = 0; x < Width; x++) for (int y = 0; y < Height; y++) dist[x, y] = -1;
            var queue = new Queue<RuinRoom>();
            dist[from.X, from.Y] = 0;
            queue.Enqueue(from);
            while (queue.Count > 0)
            {
                var cur = queue.Dequeue();
                foreach (var n in Neighbors(cur))
                    if (dist[n.X, n.Y] < 0 && Linked(cur, n)) { dist[n.X, n.Y] = dist[cur.X, cur.Y] + 1; queue.Enqueue(n); }
            }
            return dist;
        }

        /// <summary>플레이어에게 보이는 방: 들어가 본 방, 그리고 그 방과 길로 이어진 이웃 방("?").</summary>
        public bool Revealed(RuinRoom r)
        {
            if (r.Visited) return true;
            foreach (var n in Neighbors(r)) if (n.Visited && Linked(n, r)) return true;
            return false;
        }

        /// <summary>
        /// from에서 to까지 가는 방 순서 (from 제외, to 포함). 들어가 본 방만 지나고, 마지막 한 칸만 처음 가는 방이어도 된다.
        /// 갈 수 없으면 null.
        /// </summary>
        public List<RuinRoom> Route(RuinRoom from, RuinRoom to)
        {
            if (from == to) return null;
            if (!to.Visited && !Revealed(to)) return null;
            var prev = new Dictionary<RuinRoom, RuinRoom>();
            var queue = new Queue<RuinRoom>();
            prev[from] = null;
            queue.Enqueue(from);
            while (queue.Count > 0)
            {
                var cur = queue.Dequeue();
                if (cur == to) break;
                if (cur != from && !cur.Visited) continue;          // 처음 가는 방은 지나쳐 갈 수 없다
                foreach (var n in Neighbors(cur))
                    if (!prev.ContainsKey(n) && Linked(cur, n) && (n.Visited || n == to)) { prev[n] = cur; queue.Enqueue(n); }
            }
            if (!prev.ContainsKey(to)) return null;
            var route = new List<RuinRoom>();
            for (var r = to; r != from; r = prev[r]) route.Add(r);
            route.Reverse();
            return route;
        }
    }
}
