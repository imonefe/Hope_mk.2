using System;
using System.Collections.Generic;

namespace Tetrinia.Battle
{
    public enum BattleResult { Ongoing, Victory, Defeat }

    /// <summary>
    /// 전투 한 판의 진행. 화면과 분리된 규칙만 담는다.
    /// 전투는 따로 화면 없이 맵 위에서 벌어지고, 1초 박자(월드 턴)로 진행된다.
    /// 박자마다 각 유닛은 소켓 0번에 놓인 타일을 시작하고, 소켓 줄은 한 칸씩 앞으로 당겨진다(소켓 0 = 다음 박자).
    /// 10박자마다 모든 유닛이 함께 새 손패를 받는다. 이미 소켓에 놓인 타일은 실행될 때까지 남는다.
    /// 여러 칸짜리 타일은 실행되는 동안 앞쪽 소켓을 잠근다(Busy). 계시(직접 조종)는 실행 중인 타일이 끝난 뒤의 소켓부터 바꿀 수 있다.
    /// 필드는 옆에서 본 가로 26칸 × 세로 5칸이고(칸 = 유닛의 몸 폭), 맵의 자리와 1:1로 이어진다(Encounter가 변환한다).
    /// 유닛은 가로 1칸 × 세로 2칸을 차지하고 땅에 서 있다. 점프하면 잠깐 2칸 위로 뜬다. 공격은 타일마다 정해진 칸들을 때린다(HitArea).
    /// </summary>
    public class BattleSim
    {
        public const int MaxPerSide = 3;

        public readonly List<BattleUnit> Allies = new List<BattleUnit>();
        public readonly List<BattleUnit> Enemies = new List<BattleUnit>();
        public float Time { get; private set; }
        public BattleResult Result { get; private set; }

        /// <summary>손패를 받은 횟수 (10박자마다 1씩 는다).</summary>
        public int Turn { get; private set; }

        /// <summary>지금까지 지난 박자 수.</summary>
        public int Beats { get; private set; }

        /// <summary>이 전투가 쓸 수 있는 칸의 범위 (성벽·굴 벽에 막힌 곳은 뺀다). 기본은 필드 전체.</summary>
        public int FieldMin = 0, FieldMax = BattleConfig.FieldWidth - 1;

        public event Action<BattleUnit, BattleUnit, float, TileDef> Attacked;   // 공격자, 대상, 피해, 쓴 타일
        public event Action<BattleUnit, TileDef> Missed;                        // 닿는 적이 없었다
        public event Action<BattleUnit, float> Healed;
        public event Action<BattleUnit, BattleTile> ActionStarted;
        public event Action<BattleUnit> Downed;
        public event Action TurnStarted;                                        // 새 손패가 나왔다

        readonly Random rng;
        int serial;
        float ownClock;       // Update로 혼자 돌 때의 박자 시계

        public BattleSim(IList<UnitDef> allies, IList<UnitDef> enemies, int seed)
        {
            rng = new Random(seed);
            for (int i = 0; i < allies.Count; i++) AddUnit(allies[i], true);
            for (int i = 0; i < enemies.Count; i++) AddUnit(enemies[i], false);
        }

