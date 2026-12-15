using System.Collections.Generic;

namespace Tetrinia.Battle
{
    public enum TileKind { Move, Melee, Ranged, Guard, Heal }

    /// <summary>이동 타일의 쓰임새. 앞은 상대 진영 쪽, 뒤는 자기 진영 쪽이다.</summary>
    public enum MoveMode { Forward = 0, Back = 1, JumpForward = 2, JumpBack = 3 }

    /// <summary>타일 한 종류의 설계 값. 이름과 수치는 모두 임시다.</summary>
    public class TileDef
    {
        public string Id, Name;
        public TileKind Kind;
        public int Cost = 1;            // 차지하는 소켓 수 (1칸 = 1초)
        public float Power = 1f;        // 공격력 배율 (회복 타일은 최대 체력 대비 비율)
        public int Range = 0;           // 닿는 거리 (칸)를 따로 정할 때만. 0이면 유닛의 무기 거리(BaseRange) + RangeBonus
        public int RangeBonus;          // 무기 거리에 더하는 칸 (찌르기, 조준 사격처럼 조금 더 멀리 닿는 기술)
        public int Hits = 1;            // 모션 동안 때리는 횟수
        public bool Area;               // 근접: 닿는 적 전부. 원거리: 맞은 적의 바로 옆 칸까지
        public float GuardTime;         // 방어 지속 시간 (초)
        public float GuardCut;          // 방어 중 받는 피해 감소 비율
        public bool Consumable;         // 소비품: 쓰면 이번 전투의 덱에서 빠진다
        public bool Common;             // 공용 타일
        public float R = 0.8f, G = 0.8f, B = 0.8f;
    }

    /// <summary>손에 들어온 타일 한 장.</summary>
    public class BattleTile
    {
        public TileDef Def;
        public MoveMode Mode;           // 이동 타일일 때만 쓴다
        public int Socket = -1;         // 끼운 소켓의 첫 칸 (-1이면 손에 있다)
        public bool Used;               // 이번 턴에 실행이 시작됐다
        public int Serial;              // 화면에서 같은 타일을 알아보는 번호

        public bool Placed { get { return Socket >= 0; } }
        public bool IsMove { get { return Def.Kind == TileKind.Move; } }
        public bool IsJump { get { return Mode == MoveMode.JumpForward || Mode == MoveMode.JumpBack; } }
        public bool IsForward { get { return Mode == MoveMode.Forward || Mode == MoveMode.JumpForward; } }
    }

    /// <summary>타일 목록과 덱 구성. 프로토타입용 임시 값이다.</summary>
    public static class TileCatalog
    {
        public static readonly TileDef Move = new TileDef { Id = "move", Name = "이동", Kind = TileKind.Move, R = 0.55f, G = 0.75f, B = 0.60f };

        // 공용 타일
        public static readonly TileDef Basic = new TileDef { Id = "basic", Name = "기본 공격", Kind = TileKind.Melee, Range = 0, Power = 1f, Common = true, R = 0.80f, G = 0.78f, B = 0.72f };
        public static readonly TileDef Guard = new TileDef { Id = "guard", Name = "방어", Kind = TileKind.Guard, GuardTime = 2f, GuardCut = 0.5f, Common = true, R = 0.62f, G = 0.72f, B = 0.90f };

        // 소비품 (지상의 자원으로 만든다. 제작은 아직 없어서 전투마다 정해진 수를 준다)
        public static readonly TileDef Potion = new TileDef { Id = "potion", Name = "포션", Kind = TileKind.Heal, Power = 0.25f, Consumable = true, R = 0.92f, G = 0.60f, B = 0.66f };

        public const int SkillCopies = 3;       // 직업 스킬 한 가지당 타일 수
        public const int BasicCopies = 4, GuardCopies = 2, PotionCopies = 2;
        public const int NoClassExtraBasics = 6;  // 직업이 없으면 스킬 대신 기본 공격을 더 받는다

        static readonly Dictionary<string, TileDef[]> classSkills = new Dictionary<string, TileDef[]>
        {
            { "none", new TileDef[0] },          // 무직·아이: 직업 스킬 없이 공용 타일만
            { "tank", new[] {
                Skill("tank_bash", "방패 치기", TileKind.Melee, 1, 0.9f, 0),
                GuardSkill("tank_wall", "방패 올리기", 1, 3f, 0.65f),
                Skill("tank_slam", "내려찍기", TileKind.Melee, 2, 2.0f, 0) } },
            { "sword", new[] {
                Skill("sword_slash", "베기", TileKind.Melee, 1, 1.15f, 0),
                Skill("sword_thrust", "찌르기", TileKind.Melee, 1, 0.85f, 1),
                AreaSkill("sword_spin", "회전 베기", TileKind.Melee, 2, 1.5f, 0) } },
            { "rogue", new[] {
                Skill("rogue_stab", "단검", TileKind.Melee, 1, 0.9f, 0),
                MultiSkill("rogue_flurry", "연속 찌르기", TileKind.Melee, 2, 0.95f, 0, 2),
                Skill("rogue_vital", "급소 찌르기", TileKind.Melee, 2, 2.1f, 0) } },
            { "mage", new[] {
                Skill("mage_bolt", "마력탄", TileKind.Ranged, 1, 1.0f, 0),
                AreaSkill("mage_fire", "화염구", TileKind.Ranged, 2, 1.7f, 0),
                Skill("mage_thunder", "번개", TileKind.Ranged, 3, 3.4f, 1) } },
            { "archer", new[] {
                Skill("archer_quick", "속사", TileKind.Ranged, 1, 0.9f, 0),
                Skill("archer_aim", "조준 사격", TileKind.Ranged, 2, 2.1f, 2),
                MultiSkill("archer_volley", "연사", TileKind.Ranged, 2, 1.0f, 0, 2) } },
        };

        /// <summary>bonus: 무기 거리에 더하는 칸 (공격 거리는 들고 있는 무기가 정한다).</summary>
        static TileDef Skill(string id, string name, TileKind kind, int cost, float power, int bonus)
        {
            var d = new TileDef { Id = id, Name = name, Kind = kind, Cost = cost, Power = power, RangeBonus = bonus };
            if (kind == TileKind.Ranged) { d.R = 0.78f; d.G = 0.66f; d.B = 0.92f; }
            else { d.R = 0.94f; d.G = 0.70f; d.B = 0.55f; }
            return d;
        }

        static TileDef AreaSkill(string id, string name, TileKind kind, int cost, float power, int range)
        {
            var d = Skill(id, name, kind, cost, power, range);
            d.Area = true;
            return d;
        }

        static TileDef MultiSkill(string id, string name, TileKind kind, int cost, float power, int range, int hits)
        {
            var d = Skill(id, name, kind, cost, power, range);
            d.Hits = hits;
            return d;
        }

        static TileDef GuardSkill(string id, string name, int cost, float time, float cut)
        {
            return new TileDef { Id = id, Name = name, Kind = TileKind.Guard, Cost = cost, GuardTime = time, GuardCut = cut, R = 0.55f, G = 0.66f, B = 0.95f };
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
            return deck;
        }
    }
}
