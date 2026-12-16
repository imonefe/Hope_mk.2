using System.Collections.Generic;

namespace Tetrinia.Battle
{
    public enum TileKind { Move, Melee, Ranged, Guard, Heal }

    /// <summary>이동 타일의 쓰임새. 앞은 상대 진영 쪽, 뒤는 자기 진영 쪽이다. 점프는 제자리에서 위로 뛴다(가로로 움직이지 않는다).</summary>
    public enum MoveMode { Forward = 0, Back = 1, Jump = 2 }

    /// <summary>타일 한 종류의 설계 값. 이름과 수치는 모두 임시다.</summary>
    public class TileDef
    {
        public string Id, Name;
        public TileKind Kind;
        public int Cost = 1;            // 차지하는 소켓 수 (1칸 = 1초)
        public float Power = 1f;        // 공격력 배율 (회복 타일은 최대 체력 대비 비율)
        // 피격 범위. 필드는 가로 × 세로 칸이고, 유닛은 가로 1칸 × 세로 2칸(아래 줄 0 = 하체, 1 = 상체)을 차지한다. 점프하면 2칸 위로 뜬다.
        // 근접: 자기 앞 Reach칸(Back이 있으면 뒤 Back칸도)의 RowLo~RowHi 줄에 있는 적 전부.
        // 원거리: 무기 거리(BaseRange) + RangeBonus 안에서 가장 가까운 적이 '1소켓 전에 서 있던 칸'을 겨냥한다.
        //         그 칸에서 양옆 Splash칸, 날아가는 방향으로 Pierce칸 더, RowLo~RowHi 줄에 있는 적 전부.
        public int Reach = 1;           // 근접: 앞으로 닿는 칸 수
        public int Back;                // 근접: 뒤로 닿는 칸 수 (회전 베기)
        public int RowLo = 0, RowHi = 1;  // 맞는 줄 (0 = 땅). 기본은 서 있는 유닛의 높이
        public int Splash;              // 원거리: 겨냥한 칸의 양옆으로 번지는 칸 수
        public int Pierce;              // 원거리: 겨냥한 칸을 지나 더 나아가는 칸 수
        public int RangeBonus;          // 원거리: 무기 거리에 더하는 칸
        public int Hits = 1;            // 모션 동안 때리는 횟수
        public float GuardTime;         // 방어 지속 시간 (초)
        public float GuardCut;          // 방어 중 받는 피해 감소 비율
        public bool Consumable;         // 소비품: 쓰면 이번 전투의 덱에서 빠진다
        public int Mana;                // 마나 코스트. 직업 스킬만 든다 (기본 공격·공용 방어·포션·이동은 0)
        public float ManaRestore;       // 회복 타일: 최대 마나 대비 채우는 비율 (마나 포션)
        public bool Common;             // 공용 타일
        public float R = 0.8f, G = 0.8f, B = 0.8f;
    }

    /// <summary>손에 들어온 타일 한 장.</summary>
    public class BattleTile
    {
        public TileDef Def;
        public MoveMode Mode;           // 이동 타일일 때만 쓴다
        public bool MoveChosen;         // 이동 타일의 쓰임새를 정했는지. 손패의 이동 타일은 쓰임새가 없는 빈 타일이고, 소켓에 끼울 때 정한다
        public int Socket = -1;         // 끼운 소켓의 첫 칸 (-1이면 손에 있다)
        public bool Used;               // 이번 턴에 실행이 시작됐다
        public int Serial;              // 화면에서 같은 타일을 알아보는 번호

        public bool Placed { get { return Socket >= 0; } }
        public bool IsMove { get { return Def.Kind == TileKind.Move; } }
        public bool IsJump { get { return Mode == MoveMode.Jump; } }
        public bool IsForward { get { return Mode == MoveMode.Forward; } }
    }

    /// <summary>타일 목록과 덱 구성. 프로토타입용 임시 값이다.</summary>
    public static class TileCatalog
    {
        public static readonly TileDef Move = new TileDef { Id = "move", Name = "이동", Kind = TileKind.Move, R = 0.55f, G = 0.75f, B = 0.60f };

