using System;
using System.Collections.Generic;
using Tetrinia.Battle;

namespace Tetrinia.Village
{
    /// <summary>
    /// 주민의 능력치 여섯 가지. 힘 → 공격력, 지능 → 마법 공격력, 체력 → 최대 체력,
    /// 민첩 → 속도(100당 이동 타일 1장, 상한 없음), 강인함 → 방어, 정신력 → 마법 방어.
    /// </summary>
    public enum Stat { Strength = 0, Intellect = 1, Vitality = 2, Agility = 3, Toughness = 4, Spirit = 5 }

    /// <summary>능력치가 자라는 활동. 활동마다 오르는 능력치가 다르다.</summary>
    public enum Activity { Dig, Gather, Build, Combat, Training, School, Church, Dining, Playground, Forge }

    /// <summary>
    /// 직업 하나. 직업은 성인이 받은 직업 아이템이 정한다. 줄(Role), 덱의 스킬 3가지(TileCatalog),
    /// 타일 속성(물리/마법), 기본 수치가 직업마다 다르다. 속도는 직업이 아니라 민첩이 정한다. 수치는 모두 임시 값이다.
    /// </summary>
    public class ClassInfo
    {
        public string Id, Name, Item;
        public Role Role;
        public bool Magic;              // 이 직업의 타일은 마법 속성 (지능으로 때리고 정신력으로 막는다). 아니면 물리 (힘과 강인함)
        public float BaseHp, BaseAttack, BaseMagicAttack, BaseDefense, BaseMagicDefense;
        public string SpriteId;         // 임시: 직업별 맵 도트 그림 (나중에 부위 조합 그림으로 바뀐다)
        public int Range = 1;           // 이 직업의 아이템(무기)이 닿는 거리 (칸)
    }

    /// <summary>직업, 능력치 성장, 주민 한 명의 전투 수치 계산을 모아 둔다. 모두 임시 값이다.</summary>
    public static class People
    {
        public const int ChildDays = 5;                 // 이 일수가 지나면 성인이 된다 (아침마다 하루씩)
        public const float ChildGrowth = 2f;            // 유년기의 능력치 성장 배율
        public const int StatCount = 6;
        public static readonly string[] StatNames = { "힘", "지능", "체력", "민첩", "강인함", "정신력" };
        public static readonly string[] StatEffects = { "공격력", "마법 공격력", "최대 체력", "속도", "방어", "마법 방어" };

        // 능력치 1당 전투 수치. 능력치는 수백 단위다 (민첩 100 = 이동 타일 1장)
        public const float HpPerVitality = 4f;
        public const float AttackPerStrength = 0.2f;
        public const float MagicPerIntellect = 0.25f;
        public const float DefensePerToughness = 0.12f;
        public const float MagicDefensePerSpirit = 0.12f;
        public const float AgilityPerSpeed = 100f;
        public const float WorkPerPoint = 0.003f;       // 작업 속도: 기준 100에서 1당 0.3%씩 (최소 0.3배)

        // 직업 경험치: 그 직업으로 전투나 작업을 한 초. 레벨 = 1 + √(경험치 ÷ 60), 최대 10
        public const float ExpPerLevel = 60f;
        public const int MaxClassLevel = 10;
        public const float SkillPowerPerLevel = 0.06f;  // 직업 레벨 1당 직업 스킬 타일의 위력 +6%

        public static readonly ClassInfo None = new ClassInfo
        {
            Id = "none", Range = 1, Name = "무직", Item = null, Role = Role.Mid,
            BaseHp = 400f, BaseAttack = 8f, BaseDefense = 0f, BaseMagicDefense = 0f,
        };