        /// <summary>
        /// 유닛이 합류한다 (전투 도중에도). 한쪽에 최대 3명. 합류하자마자 손패를 받고, AI 유닛은 바로 계획을 짠다.
        /// preferCell을 주면 그 칸(맵에서 서 있던 자리)에서 가장 가까운 빈칸에, 아니면 줄에 맞는 시작 칸에 선다.
        /// </summary>
        public BattleUnit AddUnit(UnitDef def, bool isAlly, int preferCell = -1)
        {
            var side = isAlly ? Allies : Enemies;
            if (side.Count >= MaxPerSide) return null;
            var unit = new BattleUnit(this, def, isAlly, side.Count);
            int want = preferCell;
            if (want < 0)
            {
                want = BattleConfig.StartCell[(int)def.Role];
                if (!isAlly) want = BattleConfig.FieldWidth - 1 - want;
            }
            // 무기가 멀리 닿을수록 처음부터 적에게서 떨어져 선다 (원거리는 최대 3칸 뒤로)
            if (preferCell >= 0) want -= unit.Forward * Math.Min(5, def.BaseRange - 1);
            want = Math.Max(FieldMin, Math.Min(FieldMax, want));
            unit.Cell = FreeCellNear(want, -unit.Forward);
            unit.PosX = unit.Cell;
            unit.BeatCell = unit.Cell;
            side.Add(unit);
            unit.Deal(rng, ref serial);
            if (!unit.PlayerControlled) PlanFor(unit);
            return unit;
        }

        /// <summary>want에서 가장 가까운 빈칸. 자리가 차 있으면 먼저 자기 진영 쪽(back)으로 찾는다. 빈칸이 없으면 want.</summary>
        int FreeCellNear(int want, int back)
        {
            for (int d = 0; d < BattleConfig.FieldWidth; d++)
            {
                int a = want + back * d, b = want - back * d;
                if (InField(a) && UnitAt(a) == null) return a;
                if (InField(b) && UnitAt(b) == null) return b;
            }
            return want;
        }

        public bool InField(int cell) { return cell >= FieldMin && cell <= FieldMax; }

        public BattleUnit UnitAt(int cell)
        {
            for (int i = 0; i < Allies.Count; i++) if (!Allies[i].Dead && Allies[i].Cell == cell) return Allies[i];
            for (int i = 0; i < Enemies.Count; i++) if (!Enemies[i].Dead && Enemies[i].Cell == cell) return Enemies[i];
            return null;
        }

        public IEnumerable<BattleUnit> AllUnits
        {
            get
            {
                foreach (var u in Allies) yield return u;
                foreach (var u in Enemies) yield return u;
            }
        }

        /// <summary>가장 가까운 살아 있는 상대 (없으면 null).</summary>
        public BattleUnit NearestFoe(BattleUnit u, int fromCell)
        {
            var side = u.IsAlly ? Enemies : Allies;
            BattleUnit best = null;
            int bestDist = int.MaxValue;
            for (int i = 0; i < side.Count; i++)
            {
                if (side[i].Dead) continue;
                int d = Math.Abs(side[i].Cell - fromCell);
                if (d < bestDist) { bestDist = d; best = side[i]; }
            }
            return best;
        }

        // ───────── 손패와 계획 ─────────

        /// <summary>10박자마다: 모든 유닛이 새 손패를 받는다. 소켓에 놓인 타일은 남고, AI 유닛은 계획을 새로 짠다.</summary>
        public void Refresh()
        {
            if (Result != BattleResult.Ongoing) return;
            Turn++;
            foreach (var u in AllUnits)
            {
                if (u.Dead) { u.Hand.Clear(); continue; }
                u.Deal(rng, ref serial);
                if (!u.PlayerControlled) PlanFor(u);
            }
            if (TurnStarted != null) TurnStarted();
        }

        /// <summary>계시를 내리거나 거둔다. 계시를 받으면 아직 시작하지 않은 소켓이 비워지고(실행 중인 타일은 끝까지 간다), 거두면 AI가 남은 소켓을 다시 채운다.</summary>
        public void SetControlled(BattleUnit unit, bool on)
        {
            if (unit == null || unit.Dead || unit.PlayerControlled == on) return;
            unit.PlayerControlled = on;
            if (on) unit.ClearPlan();
            else PlanFor(unit);
        }