        // 공용 타일
        public static readonly TileDef Basic = new TileDef { Id = "basic", Name = "기본 공격", Kind = TileKind.Melee, Power = 1f, Common = true, R = 0.80f, G = 0.78f, B = 0.72f };
        public static readonly TileDef Guard = new TileDef { Id = "guard", Name = "방어", Kind = TileKind.Guard, GuardTime = 2f, GuardCut = 0.5f, Common = true, R = 0.62f, G = 0.72f, B = 0.90f };

        // 소비품 (지상의 자원으로 만든다. 제작은 아직 없어서 전투마다 정해진 수를 준다)
        public static readonly TileDef Potion = new TileDef { Id = "potion", Name = "체력 포션", Kind = TileKind.Heal, Power = 0.25f, Consumable = true, R = 0.92f, G = 0.60f, B = 0.66f };
        // 마나 포션 (임시): 전투 중에 마나를 채우는 유일한 방법. 포션 제작·보유량이 생기기 전까지 전투마다 정해진 수를 준다
        public static readonly TileDef ManaPotion = new TileDef { Id = "mana_potion", Name = "마나 포션", Kind = TileKind.Heal, Power = 0f, ManaRestore = 0.4f, Consumable = true, R = 0.58f, G = 0.70f, B = 0.95f };

        public const int SkillCopies = 3;       // 직업 스킬 한 가지당 타일 수
        public const int BasicCopies = 4, GuardCopies = 2, PotionCopies = 2, ManaPotionCopies = 2;

        /// <summary>직업 스킬의 마나 코스트 (임시): 1초짜리 10, 2초짜리 20, 3초짜리 35.</summary>
        public static int ManaCostOf(int cost) { return cost <= 1 ? 10 : cost == 2 ? 20 : 35; }
        public const int NoClassExtraBasics = 6;  // 직업이 없으면 스킬 대신 기본 공격을 더 받는다

        // 직업 스킬 (범위는 임시 수치). 근접은 Melee(타일, 앞, 뒤, 아래 줄, 위 줄), 원거리는 Shot(타일, 양옆, 관통, 아래 줄, 위 줄)
        static readonly Dictionary<string, TileDef[]> classSkills = new Dictionary<string, TileDef[]>
        {
            { "none", new TileDef[0] },          // 무직·아이: 직업 스킬 없이 공용 타일만
            { "tank", new[] {
                Melee(Skill("tank_bash", "방패 치기", TileKind.Melee, 1, 0.9f, 0), 1, 0, 0, 1),
                GuardSkill("tank_wall", "방패 올리기", 1, 3f, 0.65f),
                Melee(Skill("tank_slam", "내려찍기", TileKind.Melee, 2, 1.8f, 0), 2, 0, 0, 3) } },       // 위로 4줄: 점프한 적도 맞는다
            { "sword", new[] {
                Melee(Skill("sword_slash", "베기", TileKind.Melee, 1, 1.0f, 0), 2, 0, 0, 1),
                Melee(Skill("sword_thrust", "찌르기", TileKind.Melee, 1, 0.85f, 0), 3, 0, 1, 1),        // 상체 높이로 길고 얇게
                Melee(Skill("sword_spin", "회전 베기", TileKind.Melee, 2, 1.3f, 0), 2, 2, 0, 1) } },    // 앞뒤 2칸씩
            { "rogue", new[] {
                Melee(Skill("rogue_stab", "단검", TileKind.Melee, 1, 0.9f, 0), 1, 0, 0, 1),
                Melee(MultiSkill("rogue_flurry", "연속 찌르기", TileKind.Melee, 2, 0.95f, 0, 2), 1, 0, 0, 1),
                Melee(Skill("rogue_vital", "급소 찌르기", TileKind.Melee, 2, 2.1f, 0), 1, 0, 0, 1) } },
            { "mage", new[] {
                Shot(Skill("mage_bolt", "마력탄", TileKind.Ranged, 1, 1.0f, 0), 0, 0, 0, 1),
                Shot(Skill("mage_fire", "화염구", TileKind.Ranged, 2, 1.5f, 0), 1, 0, 0, 2),             // 3 × 3
                Shot(Skill("mage_thunder", "번개", TileKind.Ranged, 3, 3.0f, 1), 0, 2, 0, 4) } },        // 기둥 3칸, 꼭대기까지
            { "archer", new[] {
                Shot(Skill("archer_quick", "속사", TileKind.Ranged, 1, 0.9f, 0), 0, 0, 0, 1),
                Shot(Skill("archer_aim", "조준 사격", TileKind.Ranged, 2, 2.1f, 2), 0, 2, 0, 1),         // 뒤의 적까지 꿰뚫는다
                Shot(MultiSkill("archer_volley", "연사", TileKind.Ranged, 2, 1.0f, 0, 2), 0, 0, 0, 1) } },
        };