        /// <summary>직업 아이템을 주면 정해지는 직업. 순서가 곧 창고의 아이템 번호다.</summary>
        public static readonly ClassInfo[] Classes =
        {
            new ClassInfo { Id = "tank", Range = 1, Name = "탱커", Item = "방패", Role = Role.Front,
                BaseHp = 600f, BaseAttack = 14f, BaseDefense = 18f, BaseMagicDefense = 8f, SpriteId = "unit_shieldbearer" },
            new ClassInfo { Id = "sword", Range = 2, Name = "검사", Item = "검", Role = Role.Mid,
                BaseHp = 520f, BaseAttack = 30f, BaseDefense = 6f, BaseMagicDefense = 4f, SpriteId = "unit_squire" },
            new ClassInfo { Id = "rogue", Range = 1, Name = "도적", Item = "단검", Role = Role.Mid,
                BaseHp = 420f, BaseAttack = 24f, BaseDefense = 2f, BaseMagicDefense = 2f, SpriteId = "unit_dualblade" },
            new ClassInfo { Id = "mage", Range = 8, Name = "마법사", Item = "지팡이", Role = Role.Back, Magic = true,
                BaseHp = 380f, BaseAttack = 5f, BaseMagicAttack = 10f, BaseDefense = 2f, BaseMagicDefense = 10f, SpriteId = "unit_runecaster" },
            new ClassInfo { Id = "archer", Range = 12, Name = "궁수", Item = "활", Role = Role.Back,
                BaseHp = 400f, BaseAttack = 20f, BaseDefense = 2f, BaseMagicDefense = 2f, SpriteId = "unit_archer" },
        };

        public static ClassInfo ClassOf(string id)
        {
            for (int i = 0; i < Classes.Length; i++) if (Classes[i].Id == id) return Classes[i];
            return None;
        }

        public static int ClassIndex(string id)
        {
            for (int i = 0; i < Classes.Length; i++) if (Classes[i].Id == id) return i;
            return -1;
        }

        /// <summary>활동 1초에 오르는 능력치 (성인 기준). 아이는 ChildGrowth배. 시설은 아이만 쓴다.</summary>
        static readonly float[][] Rates =
        {
            //        힘     지능   체력   민첩   강인함 정신력
            new[] { 0.10f, 0f,    0.05f, 0f,    0f,    0f    },   // 땅 파기
            new[] { 0f,    0f,    0.05f, 0.08f, 0f,    0f    },   // 수집
            new[] { 0.04f, 0f,    0f,    0f,    0.10f, 0f    },   // 성벽 쌓기
            new[] { 0f,    0f,    0.04f, 0f,    0.03f, 0.03f },   // 전투 (+ 직업의 공격 능력치)
            new[] { 0.15f, 0f,    0f,    0f,    0f,    0f    },   // 훈련장
            new[] { 0f,    0.15f, 0f,    0f,    0f,    0f    },   // 학교
            new[] { 0f,    0f,    0f,    0f,    0f,    0.15f },   // 교회
            new[] { 0f,    0f,    0.15f, 0f,    0f,    0f    },   // 식당
            new[] { 0f,    0f,    0f,    0.15f, 0f,    0f    },   // 놀이터
            new[] { 0f,    0f,    0f,    0f,    0.15f, 0f    },   // 대장간
        };
        public const float CombatMainRate = 0.10f;      // 전투: 물리 직업은 힘, 마법 직업은 지능

        public static float Rate(Activity a, Stat s) { return Rates[(int)a][(int)s]; }

        /// <summary>민첩 100당 이동 타일 1장. 상한은 없고, 최소 1장.</summary>
        public static int SpeedOf(int agility) { return Math.Max(1, (int)(agility / AgilityPerSpeed)); }

        /// <summary>전투에서 자라는 공격 능력치: 마법 직업은 지능, 그 밖은 힘.</summary>
        public static Stat AttackStat(ClassInfo c) { return c.Magic ? Stat.Intellect : Stat.Strength; }

        public static int ClassLevel(float exp)
        {
            int lv = 1 + (int)Math.Sqrt(Math.Max(0f, exp) / ExpPerLevel);
            return lv > MaxClassLevel ? MaxClassLevel : lv;
        }

        /// <summary>다음 레벨까지 필요한 경험치 (최대 레벨이면 0).</summary>
        public static float ExpForLevel(int level)
        {
            float k = level - 1;
            return k * k * ExpPerLevel;
        }