        /// <summary>AI가 한 유닛의 소켓을 채운다. 실행 중인 타일이 잠근 칸 뒤부터, 지금 보이는 자리만 보고 짠다.</summary>
        public void PlanFor(BattleUnit u)
        {
            if (u.Dead) return;
            u.ClearPlan();
            var moves = new List<BattleTile>();
            var attacks = new List<BattleTile>();
            var guards = new List<BattleTile>();
            BattleTile potion = null, manaPotion = null;
            for (int i = 0; i < u.Hand.Count; i++)
            {
                var t = u.Hand[i];
                if (t.IsMove) moves.Add(t);
                else if (t.Def.Kind == TileKind.Guard) guards.Add(t);
                else if (t.Def.Kind == TileKind.Heal)
                {
                    if (t.Def.Power <= 0f) { if (manaPotion == null) manaPotion = t; }      // 마나만 채우는 포션
                    else if (potion == null) potion = t;
                }
                else attacks.Add(t);
            }
            // 소켓 한 칸당 피해가 큰 타일부터
            attacks.Sort((a, b) =>
            {
                float va = a.Def.Power * a.Def.Hits / a.Def.Cost, vb = b.Def.Power * b.Def.Hits / b.Def.Cost;
                return va != vb ? vb.CompareTo(va) : a.Serial.CompareTo(b.Serial);
            });

            int cursor = u.Busy;
            if (potion != null && u.Hp < u.Def.MaxHp * BattleConfig.PotionAt) Put(u, potion, ref cursor);
            if (manaPotion != null && u.UsesMana && u.Mana < u.Def.MaxMana * BattleConfig.ManaPotionAt) Put(u, manaPotion, ref cursor);

            var foe = NearestFoe(u, u.Cell);
            if (foe == null) return;
            int pos = u.Cell;
            int toward = foe.Cell > pos ? 1 : -1;
            int dist = Math.Abs(foe.Cell - pos);
            int reach = 1, close = int.MaxValue;      // 가장 멀리 닿는 공격과 가장 짧게 닿는 공격의 거리
            for (int i = 0; i < attacks.Count; i++)
            {
                int r = RangeOf(u, attacks[i].Def);
                reach = Math.Max(reach, r); close = Math.Min(close, r);
            }
            if (close == int.MaxValue) close = 1;

            int m = 0;
            if (u.Def.Ranged)
            {
                // 원거리: 적과 거리를 두고(무기 거리에 따라 최대 5칸) 싸운다. 너무 가까우면 물러나고, 닿지 않으면 다가간다
                int keepAway = Math.Min(5, reach - 1);
                while (m < moves.Count && dist < keepAway && InField(pos - toward) && cursor < BattleConfig.Sockets)
                {
                    SetMove(u, moves[m], -toward);
                    Put(u, moves[m++], ref cursor);
                    pos -= toward; dist++;
                }
                while (m < moves.Count && dist > reach && cursor < BattleConfig.Sockets)
                {
                    SetMove(u, moves[m], toward);
                    Put(u, moves[m++], ref cursor);
                    pos += toward; dist--;
                }
            }
            else
            {
                // 앞줄·가운데: 가장 짧은 공격이 닿을 때까지 한 칸씩 다가간다 (AI는 아직 점프를 쓰지 않는다)
                while (m < moves.Count && dist > close && cursor < BattleConfig.Sockets)
                {
                    SetMove(u, moves[m], toward);
                    Put(u, moves[m++], ref cursor);
                    pos += toward; dist--;
                }
            }

            // 아직 닿지 않으면 방어부터 올리고, 공격은 뒤쪽 소켓에 둔다 (적이 다가오는 동안 버틴다)
            bool inReach = dist <= reach;
            if (!inReach) for (int i = 0; i < guards.Count; i++) Put(u, guards[i], ref cursor);
            for (int i = 0; i < attacks.Count; i++) Put(u, attacks[i], ref cursor);
            if (inReach) for (int i = 0; i < guards.Count; i++) Put(u, guards[i], ref cursor);
        }

        static void SetMove(BattleUnit u, BattleTile tile, int dir)
        {
            u.ChooseMove(tile, dir == u.Forward ? MoveMode.Forward : MoveMode.Back);
        }