        static TileDef Melee(TileDef d, int reach, int back, int rowLo, int rowHi)
        {
            d.Reach = reach; d.Back = back; d.RowLo = rowLo; d.RowHi = rowHi;
            return d;
        }

        static TileDef Shot(TileDef d, int splash, int pierce, int rowLo, int rowHi)
        {
            d.Splash = splash; d.Pierce = pierce; d.RowLo = rowLo; d.RowHi = rowHi;
            return d;
        }

        /// <summary>bonus: 원거리 타일이 무기 거리에 더하는 칸.</summary>
        static TileDef Skill(string id, string name, TileKind kind, int cost, float power, int bonus)
        {
            var d = new TileDef { Id = id, Name = name, Kind = kind, Cost = cost, Power = power, RangeBonus = bonus, Mana = ManaCostOf(cost) };
            if (kind == TileKind.Ranged) { d.R = 0.78f; d.G = 0.66f; d.B = 0.92f; }
            else { d.R = 0.94f; d.G = 0.70f; d.B = 0.55f; }
            return d;
        }

        static TileDef MultiSkill(string id, string name, TileKind kind, int cost, float power, int bonus, int hits)
        {
            var d = Skill(id, name, kind, cost, power, bonus);
            d.Hits = hits;
            return d;
        }

        static TileDef GuardSkill(string id, string name, int cost, float time, float cut)
        {
            return new TileDef { Id = id, Name = name, Kind = TileKind.Guard, Cost = cost, Mana = ManaCostOf(cost), GuardTime = time, GuardCut = cut, R = 0.55f, G = 0.66f, B = 0.95f };
        }

        /// <summary>직업에 맞는 스킬 3가지.</summary>
        public static TileDef[] SkillsOf(UnitDef def)
        {
            TileDef[] skills;
            if (def.Class != null && classSkills.TryGetValue(def.Class, out skills)) return skills;
            return classSkills[def.Role == Role.Front ? "tank" : def.Role == Role.Mid ? "sword" : "archer"];
        }

        /// <summary>덱: 직업 스킬 3가지 × 3장, 공용 타일, 소비품(아군만). 이동 타일은 덱에 넣지 않고 매 턴 속도만큼 따로 준다.</summary>
        public static List<TileDef> BuildDeck(UnitDef def, bool isAlly)
        {
            var deck = new List<TileDef>();
            var skills = SkillsOf(def);
            for (int i = 0; i < skills.Length; i++)
                for (int k = 0; k < SkillCopies; k++) deck.Add(skills[i]);
            int basics = BasicCopies + (skills.Length == 0 ? NoClassExtraBasics : 0);
            for (int k = 0; k < basics; k++) deck.Add(Basic);
            for (int k = 0; k < GuardCopies; k++) deck.Add(Guard);
            if (isAlly) for (int k = 0; k < PotionCopies; k++) deck.Add(Potion);
            if (isAlly) for (int k = 0; k < ManaPotionCopies; k++) deck.Add(ManaPotion);     // 마나는 아군만 쓴다
            return deck;
        }
    }
}