        /// <summary>주민의 지금 능력치와 직업으로 전투용 정의를 만든다.</summary>
        public static UnitDef BuildDef(Villager v)
        {
            var c = v.Class;
            var d = new UnitDef();
            d.Name = v.Name;
            d.Class = v.Child ? "none" : c.Id;
            d.Role = c.Role;
            d.Range = v.Child ? 1 : c.Range;          // 공격 거리는 들고 있는 아이템(무기)이 정한다
            d.Speed = SpeedOf(v.StatValue(Stat.Agility));
            d.Magic = c.Magic;
            d.MaxHp = Math.Max(100f, c.BaseHp + HpPerVitality * v.StatValue(Stat.Vitality));
            d.Attack = Math.Max(5f, c.BaseAttack + AttackPerStrength * v.StatValue(Stat.Strength));
            d.MagicAttack = Math.Max(0f, c.BaseMagicAttack + MagicPerIntellect * v.StatValue(Stat.Intellect));
            d.Defense = Math.Max(0f, c.BaseDefense + DefensePerToughness * v.StatValue(Stat.Toughness));
            d.MagicDefense = Math.Max(0f, c.BaseMagicDefense + MagicDefensePerSpirit * v.StatValue(Stat.Spirit));
            d.AttackInterval = c.Role == Role.Back ? 2.6f : 2.8f;
            d.MoveSpeed = v.Child ? 8f : 10f;
            d.SkillPower = 1f + SkillPowerPerLevel * (v.ClassLevelOf(c.Id) - 1);
            d.SpriteId = v.Child ? null : v.SpriteId ?? c.SpriteId;
            d.R = v.R; d.G = v.G; d.B = v.B;
            return d;
        }
    }

    /// <summary>
    /// 외형 커스터마이징. 지금은 피부색과 눈 색이 있다 (머리·옷은 그림이 생기면 여기에 더한다).
    /// 피부색은 베이스 바디 그림의 중간 톤(BaseR·G·B)을 기준으로, 고른 색과의 비율만큼 그림 전체에 곱해서 입힌다.
    /// 곱하기라서 기준보다 밝게는 못 만든다: 가장 밝은 피부가 그림 원본이다.
    /// </summary>
    public static class Looks
    {
        // 베이스 바디 그림에서 가장 넓은 중간 톤 (228, 196, 182)
        public const float BaseR = 228f / 255f, BaseG = 196f / 255f, BaseB = 182f / 255f;

        /// <summary>고를 수 있는 피부색 (임시 목록). 앞의 NaturalCount개는 새 주민이 무작위로 받는 색이고, 그 뒤는 플레이어만 고를 수 있다.</summary>
        public static readonly string[] SkinNames = { "살구", "창백", "복숭아", "꿀빛", "올리브", "구릿빛", "갈색", "짙은 갈색", "흑갈색", "흑단", "회청", "연녹" };
        public static readonly int[][] Skins =
        {
            new[] { 228, 196, 182 }, new[] { 216, 194, 182 }, new[] { 228, 186, 164 }, new[] { 222, 180, 150 },
            new[] { 204, 172, 134 }, new[] { 196, 146, 112 }, new[] { 166, 118, 88 }, new[] { 132, 90, 68 },
            new[] { 98, 66, 52 }, new[] { 72, 50, 42 }, new[] { 170, 180, 182 }, new[] { 168, 190, 150 },
        };
        public const int NaturalCount = 10;

        // 눈 색: 눈색 그림(회색)의 중간 톤을 EyeBase 밝기로 맞춰 두고, 고른 색 ÷ EyeBase를 곱한다. 그래서 색의 각 값은 200을 넘지 않게 고른다
        public const float EyeBase = 200f / 255f;
        public static readonly string[] EyeNames = { "갈색", "짙은 갈색", "호박", "녹색", "청록", "하늘", "파랑", "남색", "보라", "분홍", "빨강", "회색" };
        public static readonly int[][] Eyes =
        {
            new[] { 150, 95, 60 }, new[] { 96, 62, 44 }, new[] { 200, 150, 60 }, new[] { 90, 160, 90 },
            new[] { 70, 170, 160 }, new[] { 110, 170, 200 }, new[] { 70, 110, 200 }, new[] { 60, 70, 150 },
            new[] { 140, 90, 190 }, new[] { 200, 120, 160 }, new[] { 190, 60, 60 }, new[] { 150, 150, 155 },
        };