        static void Put(BattleUnit u, BattleTile tile, ref int cursor)
        {
            if (cursor + tile.Def.Cost > BattleConfig.Sockets) return;
            if (u.Place(tile, cursor)) cursor += tile.Def.Cost;
        }

        /// <summary>이 유닛이 이 타일을 원거리 공격으로 쓰는지. 원거리 무기를 든 유닛은 기본 공격도 쏜다.</summary>
        public static bool IsRanged(UnitDef ud, TileDef def)
        {
            return def.Kind == TileKind.Ranged || (def.Kind == TileKind.Melee && def.Common && ud.Ranged);
        }

        /// <summary>공격이 닿는 거리 (칸). 근접은 타일의 Reach, 원거리는 무기 거리 + 타일의 RangeBonus.</summary>
        public static int RangeOf(UnitDef ud, TileDef def)
        {
            return IsRanged(ud, def) ? ud.BaseRange + def.RangeBonus : def.Reach;
        }

        public static int RangeOf(BattleUnit u, TileDef def) { return RangeOf(u.Def, def); }

        /// <summary>
        /// from 칸에서 facing(+1 = 칸 번호가 커지는 쪽)을 보고 이 타일로 공격할 때 맞는 칸들: 가로 x0~x1, 세로 y0~y1 (필드 칸).
        /// 근접은 자기 앞(과 뒤)의 정해진 칸. 원거리는 가장 가까운 적이 1소켓 전에 서 있던 칸(BeatCell)을 겨냥한다.
        /// 그래서 화살이 맞는 박자에 움직이기 시작한 적은 피한다. preview면 적이 지금 서 있는 칸을 겨냥한 것으로 본다.
        /// 겨냥할 적이 거리 안에 없으면 false.
        /// </summary>
        public bool HitArea(BattleUnit u, TileDef def, int from, int facing, bool preview, out int x0, out int x1, out int y0, out int y1)
        {
            y0 = def.RowLo; y1 = def.RowHi; x0 = from; x1 = from;
            if (!IsRanged(u.Def, def))
            {
                int a = def.Back > 0 ? from - facing * def.Back : from + facing;
                int b = from + facing * Math.Max(1, def.Reach);
                x0 = Math.Min(a, b); x1 = Math.Max(a, b);
                return true;
            }
            var side = u.IsAlly ? Enemies : Allies;
            int aim = 0, best = int.MaxValue;
            for (int i = 0; i < side.Count; i++)
            {
                if (side[i].Dead) continue;
                int c = preview ? side[i].Cell : side[i].BeatCell;
                int d = Math.Abs(c - from);
                if (d < best) { best = d; aim = c; }
            }
            if (best > RangeOf(u, def)) return false;
            x0 = aim - def.Splash; x1 = aim + def.Splash;
            if (aim >= from) x1 += def.Pierce; else x0 -= def.Pierce;
            return true;
        }

        /// <summary>
        /// 소켓에 끼운 타일(또는 실행 중인 타일)이 닿을 칸을 미리 본다: 이동 타일은 도착할 칸, 공격 타일은 맞는 칸.
        /// 그 타일보다 앞에 끼운 이동 타일만큼 옮겨 간 자리에서, 다른 유닛은 지금 자리에 그대로 있다고 보고 계산한다. 보여 줄 것이 없으면 false.
        /// </summary>
        public bool Preview(BattleUnit u, BattleTile tile, out int x0, out int x1, out int y0, out int y1)
        {
            x0 = x1 = u.Cell; y0 = 0; y1 = 1;
            if (u.Dead || tile == null) return false;
            int cell = u.Cell;
            if (tile == u.Current)
            {
                if (tile.IsMove) { if (tile.IsJump) { y0 = 2; y1 = 3; } return true; }      // 자리는 출발할 때 이미 옮겨져 있다
            }
            else
            {
                if (!tile.Placed) return false;
                for (int sck = 0; sck < tile.Socket; sck++)
                {
                    var t = u.TileAt(sck);
                    if (t != null && t != u.Current && t.Socket == sck && t.IsMove) cell = StepPreview(u, t, cell);
                }
                if (tile.IsMove)
                {
                    cell = StepPreview(u, tile, cell);
                    x0 = x1 = cell;
                    if (tile.IsJump && tile.MoveChosen) { y0 = 2; y1 = 3; }
                    return true;
                }
            }
            if (tile.Def.Kind != TileKind.Melee && tile.Def.Kind != TileKind.Ranged) return false;
            var foe = NearestFoe(u, cell);
            int facing = foe == null || foe.Cell == cell ? u.Forward : foe.Cell > cell ? 1 : -1;
            return HitArea(u, tile.Def, cell, facing, true, out x0, out x1, out y0, out y1);
        }

