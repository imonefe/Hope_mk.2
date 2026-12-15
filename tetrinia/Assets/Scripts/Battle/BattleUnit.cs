using System;
using System.Collections.Generic;

namespace Tetrinia.Battle
{
    /// <summary>
    /// 전투에 나온 유닛 한 명. 필드 위의 칸, 덱, 손패와 소켓 계획을 가진다.
    /// 소켓 번호는 지금부터의 박자다: 소켓 0 = 다음 박자에 시작하는 칸. 박자마다 한 칸씩 당겨진다.
    /// 아군은 왼쪽에서 오른쪽(+x)을, 적은 오른쪽에서 왼쪽(-x)을 본다.
    /// </summary>
    public class BattleUnit
    {
        public readonly UnitDef Def;
        public readonly bool IsAlly;
        public readonly int Index;

        public float Hp;
        public bool Dead;
        public bool PlayerControlled;     // 계시 중: AI가 계획을 채우지 않는다
        public float GuardTimer, GuardCut;
        public float HitFlash;

        // 필드 위의 자리. Cell은 규칙상의 칸, PosX/PosY는 화면에 그릴 위치(칸 단위, PosY는 땅에서 뜬 높이)
        public int Cell;
        public float PosX, PosY;
        public int Facing = 1;

        /// <summary>이번 전투의 덱. 소비품은 쓰면 빠진다.</summary>
        public readonly List<TileDef> Deck;

        /// <summary>받은 타일 중 아직 시작하지 않은 것 전부 (이동 타일이 앞). 소켓에 끼운 타일은 Socket이 0 이상이다.</summary>
        public readonly List<BattleTile> Hand = new List<BattleTile>();

        /// <summary>지금 실행 중인 타일과 진행 정도 (0~1). 화면 연출용.</summary>
        public BattleTile Current;
        public float CurrentProgress;

        /// <summary>실행 중인 여러 칸짜리 타일이 앞으로 잠그고 있는 소켓 수. 소켓 0 ~ Busy-1에는 아무것도 놓을 수 없다.</summary>
        public int Busy;
        internal float Elapsed;           // Current를 시작한 뒤 흐른 시간

        // 실행 중인 동작
        internal int MoveFrom, MoveTo;
        internal bool Jumping;
        internal int HitsDone;

        readonly BattleSim battle;

        public BattleUnit(BattleSim battle, UnitDef def, bool isAlly, int index)
        {
            this.battle = battle;
            Def = def; IsAlly = isAlly; Index = index;
            Hp = def.MaxHp;
            Deck = TileCatalog.BuildDeck(def, isAlly);
            Facing = isAlly ? 1 : -1;
        }

        /// <summary>앞(상대 진영) 방향. 아군 +1, 적 -1.</summary>
        public int Forward { get { return IsAlly ? 1 : -1; } }
        public bool Guarding { get { return GuardTimer > 0f; } }

        // ───────── 손패와 소켓 ─────────

        /// <summary>
        /// 새 손패: 소켓에 놓이지 않은 타일은 버리고(놓인 타일은 실행될 때까지 남는다),
        /// 이동 타일은 속도만큼 고정으로, 나머지는 덱에서 무작위로 뽑는다.
        /// </summary>
        internal void Deal(Random rng, ref int serial)
        {
            Hand.RemoveAll(t => !t.Placed);
            var pool = new List<TileDef>(Deck);
            for (int i = 0; i < Hand.Count; i++) if (Hand[i].Def.Consumable) pool.Remove(Hand[i].Def);   // 놓아 둔 소비품은 또 뽑히지 않게
            for (int i = 0; i < Def.Speed; i++)
                Hand.Insert(i, new BattleTile { Def = TileCatalog.Move, Serial = ++serial });
            for (int i = 0; i < BattleConfig.HandSize && pool.Count > 0; i++)
            {
                int k = rng.Next(pool.Count);
                Hand.Add(new BattleTile { Def = pool[k], Serial = ++serial });
                pool.RemoveAt(k);
            }
        }

        /// <summary>그 소켓 칸을 차지한 타일 (없으면 null).</summary>
        public BattleTile TileAt(int socket)
        {
            if (socket >= 0 && socket < Busy) return Current;     // 실행 중인 타일이 잠근 칸
            for (int i = 0; i < Hand.Count; i++)
            {
                var t = Hand[i];
                if (t.Placed && socket >= t.Socket && socket < t.Socket + t.Def.Cost) return t;
            }
            return null;
        }

        public bool Fits(BattleTile tile, int socket)
        {
            if (socket < Busy || socket + tile.Def.Cost > BattleConfig.Sockets) return false;
            for (int s = socket; s < socket + tile.Def.Cost; s++)
            {
                var other = TileAt(s);
                if (other != null && other != tile) return false;
            }
            return true;
        }

        /// <summary>타일이 들어갈 수 있는 가장 앞 소켓 (없으면 -1).</summary>
        public int FirstFit(BattleTile tile)
        {
            for (int s = Busy; s + tile.Def.Cost <= BattleConfig.Sockets; s++)
                if (Fits(tile, s)) return s;
            return -1;
        }

        /// <summary>타일을 소켓에 끼운다. 시간과 상관없이 언제든 된다 (실행 중인 타일이 잠근 칸은 빼고).</summary>
        public bool Place(BattleTile tile, int socket)
        {
            if (Dead || !Hand.Contains(tile)) return false;
            if (!Fits(tile, socket)) return false;
            tile.Socket = socket;
            return true;
        }

        public void Unplace(BattleTile tile)
        {
            if (Hand.Contains(tile)) tile.Socket = -1;
        }

        /// <summary>아직 시작하지 않은 타일을 모두 손으로 돌린다. 실행 중인 타일은 그대로 끝까지 간다.</summary>
        public void ClearPlan()
        {
            for (int i = 0; i < Hand.Count; i++) Hand[i].Socket = -1;
        }

        /// <summary>박자가 지나면 소켓 줄이 한 칸 당겨진다.</summary>
        internal void ShiftSockets()
        {
            for (int i = 0; i < Hand.Count; i++) if (Hand[i].Socket > 0) Hand[i].Socket--;
        }

        /// <summary>이동 타일의 쓰임새를 다음 것으로 바꾼다: 앞으로 → 뒤로 → 앞 점프 → 뒤 점프.</summary>
        public void CycleMove(BattleTile tile)
        {
            if (!tile.IsMove) return;
            tile.Mode = (MoveMode)(((int)tile.Mode + 1) % 4);
        }

        public int FreeSockets
        {
            get
            {
                int n = 0;
                for (int s = 0; s < BattleConfig.Sockets; s++) if (TileAt(s) == null) n++;
                return n;
            }
        }

        // ───────── 피해와 회복 ─────────

        public void TakeDamage(float amount)
        {
            if (Dead || amount <= 0f) return;
            Hp -= amount;
            HitFlash = 0.12f;
            if (Hp <= 0f)
            {
                Hp = 0f; Dead = true;
                PlayerControlled = false;
                Current = null; Busy = 0;
                PosY = 0f; PosX = Cell;
                battle.RaiseDown(this);
            }
        }

        internal float Mitigate(float raw, bool magic)
        {
            float dmg = raw * 100f / (100f + (magic ? Def.MagicDefense : Def.Defense));
            if (Guarding) dmg *= 1f - GuardCut;
            return dmg;
        }

        internal void Heal(float amount)
        {
            if (Dead) return;
            Hp = Math.Min(Def.MaxHp, Hp + amount);
        }
    }
}