        public static void SetEye(Villager v, int index)
        {
            var c = Eyes[Math.Max(0, Math.Min(Eyes.Length - 1, index))];
            v.EyeR = c[0] / 255f; v.EyeG = c[1] / 255f; v.EyeB = c[2] / 255f;
        }

        public static int EyeIndex(Villager v)
        {
            for (int i = 0; i < Eyes.Length; i++)
                if (Math.Abs(Eyes[i][0] / 255f - v.EyeR) < 0.004f && Math.Abs(Eyes[i][1] / 255f - v.EyeG) < 0.004f && Math.Abs(Eyes[i][2] / 255f - v.EyeB) < 0.004f) return i;
            return -1;
        }

        /// <summary>눈색 그림에 곱할 색 (0~1).</summary>
        public static void EyeTint(Villager v, out float r, out float g, out float b)
        {
            r = Math.Max(0f, Math.Min(1f, v.EyeR / EyeBase));
            g = Math.Max(0f, Math.Min(1f, v.EyeG / EyeBase));
            b = Math.Max(0f, Math.Min(1f, v.EyeB / EyeBase));
        }

        public static void SetSkin(Villager v, int index)
        {
            var c = Skins[Math.Max(0, Math.Min(Skins.Length - 1, index))];
            v.SkinR = c[0] / 255f; v.SkinG = c[1] / 255f; v.SkinB = c[2] / 255f;
        }

        /// <summary>지금 피부색이 목록의 몇 번째인지 (목록에 없는 색이면 -1).</summary>
        public static int SkinIndex(Villager v)
        {
            for (int i = 0; i < Skins.Length; i++)
                if (Math.Abs(Skins[i][0] / 255f - v.SkinR) < 0.004f && Math.Abs(Skins[i][1] / 255f - v.SkinG) < 0.004f && Math.Abs(Skins[i][2] / 255f - v.SkinB) < 0.004f) return i;
            return -1;
        }

        /// <summary>베이스 바디 그림에 곱할 색 (0~1).</summary>
        public static void Tint(Villager v, out float r, out float g, out float b)
        {
            r = Math.Max(0f, Math.Min(1f, v.SkinR / BaseR));
            g = Math.Max(0f, Math.Min(1f, v.SkinG / BaseG));
            b = Math.Max(0f, Math.Min(1f, v.SkinB / BaseB));
        }
    }

    public enum FacilityType { Lodging = 0, Training = 1, School = 2, Church = 3, Dining = 4, Playground = 5, Forge = 6, Guild = 7, RelicVault = 8 }

    /// <summary>플레이어가 지상이나 지하(열린 땅 한 칸)에 짓는 시설.</summary>
    public class Facility
    {
        public FacilityType Type;
        public int Level = -1;              // -1 = 지상, 0부터는 지하 층
        public float X;                     // 가운데 (지하는 그 칸의 가운데)
        public Tile Tile;                   // 지하 시설이 차지한 칸
        public StudyJob Job;                // 아이들이 일하는 중이면 그 일

        public FacilityInfo Info { get { return Facilities.Info(Type); } }
    }

    public class FacilityInfo
    {
        public FacilityType Type;
        public string Name, ArtId, Work;    // Work: 아이가 하는 일의 이름 (숙소는 null)
        public float Width, Height;         // 지상에 지을 때의 크기 (칸)
        public int[] Cost;                  // 나무, 돌, 철
        public int Slots;                   // 숙소: 재울 수 있는 인원, 그 밖: 일하는 아이 수
        public bool Unique;                 // 하나만 지을 수 있고, 지상에만 짓는다 (길드, 유물 창고)
        public Activity Activity;
        public float R, G, B;
    }