        int StepPreview(BattleUnit u, BattleTile t, int cell)
        {
            if (t.IsJump && t.MoveChosen) return cell;
            int next = cell + (t.IsForward || !t.MoveChosen ? u.Forward : -u.Forward);
            var other = UnitAt(next);
            return InField(next) && (other == null || other == u) ? next : cell;
        }

        // ───────── 진행 ─────────

        /// <summary>
        /// 혼자 돌 때(시험용): 자체 박자 시계로 Advance·Beat·Refresh를 부른다.
        /// 맵에서는 World가 모든 교전에 같은 박자를 주므로 이 메서드를 쓰지 않는다.
        /// </summary>
        public void Update(float dt)
        {
            if (Result != BattleResult.Ongoing) return;
            float left = dt;
            while (left > 0f && Result == BattleResult.Ongoing)
            {
                float toBeat = BattleConfig.SocketSeconds - ownClock;
                float step = Math.Min(left, toBeat);
                Advance(step);
                ownClock += step; left -= step;
                if (ownClock >= BattleConfig.SocketSeconds - 1e-5f)
                {
                    ownClock = 0f;
                    if (Beats > 0 && Beats % BattleConfig.Sockets == 0) Refresh();
                    Beat();
                }
            }
        }

        /// <summary>박자 사이의 시간 흐름: 실행 중인 타일의 이동·타격·방어 시간을 진행한다. 박자 경계를 넘기지 않게 불러야 한다.</summary>
        public void Advance(float dt)
        {
            if (Result != BattleResult.Ongoing || dt <= 0f) return;
            Time += dt;
            float left = dt;
            while (left > 0f && Result == BattleResult.Ongoing)
            {
                float step = Math.Min(left, 0.05f);
                left -= step;
                StepUnits(step);
            }
        }

        void StepUnits(float dt)
        {
            foreach (var u in AllUnits)
            {
                if (u.HitFlash > 0f) u.HitFlash -= dt;
                if (u.Dead) continue;
                if (u.GuardTimer > 0f) u.GuardTimer -= dt;
                var t = u.Current;
                if (t == null) continue;
                u.Elapsed += dt;
                float length = t.Def.Cost * BattleConfig.SocketSeconds;
                float p = u.Elapsed / length;
                u.CurrentProgress = p < 0f ? 0f : p > 1f ? 1f : p;

                if (t.IsMove)
                {
                    float k = u.CurrentProgress;
                    u.PosX = u.MoveFrom + (u.MoveTo - u.MoveFrom) * k;
                    u.PosY = u.Jumping ? (float)Math.Sin(Math.PI * k) * BattleConfig.JumpHeight : 0f;
                }
                else if (t.Def.Kind == TileKind.Melee || t.Def.Kind == TileKind.Ranged)
                {
                    // 때리는 순간: 모션을 Hits 등분한 구간마다 끝나기 0.5초 전
                    while (u.HitsDone < t.Def.Hits)
                    {
                        float at = length * (u.HitsDone + 1) / t.Def.Hits - 0.5f * BattleConfig.SocketSeconds;
                        if (u.Elapsed < at) break;
                        u.HitsDone++;
                        Strike(u, t.Def);
                        if (u.Dead || Result != BattleResult.Ongoing) break;
                    }
                }
                if (u.Dead) continue;
                if (u.Elapsed >= length - 1e-4f)
                {
                    u.PosX = u.Cell; u.PosY = 0f;
                    u.Current = null; u.CurrentProgress = 0f;
                }
            }
            CheckResult();
        }

