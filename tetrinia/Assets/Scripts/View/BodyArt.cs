using UnityEngine;

namespace Tetrinia.View
{
    /// <summary>베이스 바디 한 벌: 서 있는 한 장, 대기 프레임, 걷기 프레임. 크기는 칸 단위.</summary>
    public class BodySprites
    {
        public Sprite Stand;
        public Sprite[] Idle, Walk;
        public float W, H;          // 몸이 차지하는 폭(그림 칸의 가운데 부분)과 키
        public BodyLayer Eyes, Lash, Brow;      // 몸 위에 겹치는 얼굴 그림: 눈색, 눈매, 눈썹 (그림이 없으면 null)

        /// <summary>set: 0 서 있는 한 장, 1 대기, 2 걷기.</summary>
        public Sprite Pick(int set, int index) { return BodyLayer.Pick(Stand, Idle, Walk, set, index); }
    }

    /// <summary>
    /// 몸 위에 겹치는 그림 한 겹. 몸 시트와 똑같은 칸 배치로, 프레임마다 머리가 움직인 만큼 옮겨서 미리 찍어 둔 시트다
    /// (unit_base_woman_eyes / _lash / _brow 와 그 _idle·_walk 판). 그래서 몸과 같은 프레임 번호만 고르면 얼굴에 맞는다.
    /// </summary>
    public class BodyLayer
    {
        public Sprite Stand;
        public Sprite[] Idle, Walk;

        public Sprite Pick(int set, int index) { return Pick(Stand, Idle, Walk, set, index); }

        public static Sprite Pick(Sprite stand, Sprite[] idle, Sprite[] walk, int set, int index)
        {
            var frames = set == 2 ? walk : set == 1 ? idle : null;
            if (frames == null || frames.Length == 0) return stand;
            return frames[((index % frames.Length) + frames.Length) % frames.Length];
        }
    }

    /// <summary>몸 그림에 붙는 얼굴 겹들(눈색 → 눈매 → 눈썹 순서로 위에 쌓인다). 몸의 자식이라 눕히거나 옮기면 같이 따라간다.</summary>
    public class FaceView
    {
        public SpriteRenderer Eyes, Lash, Brow;

        public static FaceView Attach(Transform body, BodySprites b, int order)
        {
            if (b == null || (b.Eyes == null && b.Lash == null && b.Brow == null)) return null;
            var f = new FaceView();
            f.Eyes = Make("Eyes", body, b.Eyes, order, 1);
            f.Lash = Make("Lash", body, b.Lash, order, 2);
            f.Brow = Make("Brow", body, b.Brow, order, 3);
            return f;
        }

        static SpriteRenderer Make(string name, Transform body, BodyLayer layer, int order, int depth)
        {
            if (layer == null) return null;
            var sr = Gfx.SpriteBox(name, body, layer.Stand, Vector2.zero, order);
            sr.transform.localPosition = new Vector3(0f, 0f, -0.01f * depth);     // 같은 순서 안에서는 카메라에 가까운 것이 위에 그려진다
            return sr;
        }

        /// <summary>몸과 같은 프레임을 고르고 색을 입힌다. 눈색에는 눈 색, 눈매에는 피부색(속눈썹은 어두워서 그대로 보인다), 눈썹은 그림 색 그대로.</summary>
        public void Show(BodySprites b, int set, int index, bool flip, Color skin, Color eye, float dim)
        {
            Set(Eyes, b.Eyes, set, index, flip, eye, dim);
            Set(Lash, b.Lash, set, index, flip, skin, dim);
            Set(Brow, b.Brow, set, index, flip, Color.white, dim);
        }

        static void Set(SpriteRenderer sr, BodyLayer layer, int set, int index, bool flip, Color c, float dim)
        {
            if (sr == null || layer == null) return;
            var s = layer.Pick(set, index);
            if (sr.sprite != s) sr.sprite = s;
            sr.flipX = flip;
            sr.color = new Color(c.r * dim, c.g * dim, c.b * dim, 1f);
        }
    }

    /// <summary>
    /// 주민의 맵 그림인 베이스 바디(옷·머리를 입히기 전의 몸)를 불러와 프레임으로 자른다.
    /// 그림은 Resources/Art/Units의 unit_base_woman(서 있는 한 장), unit_base_woman_idle(가로 4프레임), unit_base_woman_walk(4칸 × 4줄, 14프레임).
    /// 한 프레임은 72×144px이고 오른쪽을 본다. 원본이 커서(16px = 1칸이면 키 9칸) 맵에서는 키가 AdultHeight칸이 되게 줄여 그린다.
    /// 피부색은 그림을 바꾸지 않고 SpriteRenderer의 색을 곱해서 입힌다 (Looks.Tint).
    /// 얼굴(눈색·눈매·눈썹)은 몸 위에 따로 겹친다 (BodyLayer, FaceView).
    /// 지금은 여자 몸 한 종류뿐이라 모든 주민이 이 그림을 쓴다. 아이는 같은 그림을 작게 그린다(임시).
    /// </summary>
    public static class BodyArt
    {
        public const int FrameW = 72, FrameH = 144;
        public const int IdleFrames = 4, WalkFrames = 14, WalkCols = 4;
        public const float AdultHeight = 3.0f;         // 맵에서의 키 (칸). 3칸이면 1080p 기본 확대에서 원본 1px = 화면 1px이라 도트가 깨지지 않는다. 더 줄이면 깨진다
        public const float ChildHeight = 2.0f;
        public const float BodyWidthRatio = 0.52f;     // 프레임 폭 가운데 몸이 차지하는 비율 (선택 테두리·클릭 범위)
        public const int FootMargin = 3;               // 프레임 아래쪽의 빈 줄 수 (발이 땅에 닿게 피벗을 올린다)
        public const float IdleFrameTime = 0.45f;      // 대기 한 프레임의 길이 (초)
        // 걷기 프레임 속도 (초당 장 수). 이동 거리와 상관없이 걷는 동안 이 속도로 넘어간다. 게임 안의 '속도 조절' 창에서 바꾼다
        public const float DefaultWalkFps = 10f;
        public static float WalkFps = DefaultWalkFps;
        // 걷기 프레임을 몇 장마다 한 장씩 쓰는지 (1 = 14장 모두, 2 = 한 장씩 건너뛰어 7장, 3 = 두 장씩 건너뛰어 5장).
        // 걷는 박자(한 바퀴에 걸리는 시간)는 그대로 두고 그림만 덜 부드럽게 넘긴다. 도트 애니메이션은 장 수가 적어야 도트답다
        public const int DefaultWalkStep = 2;
        public static int WalkStep = DefaultWalkStep;