    public static class Facilities
    {
        public static readonly FacilityInfo[] All =
        {
            new FacilityInfo { Type = FacilityType.Lodging, Name = "숙소", ArtId = "bld_lodging", Width = 9f, Height = 6f,
                Cost = new[] { 10, 0, 0 }, Slots = 4, R = 0.62f, G = 0.5f, B = 0.38f },
            new FacilityInfo { Type = FacilityType.Training, Name = "훈련장", ArtId = "bld_training", Work = "훈련", Width = 9f, Height = 6f,
                Cost = new[] { 8, 4, 0 }, Slots = 2, Activity = Activity.Training, R = 0.5f, G = 0.52f, B = 0.58f },
            new FacilityInfo { Type = FacilityType.School, Name = "학교", ArtId = "bld_school", Work = "공부", Width = 9f, Height = 6f,
                Cost = new[] { 10, 6, 0 }, Slots = 2, Activity = Activity.School, R = 0.55f, G = 0.62f, B = 0.45f },
            new FacilityInfo { Type = FacilityType.Church, Name = "교회", ArtId = "bld_church", Work = "기도", Width = 7f, Height = 7f,
                Cost = new[] { 4, 12, 0 }, Slots = 2, Activity = Activity.Church, R = 0.78f, G = 0.74f, B = 0.85f },
            new FacilityInfo { Type = FacilityType.Dining, Name = "식당", ArtId = "bld_dining", Work = "식사", Width = 8f, Height = 5f,
                Cost = new[] { 10, 4, 0 }, Slots = 2, Activity = Activity.Dining, R = 0.85f, G = 0.62f, B = 0.45f },
            new FacilityInfo { Type = FacilityType.Playground, Name = "놀이터", ArtId = "bld_playground", Work = "놀이", Width = 8f, Height = 4f,
                Cost = new[] { 8, 0, 0 }, Slots = 2, Activity = Activity.Playground, R = 0.55f, G = 0.78f, B = 0.55f },
            new FacilityInfo { Type = FacilityType.Forge, Name = "대장간", ArtId = "bld_forge", Work = "망치질", Width = 8f, Height = 6f,
                Cost = new[] { 4, 8, 2 }, Slots = 2, Activity = Activity.Forge, R = 0.55f, G = 0.45f, B = 0.42f },
            new FacilityInfo { Type = FacilityType.Guild, Name = "길드", ArtId = "bld_guild", Width = 10.5f, Height = 7f,
                Cost = new[] { 15, 5, 0 }, Unique = true, R = 0.78f, G = 0.62f, B = 0.3f },
            new FacilityInfo { Type = FacilityType.RelicVault, Name = "유물 창고", ArtId = "bld_relic", Width = 7f, Height = 7f,
                Cost = new[] { 10, 10, 0 }, Unique = true, R = 0.58f, G = 0.46f, B = 0.6f },
        };

        public static FacilityInfo Info(FacilityType t) { return All[(int)t]; }

        public static string CostText(FacilityInfo f)
        {
            string s = "";
            for (int i = 0; i < f.Cost.Length; i++)
                if (f.Cost[i] > 0) s += (s.Length > 0 ? " " : "") + World.ResourceNames[i] + " " + f.Cost[i];
            return s.Length > 0 ? s : "무료";
        }
    }

    /// <summary>시설에서 아이들이 하는 일 (훈련, 공부, 기도). 능력치가 자라고, 밤에는 쉰다.</summary>
    public class StudyJob : Job
    {
        public Facility Facility;
        public override string Label { get { return Facility.Info.Work; } }
    }

    /// <summary>길드의 토벌 의뢰: 파 놓은 땅에 남아 있는 지하 괴물을 물리친다.</summary>
    public class HuntJob : Job
    {
        public Tile Tile;
        public int EntryLevel;
        public float EntryX;
        public Encounter Fight;
        public override string Label { get { return "토벌"; } }
    }
}