        /// <summary>
        /// 박자 하나: 손이 빈 유닛은 소켓 0번의 타일을 시작하고, 모든 유닛의 소켓 줄이 한 칸 당겨진다.
        /// 양쪽이 번갈아 시작한다 (같은 칸으로 움직이려 할 때 한쪽만 늘 이기지 않게 박자마다 순서를 바꾼다).
        /// </summary>
        public void Beat()
        {
            if (Result != BattleResult.Ongoing) return;
            Beats++;
            foreach (var unit in AllUnits) unit.BeatCell = unit.Cell;      // 원거리 공격이 겨냥할 '1소켓 전의 자리'
            int n = Math.Max(Allies.Count, Enemies.Count);
            bool allyFirst = Beats % 2 == 0;
            for (int i = 0; i < n; i++)
            {
                for (int k = 0; k < 2; k++)
                {
                    var side = (k == 0) == allyFirst ? Allies : Enemies;
                    if (i >= side.Count) continue;
                    var u = side[i];
                    if (u.Dead) continue;
                    if (u.Busy > 0) { u.Busy--; continue; }
                    // AI 유닛의 계획이 비어 있으면 (상대가 늦게 왔거나 계획을 다 썼으면) 남은 손패로 다시 짠다
                    if (!u.PlayerControlled && u.FreeSockets == BattleConfig.Sockets) PlanFor(u);
                    var t = u.TileAt(0);
                    if (t != null && t.Socket == 0) Begin(u, t);
                }
            }
            foreach (var u in AllUnits) if (!u.Dead) u.ShiftSockets();
        }

        void Begin(BattleUnit u, BattleTile t)
        {
            // 앞 타일이 아직 덜 끝났으면 (경계 오차) 마무리한다
            if (u.Current != null) { u.PosX = u.Cell; u.PosY = 0f; }
            u.Hand.Remove(t);
            if (u.UsesMana && t.Def.Mana > 0) u.Mana = Math.Max(0f, u.Mana - t.Def.Mana);      // 예약해 둔 마나가 여기서 실제로 빠진다
            t.Used = true;
            t.Socket = -1;
            u.Current = t;
            u.CurrentProgress = 0f;
            u.Elapsed = 0f;
            u.HitsDone = 0;
            u.Busy = t.Def.Cost - 1;
            var foe = NearestFoe(u, u.Cell);
            if (foe != null && foe.Cell != u.Cell) u.Facing = foe.Cell > u.Cell ? 1 : -1;

            switch (t.Def.Kind)
            {
                case TileKind.Move:
                    // 쓰임새를 정하지 않은 채 실행되면 앞으로 간다. 점프는 제자리에서 위로 뛴다
                    int dir = t.IsForward || !t.MoveChosen ? u.Forward : -u.Forward;
                    int to = u.Cell;
                    if (!t.IsJump && Free(u.Cell + dir)) to = u.Cell + dir;
                    u.MoveFrom = u.Cell; u.MoveTo = to;
                    u.Jumping = t.IsJump;
                    u.Cell = to;      // 자리는 출발할 때 미리 맡아 둔다
                    break;
                case TileKind.Guard:
                    u.GuardTimer = t.Def.GuardTime;
                    u.GuardCut = t.Def.GuardCut;
                    break;
                case TileKind.Heal:
                    float amount = u.Def.MaxHp * t.Def.Power;
                    if (amount > 0f)
                    {
                        u.Heal(amount);
                        if (Healed != null) Healed(u, amount);
                    }
                    if (t.Def.ManaRestore > 0f) u.RestoreMana(u.Def.MaxMana * t.Def.ManaRestore);
                    break;
            }
            if (t.Def.Consumable) u.Deck.Remove(t.Def);
            if (ActionStarted != null) ActionStarted(u, t);
        }

