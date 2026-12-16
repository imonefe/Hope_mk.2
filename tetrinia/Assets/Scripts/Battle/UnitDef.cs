namespace Tetrinia.Battle
{
    /// <summary>진형에서 서는 줄. 탱커는 앞, 검사·도적은 중간, 마법사·궁수는 뒤.</summary>
    public enum Role { Front = 0, Mid = 1, Back = 2 }

    /// <summary>유닛 한 명의 설계 값.</summary>
    public class UnitDef
    {
        public string Name;
        public Role Role = Role.Mid;

        /// <summary>직업: tank, sword, rogue, mage, archer. 덱에 들어가는 스킬 3가지를 정한다. 비어 있으면 줄(Role)에 맞는 기본 직업.</summary>
        public string Class;

        /// <summary>속도 = 한 턴에 받는 이동 타일 수. 전열 1, 후열 2~3. 타일에 영향을 주는 능력치는 이것 하나뿐이다.</summary>
        public int Speed = 2;

        public float MaxHp = 1000f;
        public float MaxMana = 100f;          // 최대 마나 (임시 고정값. 나중에 '마나 감응도' 능력치가 정한다). 아군의 직업 스킬 타일이 쓴다
        public float Attack = 40f;
        public float Defense = 20f;           // 물리 피해를 줄인다
        public float MagicAttack = 0f;        // 마법 속성 유닛(Magic)의 공격력
        public float MagicDefense = 10f;      // 마법 피해를 줄인다

        /// <summary>타일 속성: 마법이면 MagicAttack으로 때리고 상대의 MagicDefense로 막는다. 아니면 Attack과 Defense.</summary>
        public bool Magic;

        /// <summary>직업 스킬 타일의 위력 배율. 직업 레벨이 오르면 커진다 (공용 타일에는 적용되지 않는다).</summary>
        public float SkillPower = 1f;

        // 마을 맵에서만 쓰는 값 (심층전투와는 상관없다)
        public float AttackInterval = 2.8f;   // 성벽을 치거나 성벽 너머로 쏘는 간격
        public float MoveSpeed = 10f;         // 맵에서 걷는 빠르기

        // 도트 그림 이름 (Assets/Resources/Art/Units/이름.png). 그림이 없으면 아래 색의 박스로 그린다.
        public string SpriteId;

        // 임시 박스 색
        public float R = 1f, G = 1f, B = 1f;

        /// <summary>무기(들고 있는 아이템)가 정하는 공격 거리 (칸). 0이면 줄에 따른 기본값을 쓴다 (적은 대개 0).</summary>
        public int Range;

        /// <summary>공격이 닿는 거리 (칸). 무기가 정한 값, 없으면 앞줄 1·가운데 2·뒷줄 6. 대부분의 타일이 이 거리를 쓴다.</summary>
        public int BaseRange { get { return Range > 0 ? Range : Role == Role.Front ? 1 : Role == Role.Mid ? 2 : 10; } }

        /// <summary>3칸 넘게 닿으면 떨어져서 싸운다 (적에게 너무 붙지 않고, 성벽 너머로 지원 사격을 한다).</summary>
        public bool Ranged { get { return BaseRange >= 3; } }

        public string RoleName
        {
            get { return Role == Role.Front ? "앞줄" : Role == Role.Mid ? "가운데" : "뒷줄"; }
        }

        public string ClassName
        {
            get
            {
                switch (Class)
                {
                    case "tank": return "탱커";
                    case "sword": return "검사";
                    case "rogue": return "도적";
                    case "mage": return "마법사";
                    case "archer": return "궁수";
                    default: return RoleName;
                }
            }
        }

        /// <summary>체력과 공격력만 배율만큼 키운 복사본 (밤이 깊어진 날의 적, 유적의 수호 크리처). 배율이 1이면 자기 자신.</summary>
        public UnitDef Scaled(float hp, float attack)
        {
            if (hp == 1f && attack == 1f) return this;
            var copy = (UnitDef)MemberwiseClone();
            copy.MaxHp = MaxHp * hp;
            copy.Attack = Attack * attack;
            return copy;
        }
    }

    /// <summary>수치 조정용 상수 모음. 모두 테스트용 출발값이다.</summary>
    public static class BattleConfig
    {
        // 전투 필드: 옆에서 본 한 줄 (맵 위에서 교전 가운데를 중심으로 놓인다. 칸 하나 = World.BattleCellWidth)
        // 칸은 가로세로 1.5(유닛의 몸 폭). 유닛은 가로 1칸 × 세로 2칸을 차지한다
        public const int FieldWidth = 26, FieldHeight = 5;

        // 턴과 소켓
        public const int Sockets = 10;               // 두루마리의 소켓 수, 그리고 손패를 새로 받는 주기(박자 수)
        public const float SocketSeconds = 1f;       // 소켓 한 칸 = 1박자 = 1초 (월드 턴)
        public const int HandSize = 10;              // 손패를 받을 때마다 덱에서 뽑는 타일 수 (이동 타일 제외)

        // 이동
        public const float JumpHeight = 2f;          // 점프할 때 제자리에서 위로 뜨는 높이 (칸). 점프는 가로로 움직이지 않는다

        // 진형: 아군은 왼쪽, 적은 오른쪽. 앞줄·가운데·뒷줄이 처음 서는 칸 (아군 기준, 적은 좌우 반전)
        public static readonly int[] StartCell = { 10, 7, 4 };

        // 피해
        public const float DamageScale = 0.6f;       // 모든 공격에 곱하는 값 (전투 길이 조절용)

        // AI
        public const float PotionAt = 0.45f;         // 체력이 이 비율 아래면 포션을 먼저 쓴다
        public const float ManaPotionAt = 0.3f;      // 마나가 이 비율 아래면 마나 포션을 쓴다
    }
}