        const string StandId = "unit_base_woman", IdleId = "unit_base_woman_idle", WalkId = "unit_base_woman_walk";

        static BodySprites adult, child;
        static bool triedAdult, triedChild;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset() { adult = null; child = null; triedAdult = false; triedChild = false; }

        /// <summary>베이스 바디 한 벌. 그림이 없으면 null (그러면 화면은 예전처럼 직업 그림이나 박스로 그린다).</summary>
        public static BodySprites Get(bool isChild)
        {
            if (isChild)
            {
                if (!triedChild) { triedChild = true; child = Build(ChildHeight); }
                return child;
            }
            if (!triedAdult) { triedAdult = true; adult = Build(AdultHeight); }
            return adult;
        }

        static BodySprites Build(float height)
        {
            float ppu = FrameH / height;
            var idle = Slice(IdleId, IdleFrames, IdleFrames, ppu);
            var walk = Slice(WalkId, WalkFrames, WalkCols, ppu);
            var stand = Slice(StandId, 1, 1, ppu);
            if (stand == null && idle != null) stand = new[] { idle[0] };
            if (stand == null) return null;
            var b = new BodySprites();
            b.Stand = stand[0];
            b.Idle = idle ?? stand;
            b.Walk = walk ?? b.Idle;
            b.Eyes = Layer("_eyes", ppu);
            b.Lash = Layer("_lash", ppu);
            b.Brow = Layer("_brow", ppu);
            b.H = (FrameH - FootMargin) / ppu;
            b.W = FrameW / ppu * BodyWidthRatio;
            return b;
        }

        /// <summary>얼굴 겹 한 벌 (몸 시트 이름 뒤에 suffix가 붙은 파일들). 서 있는 한 장도 대기 시트도 없으면 null.</summary>
        static BodyLayer Layer(string suffix, float ppu)
        {
            var stand = Slice(StandId + suffix, 1, 1, ppu);
            var idle = Slice(IdleId + suffix, IdleFrames, IdleFrames, ppu);
            var walk = Slice(WalkId + suffix, WalkFrames, WalkCols, ppu);
            if (stand == null && idle == null) return null;
            var l = new BodyLayer();
            l.Stand = stand != null ? stand[0] : idle[0];
            l.Idle = idle;
            l.Walk = walk;
            return l;
        }

        /// <summary>시트를 왼쪽 위부터 오른쪽으로, 위에서 아래로 count장 자른다. 그림이 없거나 크기가 모자라면 null.</summary>
        static Sprite[] Slice(string id, int count, int cols, float ppu)
        {
            var sheet = ArtLibrary.Get(id);
            if (sheet == null || sheet.texture == null) return null;
            var tex = sheet.texture;
            int rows = (count + cols - 1) / cols;
            if (tex.width < cols * FrameW || tex.height < rows * FrameH)
            {
                Debug.LogWarning("베이스 바디 그림 " + id + "의 크기가 맞지 않습니다: " + tex.width + "×" + tex.height + " (필요 " + cols * FrameW + "×" + rows * FrameH + ")");
                return null;
            }
            var pivot = new Vector2(0.5f, (float)FootMargin / FrameH);
            var frames = new Sprite[count];
            for (int i = 0; i < count; i++)
            {
                int c = i % cols, r = i / cols;
                var rect = new Rect(c * FrameW, tex.height - (r + 1) * FrameH, FrameW, FrameH);   // 텍스처는 아래쪽이 0
                frames[i] = Sprite.Create(tex, rect, pivot, ppu, 0, SpriteMeshType.FullRect);
                frames[i].name = id + "_" + i;
            }
            return frames;
        }

        public static Color Eye(Village.Villager v)
        {
            float r, g, b;
            Village.Looks.EyeTint(v, out r, out g, out b);
            return new Color(r, g, b, 1f);
        }

        public static Color Skin(Village.Villager v)
        {
            float r, g, b;
            Village.Looks.Tint(v, out r, out g, out b);
            return new Color(r, g, b, 1f);
        }
    }
}