        bool Free(int cell) { return InField(cell) && UnitAt(cell) == null; }

        bool FoeAt(BattleUnit u, int cell)
        {
            var other = UnitAt(cell);
            return other != null && other.IsAlly != u.IsAlly;
        }

        void Strike(BattleUnit u, TileDef def)
        {
            var side = u.IsAlly ? Enemies : Allies;
            var near = NearestFoe(u, u.Cell);
            if (near != null && near.Cell != u.Cell) u.Facing = near.Cell > u.Cell ? 1 : -1;
            int x0, x1, y0, y1;
            bool any = false;
            if (HitArea(u, def, u.Cell, u.Facing, false, out x0, out x1, out y0, out y1))
            {
                float raw = (u.Def.Magic ? u.Def.MagicAttack : u.Def.Attack) * def.Power * BattleConfig.DamageScale * (def.Common ? 1f : u.Def.SkillPower);
                for (int i = 0; i < side.Count; i++)
                {
                    var other = side[i];
                    if (other.Dead) continue;
                    // 그 칸에 있고, 몸(아래 줄 Row와 그 윗줄)이 맞는 줄에 걸쳐 있어야 맞는다. 점프해서 떠 있으면 낮은 공격은 지나간다
                    if (other.Cell < x0 || other.Cell > x1 || other.Row > y1 || other.Row + 1 < y0) continue;
                    Hit(u, other, raw, def);
                    any = true;
                }
            }
            if (!any && Missed != null) Missed(u, def);
        }

        void Hit(BattleUnit attacker, BattleUnit target, float raw, TileDef def)
        {
            float dmg = target.Mitigate(raw, attacker.Def.Magic);
            target.TakeDamage(dmg);
            if (Attacked != null) Attacked(attacker, target, dmg, def);
        }

        void CheckResult()
        {
            if (AllDead(Enemies)) Result = BattleResult.Victory;
            else if (AllDead(Allies)) Result = BattleResult.Defeat;
        }

        static bool AllDead(List<BattleUnit> side)
        {
            if (side.Count == 0) return false;
            for (int i = 0; i < side.Count; i++) if (!side[i].Dead) return false;
            return true;
        }

        internal void RaiseDown(BattleUnit u) { if (Downed != null) Downed(u); }
    }


    /// <summary>프로토타입용 임시 유닛 목록.</summary>
    public static class SampleUnits
    {
        /// <summary>마을 주민 전체. 앞의 세 명이 출전한다.</summary>
        public static UnitDef[] Roster()
        {
            return new[]
            {
                new UnitDef { Name = "방패병", SpriteId = "unit_shieldbearer", Role = Role.Front, Class = "tank", Speed = 1,
                    MaxHp = 1200, Attack = 40, Defense = 35, MagicDefense = 19, AttackInterval = 2.8f, MoveSpeed = 9f,
                    R = 0.45f, G = 0.60f, B = 0.90f },
                new UnitDef { Name = "견습 기사", SpriteId = "unit_squire", Role = Role.Mid, Class = "sword", Speed = 2,
                    MaxHp = 1000, Attack = 62, Defense = 20, MagicDefense = 11, AttackInterval = 3.2f, MoveSpeed = 10f,
                    R = 0.90f, G = 0.35f, B = 0.30f },
                new UnitDef { Name = "마법사", SpriteId = "unit_runecaster", Role = Role.Back, Class = "mage", Speed = 3,
                    MaxHp = 750, Attack = 10, MagicAttack = 52, Magic = true, Defense = 10, MagicDefense = 27, AttackInterval = 2.6f, MoveSpeed = 11f,
                    R = 0.60f, G = 0.45f, B = 0.95f },
                new UnitDef { Name = "쌍검 도적", SpriteId = "unit_dualblade", Role = Role.Mid, Class = "rogue", Speed = 2,
                    MaxHp = 800, Attack = 50, Defense = 10, MagicDefense = 8, AttackInterval = 1.9f, MoveSpeed = 14f,
                    R = 0.35f, G = 0.80f, B = 0.45f },
            };
        }

        public static UnitDef[] Allies()
        {
            var roster = Roster();
            return new[] { roster[0], roster[1], roster[2] };
        }

        public static UnitDef[] Enemies()
        {
            var pool = EnemyPool();
            return new[] { pool[0], pool[1], pool[3] };
        }

        /// <summary>밤마다 몰려오는 적의 종류.</summary>
        public static UnitDef[] EnemyPool()
        {
            return new[]
            {
                new UnitDef { Name = "해골 방패병", SpriteId = "enemy_skeleton_shield", Role = Role.Front, Class = "tank", Speed = 1,
                    MaxHp = 760, Attack = 34, Defense = 30, MagicDefense = 10, AttackInterval = 2.9f, MoveSpeed = 8f,
                    R = 0.80f, G = 0.80f, B = 0.85f },
                new UnitDef { Name = "오우거", SpriteId = "enemy_ogre", Role = Role.Mid, Class = "sword", Speed = 2,
                    MaxHp = 900, Attack = 52, Defense = 18, MagicDefense = 8, AttackInterval = 3.6f, MoveSpeed = 7f,
                    R = 0.75f, G = 0.50f, B = 0.30f },
                new UnitDef { Name = "고블린 약탈자", SpriteId = "enemy_goblin_raider", Role = Role.Mid, Class = "rogue", Speed = 2,
                    MaxHp = 520, Attack = 36, Defense = 8, MagicDefense = 6, AttackInterval = 2.0f, MoveSpeed = 13f,
                    R = 0.55f, G = 0.65f, B = 0.25f },
                new UnitDef { Name = "고블린 궁수", SpriteId = "enemy_goblin_archer", Role = Role.Back, Class = "archer", Speed = 2,
                    MaxHp = 430, Attack = 32, Defense = 6, MagicDefense = 8, AttackInterval = 2.5f, MoveSpeed = 10f,
                    R = 0.45f, G = 0.70f, B = 0.55f },
            };
        }

        /// <summary>땅을 개척하다 마주치는 지하 괴물.</summary>
        public static UnitDef[] CaveMonsters()
        {
            return new[]
            {
                new UnitDef { Name = "땅굴 벌레", SpriteId = "cave_worm", Role = Role.Front, Class = "tank", Speed = 1,
                    MaxHp = 1150, Attack = 44, Defense = 24, MagicDefense = 10, AttackInterval = 3.0f, MoveSpeed = 7f,
                    R = 0.70f, G = 0.45f, B = 0.55f },
                new UnitDef { Name = "동굴 거미", SpriteId = "cave_spider", Role = Role.Mid, Class = "rogue", Speed = 2,
                    MaxHp = 760, Attack = 40, Defense = 6, MagicDefense = 14, AttackInterval = 1.9f, MoveSpeed = 14f,
                    R = 0.35f, G = 0.30f, B = 0.45f },
                new UnitDef { Name = "독버섯 정령", SpriteId = "cave_mushroom", Role = Role.Back, Class = "mage", Speed = 3,
                    MaxHp = 640, Attack = 10, MagicAttack = 42, Magic = true, Defense = 5, MagicDefense = 20, AttackInterval = 2.6f, MoveSpeed = 9f,
                    R = 0.55f, G = 0.80f, B = 0.35f },
            };
        }
    }
}
