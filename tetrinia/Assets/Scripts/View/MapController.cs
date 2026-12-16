using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using Tetrinia.Battle;
using Tetrinia.Village;

namespace Tetrinia.View
{
    /// <summary>
    /// 마을 맵 화면. 땅을 옆에서 자른 단면으로, 지상에는 마을이 있고 지하는 지형 수정 모드에서 파야 열린다.
    /// 밤이 되면 지상 양쪽에서 적이 몰려오고, 주민과 적이 닿으면 맵 위에서 격돌 연출과 체력만 보인다.
    /// 규칙은 전부 World에 있고, 이 클래스는 그리기와 입력만 맡는다.
    /// 도트 그림(ArtLibrary)이 있는 항목은 그림으로, 없는 항목은 임시 색 박스로 그린다. 그림이 하나도 없어도 똑같이 돌아간다.
    /// </summary>
    public class MapController : MonoBehaviour
    {
        public GameFlow Flow;

        const float SurfaceY = World.SurfaceY;
        const float HpBarWidth = 1.6f;
        const float VillagerW = 1.4f, VillagerH = 2.8f;     // 그림이 없을 때의 박스 크기. 그림이 있으면 그림 크기(16px = 1칸, 캐릭터 32×48px = 2×3칸)
        const float RaiderW = 1.5f, RaiderH = 2.9f;
        const float ChildW = 1.1f, ChildH = 2.0f;           // 아이 (그림은 아직 없다)
        const float Px = 1f / ArtLibrary.PixelsPerUnit;     // 도트 한 점
        const float StepLength = 0.5f;                      // 걸을 때 이만큼 갈 때마다 1px 통통 튄다
        const float ArtHalfWidth = World.MapHalfWidth + 40f; // 땅 타일 그림을 까는 범위 (그 바깥은 색 박스)
        const float ChunkWidth = 40f;                       // 반복 타일을 이 폭으로 나눠 깐다

        // 그리는 순서 (클수록 앞)
        const int OrderSky = -26, OrderSkyArt = -25, OrderSun = -24, OrderClouds = -23, OrderFar = -22, OrderMid = -21,
                  OrderSoil = -17, OrderSoilArt = -16,
                  OrderBedrock = -15, OrderBedrockArt = -14, OrderGrass = -13, OrderGrassArt = -12;
        const float MinZoom = 4f, MaxZoom = 70f;            // 카메라 세로 절반 크기 (작을수록 확대)
        const float NameZoomLimit = 24f;                    // 이보다 멀어지면 이름표를 숨긴다

        static readonly Color DaySky = new Color(0.36f, 0.56f, 0.78f);
        static readonly Color DuskSky = new Color(0.86f, 0.5f, 0.34f);
        static readonly Color NightSky = new Color(0.05f, 0.06f, 0.15f);
        static readonly Color SelectColor = new Color(1f, 0.85f, 0.25f);
        static readonly Color CaveColor = new Color(0.12f, 0.11f, 0.13f);
        static readonly Color PanelBack = new Color(0.06f, 0.07f, 0.1f, 0.93f);
        static readonly Color ButtonGold = new Color(0.75f, 0.6f, 0.1f, 0.95f);
        static readonly Color ButtonGray = new Color(0.25f, 0.25f, 0.28f, 0.95f);
        static readonly Color ButtonBlue = new Color(0.22f, 0.36f, 0.55f, 0.95f);
        static readonly Color ButtonRed = new Color(0.55f, 0.22f, 0.2f, 0.95f);
        static readonly Color ButtonDark = new Color(0.14f, 0.15f, 0.19f, 0.95f);
        static readonly Color[] ResourceColors =
        {
            new Color(0.59f, 0.38f, 0.2f),    // 나무
            new Color(0.6f, 0.6f, 0.63f),     // 돌
            new Color(0.47f, 0.6f, 0.76f),    // 철
        };

        // 성벽 블록의 재료별 색: 윗면(밝게), 몸통, 몸통(조금 어둡게), 아랫면·이음매(어둡게)
        const int WallCellPx = 10;                      // 성벽 블록 한 칸 = 10×10px (World.WallHalfWidth와 맞춘다)
        static readonly Color32[][] WallPalettes =
        {
            new[] { new Color32(198, 144, 86, 255), new Color32(158, 104, 58, 255), new Color32(144, 94, 52, 255), new Color32(98, 62, 34, 255) },
            new[] { new Color32(198, 198, 204, 255), new Color32(154, 154, 162, 255), new Color32(142, 142, 152, 255), new Color32(92, 92, 104, 255) },
            new[] { new Color32(186, 214, 238, 255), new Color32(126, 160, 198, 255), new Color32(114, 148, 186, 255), new Color32(66, 90, 122, 255) },
        };

        class EntityView
        {
            public Transform Root;
            public SpriteRenderer Body, Outline, HpBack, HpFill;
            public SpriteRenderer[] Frame;        // 그림이 있을 때의 선택 테두리 (네 변)
            public bool HasArt;
            public float W, H;                    // 서 있을 때의 크기 (칸)
            public float LastX = float.NaN, Walked;
            public bool Moving, FaceLeft, Lying;
            public bool Seen;
            public string Key;                    // 그림이 바뀌면(아이가 자라거나 직업이 바뀌면) 다시 만든다
            public BodySprites Anim;              // 주민의 베이스 바디 (대기·걷기 프레임). 적과 박스는 null
            public FaceView Face;                 // 몸 위의 얼굴 겹 (눈색·눈매·눈썹)
            public float IdleTime;                // 대기 동작의 시간 (시간이 멈추면 같이 멈춘다)
            public float WalkTime;                // 걷기 동작의 시간 (움직이는 동안만 흐르고, 배속을 따른다)
        }

        class TileView
        {
            public SpriteRenderer Cave, Floor, Shaft, Ladder, Highlight, ProgBack, ProgFill, Mark;
        }

        class NodeView
        {
            public SpriteRenderer Body, Trunk;
            public bool HasArt;
            public float W, H;                    // 가득 찼을 때의 크기 (칸)
        }

        class FacilityView
        {
            public Transform Root;
            public SpriteRenderer Body;
            public float H;                       // 이름표를 띄울 높이 (바닥에서)
        }

        class WallView
        {
            public Texture2D Tex;
            public Color32[] Buf;
            public SpriteRenderer Cells, HpBack, HpFill;
            public int LastKey = -1;
            public float Top;                     // 쌓인 가장 높은 줄의 윗변 (바닥에서, 칸)
        }


        enum PanelKind { None, Battle, Guild, Tile, Gather, Wall, Entrance, Relics, Facility, Hunt, People, Roster, Menu }

        // 유적 레이어: 기지 위에 어두운 막을 깔고 방 Ruin.Width × Ruin.Height 칸을 그린다. 방 한 칸 = 땅 타일 한 칸 (가로 TileWidth, 세로 층 간격)
        const float RoomW = World.TileWidth, RoomH = World.RowSpacing;
        const float RoomInset = 1.2f;                       // 방 사이 벽 두께
        const float RuinCamSize = 14f;                      // 레이어를 열 때의 확대 (방 4줄이 다 보이게)
        const int OrderVeil = 50, OrderRuinFrame = 51, OrderRuinRoom = 52, OrderRuinUnit = 55;

        // 팔레트(ArtRef/palette.png)의 색
        static readonly Color FogColor = Hex(0x2b3048);
        static readonly Color FightColor = Hex(0xb86f7c);
        static readonly Color RelicColor = Hex(0xecd193);
        static readonly Color EntranceColor = Hex(0xecd193);

        static Color Hex(uint v, float a = 1f)
        {
            return new Color(((v >> 16) & 255) / 255f, ((v >> 8) & 255) / 255f, (v & 255) / 255f, a);
        }

        class RuinUnit
        {
            public UnitDef Def;
            public Transform Root;
            public SpriteRenderer Body;
            public bool HasArt, IsBody;
            public BodySprites Anim;
            public FaceView Face;
            public float W, H;
        }

        class RuinLayer
        {
            public Ruin Ruin;
            public Vector2 Origin;
            public Transform Root;
            public SpriteRenderer[,] Rooms;
            public SpriteRenderer[,] DoorsRight, DoorsDown;
            public readonly List<RuinUnit> Units = new List<RuinUnit>();
        }

        World world;
        readonly Dictionary<object, EntityView> entityViews = new Dictionary<object, EntityView>();
        readonly Dictionary<Encounter, SpriteRenderer> sparks = new Dictionary<Encounter, SpriteRenderer>();
        readonly Dictionary<Tile, TileView> tileViews = new Dictionary<Tile, TileView>();
        readonly Dictionary<ResourceNode, NodeView> nodeViews = new Dictionary<ResourceNode, NodeView>();
        readonly Dictionary<Wall, WallView> wallViews = new Dictionary<Wall, WallView>();
        readonly Dictionary<Facility, FacilityView> facilityViews = new Dictionary<Facility, FacilityView>();
        readonly List<Facility> scratchFacilities = new List<Facility>();
        SpriteRenderer ghost;                                        // 지을 시설의 미리보기
        readonly List<SpriteRenderer> shotViews = new List<SpriteRenderer>();
        readonly List<object> scratch = new List<object>();
        readonly List<Encounter> scratchEncounters = new List<Encounter>();
        SpriteRenderer sky, sun, moon, nightShade, dropMarker;
        bool sunArt, moonArt;

        // 카메라: 마우스 휠로 확대·축소, 가운데 버튼 드래그나 방향키로 이동
        float camX, camY, camSize = Ui.HalfHeight;

        // 선택과 드래그
        readonly List<Villager> selection = new List<Villager>();
        Villager pressed;
        Vector2 pressWorld, pressGui;
        bool dragging, boxing;

        // 화면 위쪽에 뜨는 창: 전투 현황, 길드, 땅 파기, 시설, 토벌, 주민
        PanelKind panelKind;
        Encounter panelFight;
        Tile panelTile;
        ResourceNode panelNode;
        Wall panelWall;
        Facility panelFacility;
        Villager panelPerson;                                        // 자세한 캐릭터 시트에서 보는 주민
        Villager cardPerson;                                         // 왼쪽 아래 작은 카드에 보이는 주민
        Villager lookPerson;                                         // 외형을 정하는 창에 떠 있는 주민 (없으면 null)
        bool lookEditing;                                            // true = 실험용 맵에서 고치는 중(취소 가능), false = 새 주민이라 꼭 정해야 한다
        float lookR, lookG, lookB;                                   // 취소하면 돌아갈 원래 피부색
        float lookEyeR, lookEyeG, lookEyeB;                          // 취소하면 돌아갈 원래 눈 색
        bool tuneOpen, tuneHeld;                                     // 속도 조절 창이 열려 있는지, 창 안에서 누른 채인지
        int tuneDrag = -1;                                           // 끌고 있는 막대 (0 이동 속도, 1 걷기 프레임, -1 없음)
        int wallMaterial;                                            // 성벽 창에서 고른 재료
        readonly List<Villager> draft = new List<Villager>();        // 슬롯에 넣어 둔 주민
        readonly List<Villager> candidates = new List<Villager>();   // 슬롯에 넣을 수 있는 주민

        // 유적
        RuinLayer layer;
        Expedition lastExpedition;
        RuinRoom hoverRoom;
        bool closedThisFrame;                                        // 유적 레이어가 이 프레임에 닫혔다
        int lastSpeed = 1;                                           // 멈춤을 풀 때 돌아갈 배속
        string notice;                                               // 화면 가운데에 잠깐 뜨는 알림
        float noticeTime;

        // ───────── 준비 ─────────

        void Start()
        {
            scroll.DrawPortrait = DrawBattlePortrait;
            Ui.SetupCamera();
            world = Flow.World;
            LoadTune();
            camX = Flow.MapCamX; camY = Flow.MapCamY; camSize = Flow.MapCamSize;
            var root = transform;

            float mapW = World.MapHalfWidth * 2f + 300f;     // 화면을 멀리 빼도 빈틈이 보이지 않게 넉넉히
            sky = Gfx.Box("Sky", root, new Vector2(0f, SurfaceY + 150f), new Vector2(mapW, 300f), DaySky, OrderSky);

            var sunSprite = ArtLibrary.Get("sky_sun");
            sunArt = sunSprite != null;
            sun = sunArt ? Gfx.SpriteBox("Sun", root, sunSprite, Vector2.zero, OrderSun)
                         : Gfx.Box("Sun", root, Vector2.zero, new Vector2(1.6f, 1.6f), new Color(1f, 0.9f, 0.5f), OrderSun);
            var moonSprite = ArtLibrary.Get("sky_moon");
            moonArt = moonSprite != null;
            moon = moonArt ? Gfx.SpriteBox("Moon", root, moonSprite, Vector2.zero, OrderSun)
                           : Gfx.Box("Moon", root, Vector2.zero, new Vector2(1.2f, 1.2f), new Color(0.85f, 0.88f, 1f), OrderSun);
            // 배경 그림 (근경·중경·원경). 다섯 장이 다 있으면 그 그림으로, 없으면 예전의 먼 산 그림과 색 박스로 그린다
            backdrop = BuildBackdrop(root);
            var far = backdrop ? null : ArtLibrary.Get("bg_far");
            if (far != null) Gfx.Tiled("FarHills", root, far, new Vector2(0f, SurfaceY), new Vector2(ArtHalfWidth * 2f, ArtLibrary.Size(far).y), OrderFar);

            // 땅: 색 박스를 깔고, 그림이 있으면 그 위에 타일을 반복해 덮는다
            float bedrockTop = World.LevelY(World.Rows - 1) - 1.2f;   // 팔 수 있는 땅의 아래 끝
            if (backdrop)
            {
                // 근경 그림이 잔디와 돌층을 그리므로, 그 아래 땅속은 그림의 맨 아래 색으로 잇는다
                Gfx.Box("Soil", root, new Vector2(0f, SurfaceY - 150f), new Vector2(mapW, 300f), BackdropSoil, OrderSoil);
                Gfx.Box("Bedrock", root, new Vector2(0f, bedrockTop - 150f), new Vector2(mapW, 300f), new Color(0.04f, 0.09f, 0.11f), OrderBedrock);
            }
            else
            {
                Gfx.Box("Soil", root, new Vector2(0f, SurfaceY - 150f), new Vector2(mapW, 300f), new Color(0.27f, 0.19f, 0.13f), OrderSoil);
                Gfx.Box("Grass", root, new Vector2(0f, SurfaceY - 0.15f), new Vector2(mapW, 0.3f), new Color(0.3f, 0.55f, 0.25f), OrderGrass);
                Gfx.Box("Bedrock", root, new Vector2(0f, bedrockTop - 150f), new Vector2(mapW, 300f), new Color(0.13f, 0.1f, 0.09f), OrderBedrock);
                TiledStrip("SoilArt", "tile_soil", SurfaceY, SurfaceY - bedrockTop, OrderSoilArt);
                TiledStrip("BedrockArt", "tile_bedrock", bedrockTop, 20f, OrderBedrockArt);
                TiledStrip("GrassArt", "tile_grass_top", SurfaceY, 0f, OrderGrassArt);
            }

            // 맵의 양쪽 끝 표시
            Gfx.Box("EdgeL", root, new Vector2(-World.MapHalfWidth, SurfaceY + 1.5f), new Vector2(0.4f, 3f), new Color(0.5f, 0.2f, 0.2f), -6);
            Gfx.Box("EdgeR", root, new Vector2(World.MapHalfWidth, SurfaceY + 1.5f), new Vector2(0.4f, 3f), new Color(0.5f, 0.2f, 0.2f), -6);

            // 신상: 플레이어(이 세계의 신)의 상. 처음부터 있는 유일한 건물이고 적이 노리는 곳이다
            var core = ArtLibrary.Get("bld_core");
            if (core != null) { Gfx.SpriteBox("Core", root, core, new Vector2(0f, SurfaceY), -5); coreHeight = ArtLibrary.Size(core).y; }
            else Gfx.Box("Core", root, new Vector2(0f, SurfaceY + 1.25f), new Vector2(2.4f, 2.5f), new Color(1f, 0.62f, 0.2f), -5);

            // 길드·유물 창고를 포함한 모든 건물은 플레이어가 짓는 시설이라 SyncFacilities가 그린다.
            dropMarker = Gfx.Box("DropMarker", root, Vector2.zero, new Vector2(1.4f, 0.2f), SelectColor, 20);
            dropMarker.enabled = false;
            ghost = Gfx.Box("Ghost", root, Vector2.zero, Vector2.one, new Color(0.4f, 1f, 0.5f, 0.35f), 21);
            ghost.enabled = false;

            // 밤의 어둠: 맵 전체를 덮는 반투명 막
            nightShade = Gfx.Box("NightShade", root, Vector2.zero, new Vector2(1200f, 800f), new Color(0.02f, 0.03f, 0.12f, 0f), 40);
        }

        /// <summary>
        /// 지상 전체 폭에 걸쳐 타일 그림을 반복해 깐다. top이 위 변, height가 높이(0이면 타일 한 줄)다.
        /// 높이는 타일 높이의 배수로 올려서 위 변에서 타일이 딱 맞게 시작하게 하고, 넘친 아래쪽은 다음 층이 덮는다.
        /// 한 판에 타일이 너무 많지 않게 ChunkWidth 폭으로 나눈다. 그림이 없으면 아무것도 하지 않는다.
        /// </summary>
        void TiledStrip(string name, string artId, float top, float height, int order)
        {
            var art = ArtLibrary.Get(artId);
            if (art == null) return;
            var tile = ArtLibrary.Size(art);
            float h = height <= 0f ? tile.y : Mathf.Ceil(height / tile.y - 0.001f) * tile.y;
            float chunk = Mathf.Max(tile.x, Mathf.Round(ChunkWidth / tile.x) * tile.x);
            int count = Mathf.CeilToInt(ArtHalfWidth * 2f / chunk);
            float left = -count * chunk / 2f;
            var g = Gfx.Group(name, transform, Vector2.zero);
            for (int i = 0; i < count; i++)
                Gfx.Tiled(name, g, art, new Vector2(left + chunk * (i + 0.5f), top - h / 2f), new Vector2(chunk, h), order);
        }

        readonly SettingsPanel settings = new SettingsPanel();
        readonly BattleScroll scroll = new BattleScroll();

        // ───────── 배경 그림: 하늘, 구름, 먼 언덕(원경), 들판(중경), 땅(근경) ─────────

        // 그림 한 장(2172×724px)을 가로 40칸(기본 화면 폭)으로 깐다. 세 그림은 같은 캔버스라 같은 자리에 겹치면 맞는다.
        const float BackdropW = 40f, BackdropH = BackdropW * 724f / 2172f;
        const float BackdropBottom = SurfaceY - BackdropH * (724f - 512f) / 724f;   // 그림의 512번째 줄이 지표면
        const float CloudSpeed = 0.35f;                     // 구름이 흐르는 빠르기 (칸/초, 1배속 기준)
        const float CloudParallax = 0.92f, HillParallax = 0.85f, MidParallax = 0.45f;   // 카메라를 따라오는 정도 (1에 가까울수록 멀리 있다)
        static readonly Color BackdropSkyTop = new Color(185f / 255f, 214f / 255f, 207f / 255f);
        static readonly Color BackdropSoil = new Color(20f / 255f, 42f / 255f, 50f / 255f);

        class BackdropLayer
        {
            public Transform Root;
            public float Parallax;
            public SpriteRenderer[] Parts;
        }

        bool backdrop;
        SpriteRenderer skyArt, skyHigh;
        float coreHeight = 2.8f;                             // 신상 그림의 높이 (이름표를 그 위에 띄운다)

        // 하늘: 배경 그림 위로 SkyExtra칸을 더 쌓고, 위로 갈수록 조금 짙은 청록이 된다. 카메라는 SkyTop까지 올라갈 수 있다
        const float SkyExtra = 28f;
        const float SkyTop = BackdropBottom + BackdropH + SkyExtra;
        static readonly Color SkyZenith = new Color(0.52f, 0.70f, 0.72f);
        BackdropLayer cloudLayer, hillLayer, midLayer, nearLayer;
        float cloudScroll;

        bool BuildBackdrop(Transform root)
        {
            var skySprite = ArtLibrary.Get("bg_sky");
            var clouds = ArtLibrary.Get("bg_clouds");
            var hills = ArtLibrary.Get("bg_hills");
            var mid = ArtLibrary.Get("bg_mid");
            var near = ArtLibrary.Get("bg_near");
            if (skySprite == null || clouds == null || hills == null || mid == null || near == null) return false;

            // 하늘: 세로 그러데이션 한 줄을 화면 폭보다 넓게 늘여 카메라에 붙인다
            skyArt = Gfx.SpriteBox("SkyArt", root, skySprite, new Vector2(0f, BackdropBottom), OrderSkyArt);
            var size = ArtLibrary.Size(skySprite);
            skyArt.transform.localScale = new Vector3(400f / size.x, BackdropH / size.y, 1f);

            // 그림 위의 높은 하늘: 그림 맨 위 색에서 천정 색으로 가는 세로 그러데이션을 코드로 만든다
            const int steps = 64;
            var tex = new Texture2D(1, steps, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Bilinear;
            tex.wrapMode = TextureWrapMode.Clamp;
            for (int y = 0; y < steps; y++)
            {
                float t = y / (steps - 1f);
                tex.SetPixel(0, y, Color.Lerp(BackdropSkyTop, SkyZenith, t * t * (3f - 2f * t)));
            }
            tex.Apply();
            var high = Sprite.Create(tex, new Rect(0, 0, 1, steps), new Vector2(0.5f, 0f), 1f);
            skyHigh = Gfx.SpriteBox("SkyHigh", root, high, new Vector2(0f, BackdropBottom + BackdropH), OrderSkyArt);
            skyHigh.transform.localScale = new Vector3(400f, SkyExtra / steps, 1f);

            cloudLayer = BuildLayer(root, "Clouds", clouds, CloudParallax, OrderClouds, 7);
            hillLayer = BuildLayer(root, "Hills", hills, HillParallax, OrderFar, 5);
            midLayer = BuildLayer(root, "Mid", mid, MidParallax, OrderMid, 7);
            nearLayer = BuildLayer(root, "Near", near, 0f, OrderGrassArt, 10);
            return true;
        }

        /// <summary>
        /// 그림을 좌우로 2×half+1장 이어 붙인다. 한 장 걸러 좌우로 뒤집어서 이음매가 보이지 않게 한다
        /// (그림의 왼쪽 끝과 오른쪽 끝이 서로 이어지지 않아도 된다).
        /// </summary>
        BackdropLayer BuildLayer(Transform root, string name, Sprite sprite, float parallax, int order, int half)
        {
            var layer = new BackdropLayer();
            layer.Root = Gfx.Group(name, root, new Vector2(0f, BackdropBottom));
            layer.Parallax = parallax;
            layer.Parts = new SpriteRenderer[half * 2 + 1];
            float k = BackdropW / ArtLibrary.Size(sprite).x;
            for (int i = -half; i <= half; i++)
            {
                var sr = Gfx.SpriteBox(name, layer.Root, sprite, new Vector2(i * (BackdropW - 0.02f), 0f), order);
                sr.transform.localScale = new Vector3(k, k, 1f);
                sr.flipX = (i & 1) != 0;
                layer.Parts[i + half] = sr;
            }
            return layer;
        }

        /// <summary>
        /// 매 프레임: 먼 그림일수록 카메라를 많이 따라오게 해서 깊이감을 주고(패럴랙스), 구름은 천천히 흘려보낸다.
        /// 시간이 멈춰 있으면 구름도 멈춘다. 해 질 녘에는 살짝 붉게, 밤에는 어둡게 물들인다.
        /// </summary>
        void SyncBackdrop(float dark, float dusk)
        {
            if (!backdrop) return;
            float period = (BackdropW - 0.02f) * 2f;         // 뒤집힌 장까지 두 장이 한 주기
            cloudScroll = Mathf.Repeat(cloudScroll + CloudSpeed * Flow.Speed * Time.deltaTime, period);

            skyArt.transform.localPosition = new Vector3(camX, BackdropBottom, 0f);
            skyHigh.transform.localPosition = new Vector3(camX, BackdropBottom + BackdropH, 0f);
            cloudLayer.Root.localPosition = new Vector3(camX * cloudLayer.Parallax + cloudScroll, BackdropBottom, 0f);
            hillLayer.Root.localPosition = new Vector3(camX * hillLayer.Parallax, BackdropBottom, 0f);
            midLayer.Root.localPosition = new Vector3(camX * midLayer.Parallax, BackdropBottom, 0f);

            var tint = Color.Lerp(Color.white, new Color(1f, 0.82f, 0.74f), dusk * 0.6f);
            float k = Mathf.Lerp(1f, 0.72f, dark);
            tint = new Color(tint.r * k, tint.g * k, tint.b * k, 1f);
            sky.color = new Color(SkyZenith.r * tint.r, SkyZenith.g * tint.g, SkyZenith.b * tint.b, 1f);   // 하늘 꼭대기보다 더 위
            skyArt.color = tint;
            skyHigh.color = tint;
            Tint(cloudLayer, tint); Tint(hillLayer, tint); Tint(midLayer, tint); Tint(nearLayer, tint);
        }

        static void Tint(BackdropLayer layer, Color c)
        {
            for (int i = 0; i < layer.Parts.Length; i++) layer.Parts[i].color = c;
        }

        // ───────── 매 프레임 ─────────

        void Update()
        {
            if (Flow.World != world) return;          // 세계가 새로 만들어졌다 (이 화면은 곧 닫힌다)

            var kb = Keyboard.current;
            UpdateCamera(kb);
            if (world.Fallen)
            {
                if (kb != null && kb.rKey.wasPressedThisFrame) Flow.NewGame();
                else if (kb != null && kb.escapeKey.wasPressedThisFrame) Flow.ShowTitle();
                return;
            }

            // 설정 창이 열려 있으면 클릭은 설정 창만 받는다
            if (settings.Open)
            {
                Vector2 sg, sw;
                if (kb != null && kb.escapeKey.wasPressedThisFrame) { settings.Open = false; GameSettings.Save(); }
                else if (Ui.Clicked(out sg, out sw)) settings.Click(sg);
                return;
            }

            // 시간: P 멈춤/다시, 1·2·3 배속
            if (kb != null && !world.AwaitingOmen)
            {
                if (kb.pKey.wasPressedThisFrame) Flow.Speed = Flow.Speed == 0 ? lastSpeed : 0;
                if (kb.digit1Key.wasPressedThisFrame) Flow.Speed = 1;
                if (kb.digit2Key.wasPressedThisFrame) Flow.Speed = 2;
                if (kb.digit3Key.wasPressedThisFrame) Flow.Speed = 3;
                if (GameFlow.DevMode && kb.digit4Key.wasPressedThisFrame) Flow.Speed = 5;      // 개발자 전용
                if (GameFlow.DevMode && kb.digit5Key.wasPressedThisFrame) Flow.Speed = 10;
                if (Flow.Speed > 0) lastSpeed = Flow.Speed;
            }
            if (noticeTime > 0f) noticeTime -= Time.unscaledDeltaTime;
            closedThisFrame = false;
            SyncRuin();
            ValidatePanel();
            scroll.Validate();
            if (scroll.IsOpen && (Flow.TerrainMode || Flow.RuinView)) scroll.Close();

            if (world.Notices.Count > 0)
            {
                notice = world.Notices[world.Notices.Count - 1];
                noticeTime = 5f;
                world.Notices.Clear();
            }

            HandleMouse(kb);
            DrawSky();
            SyncTiles();
            SyncNodes();
            SyncWalls();
            SyncFacilities();
            UpdateGhost();
            SyncEntities();
            SyncSparks();
            SyncShots();
        }

        // ───────── 카메라: 확대·축소와 이동 ─────────

        void UpdateCamera(Keyboard kb)
        {
            var mouse = Mouse.current;
            float aspect = Mathf.Max(0.1f, Ui.Cam.aspect);

            if (mouse != null)
            {
                // 마우스 휠: 커서가 가리키는 곳을 중심으로 확대·축소
                float wheel = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(wheel) > 0.01f && !scroll.MouseOver())      // 전투 조작판 위에서는 휠이 손패를 스크롤한다
                {
                    Vector2 gui, before, after;
                    Ui.MousePosition(out gui, out before);
                    camSize = Mathf.Clamp(camSize * (wheel > 0f ? 0.87f : 1.15f), MinZoom, MaxZoom);
                    Ui.SetView(camX, camY, camSize);
                    Ui.MousePosition(out gui, out after);
                    camX += before.x - after.x;
                    camY += before.y - after.y;
                }

                // 가운데 버튼 드래그: 화면 이동
                if (mouse.middleButton.isPressed)
                {
                    Vector2 delta = mouse.delta.ReadValue();
                    float ppu = Screen.height / (2f * camSize);
                    camX -= delta.x / ppu;
                    camY -= delta.y / ppu;
                }
            }

            if (kb != null)
            {
                float pan = camSize * 1.6f * Time.unscaledDeltaTime;
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) camX -= pan;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) camX += pan;
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed) camY += pan;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed) camY -= pan;
                if (kb.spaceKey.wasPressedThisFrame)
                {
                    if (Flow.RuinView && layer != null) { camX = layer.Origin.x; camY = layer.Origin.y; camSize = RuinCamSize; }   // 유적 한가운데로
                    else { camX = 0f; camY = 0f; camSize = Ui.HalfHeight; }   // 신상으로
                }
            }

            // 맵 밖으로 나가지 않게 한다 (아래로는 팔 수 있는 가장 깊은 층까지, 위로는 하늘 꼭대기까지)
            float limitX = Mathf.Max(0f, World.MapHalfWidth - camSize * aspect);
            camX = Mathf.Clamp(camX, -limitX, limitX);
            float bottom = World.LevelY(World.Rows - 1) - 2.5f, top = SkyTop;
            float minY = bottom + camSize, maxY = top - camSize;
            camY = minY > maxY ? (bottom + top) / 2f : Mathf.Clamp(camY, minY, maxY);
            Ui.SetView(camX, camY, camSize);
            Flow.MapCamX = camX; Flow.MapCamY = camY; Flow.MapCamSize = camSize;
        }

        // ───────── 입력: 선택, 드래그 이동, 창 ─────────

        void ClosePanel()
        {
            panelKind = PanelKind.None;
            panelFight = null; panelTile = null; panelNode = null; panelWall = null; panelFacility = null;
            draft.Clear();
        }

        /// <summary>전투 중인 유닛의 두루마리를 연다 (유적 안의 교전은 현황 창으로).</summary>
        void OpenScroll(Encounter e, bool ally, int index)
        {
            if (e == null || e.Finished || index < 0) return;
            if (e.InRuin) { OpenFightPanel(e); return; }
            var side = ally ? e.Sim.Allies : e.Sim.Enemies;
            if (index >= side.Count || side[index].Dead) return;
            ClosePanel();
            cardPerson = null;
            scroll.Open(e, side[index]);
        }

        /// <summary>두루마리의 초상화: 아군은 캐릭터 시트와 같은 초상화, 적은 그림의 윗부분.</summary>
        void DrawBattlePortrait(Rect r, Encounter e, BattleUnit u)
        {
            if (u.IsAlly && u.Index < e.Villagers.Count) { DrawPortrait(r, e.Villagers[u.Index]); return; }
            Ui.Fill(r, new Color(0.04f, 0.04f, 0.06f, 1f));
            var inner = new Rect(r.x + 4f, r.y + 4f, r.width - 8f, r.height - 8f);
            Ui.Fill(inner, new Color(u.Def.R * 0.35f + 0.1f, u.Def.G * 0.35f + 0.1f, u.Def.B * 0.35f + 0.12f, 1f));
            var art = ArtLibrary.Get(u.Def.SpriteId);
            if (art != null && art.texture != null)
            {
                var tr = art.textureRect;
                float tw = art.texture.width, th = art.texture.height;
                float cropH = tr.height * 0.66f;
                var uv = new Rect(tr.x / tw, (tr.y + tr.height - cropH) / th, tr.width / tw, cropH / th);
                float k = Mathf.Min(inner.width / tr.width, inner.height / cropH);
                float dw = tr.width * k, dh = cropH * k;
                // 적은 왼쪽(아군 쪽)을 보게 뒤집는다
                GUI.DrawTextureWithTexCoords(new Rect(inner.x + (inner.width + dw) / 2f, inner.y + inner.height - dh, -dw, dh), art.texture, uv);
                return;
            }
            Ui.Fill(new Rect(inner.x + inner.width * 0.2f, inner.y + inner.height * 0.25f, inner.width * 0.6f, inner.height * 0.75f), new Color(u.Def.R, u.Def.G, u.Def.B));
            GUI.Label(inner, "<b>" + u.Def.Name + "</b>", Ui.Small);
        }

        void OpenFightPanel(Encounter e)
        {
            ClosePanel();
            panelKind = PanelKind.Battle; panelFight = e;
        }

        /// <summary>창이 보여 주던 대상이 사라졌으면 창을 닫는다.</summary>
        void ValidatePanel()
        {
            if (panelKind == PanelKind.Battle && (panelFight == null || panelFight.Finished)) ClosePanel();
            if (panelKind == PanelKind.Tile)
            {
                if (panelTile == null || panelTile.State == TileState.Open) ClosePanel();
                else if (panelTile.State == TileState.Soil && !(Flow.TerrainMode && Flow.TerrainTool < 0)) ClosePanel();
            }
            if (panelKind == PanelKind.Entrance && (panelTile == null || !panelTile.RuinEntrance)) ClosePanel();
            if (panelKind == PanelKind.Hunt && (panelTile == null || (!world.Infested(panelTile) && panelTile.Hunt == null))) ClosePanel();
            if ((panelKind == PanelKind.Facility || panelKind == PanelKind.Guild) && (panelFacility == null || !world.Buildings.Contains(panelFacility))) ClosePanel();
            if (panelKind == PanelKind.People && (panelPerson == null || !world.Villagers.Contains(panelPerson))) ClosePanel();
            if (cardPerson != null && !world.Villagers.Contains(cardPerson)) cardPerson = null;
            if (lookPerson != null && !world.Villagers.Contains(lookPerson)) { world.ConfirmLook(lookPerson); lookPerson = null; }
            for (int i = draft.Count - 1; i >= 0; i--) if (!World.Movable(draft[i])) draft.RemoveAt(i);
            for (int i = selection.Count - 1; i >= 0; i--) if (selection[i].Hidden) selection.RemoveAt(i);
            candidates.Clear();
            bool workPanel = panelKind == PanelKind.Tile || panelKind == PanelKind.Gather || panelKind == PanelKind.Wall
                          || panelKind == PanelKind.Entrance || panelKind == PanelKind.Hunt;
            bool studyPanel = panelKind == PanelKind.Facility && panelFacility.Info.Work != null;
            if (workPanel || studyPanel)
                foreach (var v in world.Villagers)
                    if (World.Movable(v) && v.Child == studyPanel && !draft.Contains(v) && candidates.Count < 4) candidates.Add(v);
        }

        void HandleMouse(Keyboard kb)
        {
            if (world.AwaitingOmen)
            {
                pressed = null; dragging = false; boxing = false;      // 하던 드래그는 버린다 (문구를 누른 클릭이 맵으로 새지 않게)
                HandleOmen(); dropMarker.enabled = false; return;
            }

            // 외형을 정해야 하는 주민(새 게임의 첫 주민, 태어난 아이)이 있으면 그 창부터 연다
            if (lookPerson == null && world.AwaitingLook) OpenLook(world.LookQueue[0], false);
            if (lookPerson != null)
            {
                pressed = null; dragging = false; boxing = false;
                HandleLook(kb); dropMarker.enabled = false; return;
            }

            // 속도 조절 창: 창 안에서 누르거나 막대를 끄는 동안은 맵이 입력을 받지 않는다
            if (tuneOpen && HandleTune()) { dropMarker.enabled = false; return; }

            // 전투 두루마리가 열려 있으면 먼저 입력을 받는다 (Esc는 두루마리부터 닫는다)
            if (scroll.IsOpen)
            {
                bool used = scroll.HandleInput(Mouse.current, kb);
                if (scroll.Notice != null) { notice = scroll.Notice; noticeTime = 2.5f; scroll.Notice = null; }
                if (used) { dropMarker.enabled = false; return; }
            }

            if (kb != null && panelKind != PanelKind.None)
            {
                if (kb.escapeKey.wasPressedThisFrame) ClosePanel();
            }
            else if (kb != null && kb.escapeKey.wasPressedThisFrame)
            {
                // 창이 없을 때 Esc: 짓던 시설 고르기 → 땅 파기로, 땅 파기 → 지형 수정 모드 끄기, 토벌 모드 끄기
                if (Flow.TerrainMode && Flow.TerrainTool >= 0) Flow.TerrainTool = -1;
                else if (Flow.TerrainMode) Flow.TerrainMode = false;
                else if (Flow.HuntMode) Flow.HuntMode = false;
                else if (cardPerson != null) cardPerson = null;                                   // 작은 카드 닫기
                else if (!Flow.RuinView) { ClosePanel(); panelKind = PanelKind.Menu; }     // 아무것도 없으면 메뉴
            }

            var mouse = Mouse.current;
            Vector2 gui, wp;
            if (mouse == null || !Ui.MousePosition(out gui, out wp)) return;

            if (mouse.leftButton.wasPressedThisFrame)
            {
                if (panelKind != PanelKind.None && CurrentPanelRect().Contains(gui)) { ClickPanel(gui); return; }
                if (CardVisible && CardRect().Contains(gui)) { ClickCard(gui); return; }
                if (ClickHud(gui)) return;
            }
            if (Flow.RuinView) { HandleRuinMouse(mouse, gui, wp); return; }
            if (closedThisFrame) return;

            // 지형 수정 모드에서 시설을 고른 동안은 클릭이 곧 짓기다
            if (Flow.TerrainMode && Flow.TerrainTool >= 0)
            {
                if (mouse.leftButton.wasPressedThisFrame) TryPlace(wp);
                if (mouse.rightButton.wasPressedThisFrame) Flow.TerrainTool = -1;
                dropMarker.enabled = false;
                return;
            }

            if (mouse.leftButton.wasPressedThisFrame)
            {
                pressWorld = wp; pressGui = gui; dragging = false; boxing = false;
                pressed = VillagerAt(wp);
                if (pressed != null)
                {
                    if (!selection.Contains(pressed)) { selection.Clear(); selection.Add(pressed); }
                }
                else
                {
                    var raider = RaiderAt(wp);
                    var tile = world.TileAt(wp.x, wp.y);
                    var facility = world.FacilityAt(wp.x, wp.y);
                    if (raider != null && raider.Lair != null && raider.Encounter == null) tile = raider.Lair;
                    if (raider != null && raider.Encounter != null) OpenScroll(raider.Encounter, false, raider.Encounter.Raiders.IndexOf(raider));
                    else if (tile != null && (tile.Hunt != null || world.Infested(tile)))
                    {
                        if (Flow.HuntMode || tile.Hunt != null) { ClosePanel(); panelKind = PanelKind.Hunt; panelTile = tile; }
                        else { notice = world.HasGuild ? "괴물이 남아 있습니다. 길드에서 토벌을 의뢰하세요." : "괴물이 남아 있습니다. 길드를 지으면 토벌을 의뢰할 수 있습니다."; noticeTime = 2.5f; }
                    }
                    else if (facility != null && facility.Type == FacilityType.Guild) { ClosePanel(); panelKind = PanelKind.Guild; panelFacility = facility; }
                    else if (facility != null) { ClosePanel(); panelKind = PanelKind.Facility; panelFacility = facility; }
                    else if (WallAt(wp) != null) { var w = WallAt(wp); ClosePanel(); panelKind = PanelKind.Wall; panelWall = w; }
                    else if (NodeAt(wp) != null) { var n = NodeAt(wp); ClosePanel(); panelKind = PanelKind.Gather; panelNode = n; }
                    else if (World.IsOpenEntrance(tile))
                    {
                        var x = world.Expedition;
                        if (x != null && x.Inside && x.Entrance == tile) OpenRuinView();      // 탐험 중이면 유적 레이어를 연다
                        else { ClosePanel(); panelKind = PanelKind.Entrance; panelTile = tile; }
                    }
                    else if (tile != null && (tile.State == TileState.Digging || (Flow.TerrainMode && tile.State == TileState.Soil)))
                    {
                        ClosePanel();
                        panelKind = PanelKind.Tile; panelTile = tile;
                    }
                    else boxing = true;
                }
            }

            if (mouse.leftButton.isPressed && pressed != null && !dragging
                && (wp - pressWorld).magnitude > PickRadius && World.Movable(pressed))
                dragging = true;

            if (mouse.leftButton.wasReleasedThisFrame)
            {
                if (pressed != null)
                {
                    if (dragging) OrderSelection(wp);                                // 끌어다 놓기 → 그곳으로 이동
                    else if (pressed.Encounter != null) OpenScroll(pressed.Encounter, true, pressed.Encounter.Villagers.IndexOf(pressed));   // 전투 중인 유닛 클릭 → 두루마리
                    else OpenCard(pressed);                                          // 그냥 클릭 → 작은 카드 (자세한 시트가 열려 있으면 그 사람으로)
                }
                else if (boxing)
                {
                    selection.Clear();
                    if ((wp - pressWorld).magnitude > PickRadius)
                    {
                        float x0 = Mathf.Min(pressWorld.x, wp.x), x1 = Mathf.Max(pressWorld.x, wp.x);
                        float y0 = Mathf.Min(pressWorld.y, wp.y), y1 = Mathf.Max(pressWorld.y, wp.y);
                        foreach (var v in world.Villagers)
                        {
                            if (v.Hidden) continue;
                            float mid = v.Y + HeightOf(v, VillagerH) / 2f;
                            if (v.X >= x0 && v.X <= x1 && mid >= y0 && mid <= y1) selection.Add(v);
                        }
                    }
                    else ClosePanel();
                }
                pressed = null; dragging = false; boxing = false;
            }

            // 오른쪽 클릭: 선택한 주민 모두 이동
            if (mouse.rightButton.wasPressedThisFrame && selection.Count > 0) OrderSelection(wp);

            dropMarker.enabled = dragging;
            if (dragging)
            {
                bool ok = world.CanStandAt(wp.x, wp.y);
                dropMarker.color = ok ? SelectColor : new Color(0.9f, 0.25f, 0.2f);   // 갈 수 없는 곳은 빨갛게
                dropMarker.transform.localPosition = new Vector3(wp.x, World.LevelY(World.LevelAt(wp.y)) + 0.1f, 0f);
            }
        }

        void OrderSelection(Vector2 wp)
        {
            int movable = 0;
            foreach (var v in selection) if (World.Movable(v)) movable++;
            int i = 0;
            foreach (var v in selection)
            {
                if (!World.Movable(v)) continue;
                world.Order(v, wp.x + (i - (movable - 1) / 2f) * 1.4f, wp.y);
                i++;
            }
        }

        /// <summary>클릭으로 집을 수 있는 거리. 화면을 멀리 빼도 작은 유닛을 집을 수 있게 함께 커진다.</summary>
        float PickRadius { get { return Mathf.Max(0.4f, camSize * 0.04f); } }

        Villager VillagerAt(Vector2 wp)
        {
            float r = PickRadius;
            Villager best = null; float bestDist = float.MaxValue;
            foreach (var v in world.Villagers)
            {
                if (v.Hidden) continue;
                if (wp.y < v.Y - r * 0.5f || wp.y > v.Y + HeightOf(v, VillagerH) + r) continue;
                float d = Mathf.Abs(wp.x - v.X);
                if (d < Mathf.Max(r, HalfWidthOf(v, VillagerW)) && d < bestDist) { bestDist = d; best = v; }
            }
            return best;
        }

        Raider RaiderAt(Vector2 wp)
        {
            float r = PickRadius;
            foreach (var raider in world.Raiders)
                if (Mathf.Abs(wp.x - raider.X) < Mathf.Max(r, HalfWidthOf(raider, RaiderW))
                    && wp.y > raider.Y - r * 0.5f && wp.y < raider.Y + HeightOf(raider, RaiderH) + r) return raider;
            return null;
        }

        ResourceNode NodeAt(Vector2 wp)
        {
            foreach (var n in world.Nodes)
            {
                NodeView nv;
                float half = nodeViews.TryGetValue(n, out nv) ? nv.W / 2f : 1.2f;
                float r = Mathf.Max(half, PickRadius);
                float y = World.LevelY(n.Level);
                if (Mathf.Abs(wp.x - n.X) < r && wp.y > y - 0.3f && wp.y < y + NodeLabelHeight(n)) return n;
            }
            return null;
        }

        Wall WallAt(Vector2 wp)
        {
            float r = Mathf.Max(World.WallHalfWidth, PickRadius);
            foreach (var w in world.Walls)
                if (Mathf.Abs(wp.x - w.X) < r && wp.y > SurfaceY - 0.3f && wp.y < SurfaceY + WallTop(w) + 1f) return w;
            return null;
        }

        // ───────── 창 안의 버튼 ─────────

        Rect PanelRect() { return Ui.HudRect(0f, 8.5f, 19f, 4.9f); }
        Rect CurrentPanelRect()
        {
            if (panelKind == PanelKind.People) return PeopleRect();
            if (panelKind == PanelKind.Roster) return RosterRect();
            if (panelKind == PanelKind.Menu) return MenuRect();
            return PanelRect();
        }
        Rect CloseButtonRect() { return Ui.HudRect(5.6f, 6.65f, 3.6f, 0.85f); }
        Rect GuildToggleRect() { return Ui.HudRect(-2.2f, 7.9f, 9.0f, 1.0f); }
        Rect StartDigRect() { return Ui.HudRect(-2.6f, 6.65f, 9.6f, 0.85f); }
        Rect CancelDigRect() { return Ui.HudRect(0.2f, 6.65f, 4.6f, 0.85f); }
        Rect FightButtonRect() { return Ui.HudRect(-5.6f, 6.65f, 5.6f, 0.85f); }

        static Rect RowRect(int index, int count, float y)
        {
            float total = count * 4.4f + (count - 1) * 0.2f;
            return Ui.HudRect(-total / 2f + 2.2f + index * 4.6f, y, 4.4f, 0.8f);
        }

        void ClickPanel(Vector2 gui)
        {
            if (panelKind == PanelKind.People) { ClickPeople(gui); return; }
            if (panelKind == PanelKind.Roster) { ClickRoster(gui); return; }
            if (panelKind == PanelKind.Menu) { ClickMenu(gui); return; }
            if (CloseButtonRect().Contains(gui)) { ClosePanel(); return; }

            if (panelKind == PanelKind.Guild)
            {
                if (GuildToggleRect().Contains(gui)) { Flow.HuntMode = !Flow.HuntMode; ClosePanel(); }
                else if (CancelDigRect().Contains(gui) && panelFacility != null) { world.Demolish(panelFacility); Flow.HuntMode = false; ClosePanel(); }
            }
            else if (panelKind == PanelKind.Tile && panelTile.State == TileState.Soil)
            {
                if (ClickSlots(gui, World.SlotsFor(panelTile.Row))) return;
                if (StartDigRect().Contains(gui) && world.CheckParty(panelTile, draft) == null)
                {
                    world.StartDig(panelTile, draft);
                    draft.Clear();
                }
            }
            else if (panelKind == PanelKind.Gather)
            {
                if (panelNode.Job != null)
                {
                    if (CancelDigRect().Contains(gui)) world.CancelJob(panelNode.Job);
                    return;
                }
                if (ClickSlots(gui, World.GatherSlots)) return;
                if (StartDigRect().Contains(gui) && world.CheckGather(panelNode, draft) == null)
                {
                    world.StartGather(panelNode, draft);
                    draft.Clear();
                }
            }
            else if (panelKind == PanelKind.Wall)
            {
                var w = panelWall;
                if (w.State == WallState.Building)
                {
                    if (w.Job != null && CancelDigRect().Contains(gui)) world.CancelJob(w.Job);
                }
                else if (w.State == WallState.Built)
                {
                    if (CancelDigRect().Contains(gui)) world.Demolish(w);
                }
                else
                {
                    for (int i = 0; i < 3; i++)
                        if (RowRect(i, 3, 9.6f).Contains(gui)) { wallMaterial = i; return; }
                    if (ClickSlots(gui, 1)) return;
                    if (StartDigRect().Contains(gui) && world.CheckBuild(w, (ResourceType)wallMaterial, draft) == null)
                    {
                        world.StartBuild(w, (ResourceType)wallMaterial, draft);
                        draft.Clear();
                    }
                }
            }
            else if (panelKind == PanelKind.Entrance)
            {
                var x = world.Expedition;
                if (x != null && x.Entrance == panelTile)
                {
                    if (!x.Inside && CancelDigRect().Contains(gui)) world.CancelJob(x);
                    else if (x.Inside && StartDigRect().Contains(gui)) OpenRuinView();
                    return;
                }
                if (ClickSlots(gui, World.ExpeditionMax)) return;
                if (StartDigRect().Contains(gui) && world.CheckExpedition(panelTile, draft) == null)
                {
                    world.StartExpedition(panelTile, draft);
                    draft.Clear();
                }
            }
            else if (panelKind == PanelKind.Tile && panelTile.State == TileState.Digging)
            {
                var job = panelTile.Job;
                if (job == null) return;
                if (CancelDigRect().Contains(gui)) { world.CancelDig(job); ClosePanel(); }
            }
            else if (panelKind == PanelKind.Hunt)
            {
                var h = panelTile.Hunt;
                if (h != null)
                {
                    if (h.Fight != null && FightButtonRect().Contains(gui)) OpenFightPanel(h.Fight);
                    else if (h.Fight == null && CancelDigRect().Contains(gui)) world.CancelJob(h);
                    return;
                }
                if (ClickSlots(gui, World.HuntMax)) return;
                if (StartDigRect().Contains(gui) && world.CheckHunt(panelTile, draft) == null)
                {
                    world.StartHunt(panelTile, draft);
                    draft.Clear();
                }
            }
            else if (panelKind == PanelKind.Facility)
            {
                var f = panelFacility;
                if (CancelDigRect().Contains(gui)) { world.Demolish(f); ClosePanel(); return; }
                if (f.Info.Work == null) return;
                // 일하는 아이를 누르면 빼고, 아래의 아이를 누르면 보낸다
                var students = f.Job != null ? f.Job.Workers : null;
                if (students != null)
                    for (int i = 0; i < students.Count; i++)
                        if (RowRect(i, f.Info.Slots, 8.75f).Contains(gui)) { world.RemoveStudent(f, students[i]); return; }
                for (int i = 0; i < candidates.Count; i++)
                    if (RowRect(i, candidates.Count, 7.7f).Contains(gui))
                    {
                        string why = world.CheckStudy(f, candidates[i]);
                        if (why != null) { notice = why; noticeTime = 2f; }
                        else if (!world.AddStudent(f, candidates[i])) { notice = "그곳까지 갈 길이 없습니다"; noticeTime = 2f; }
                        return;
                    }
            }
        }

        /// <summary>슬롯을 클릭하면 빼고, 아래의 주민을 클릭하면 슬롯에 넣는다.</summary>
        bool ClickSlots(Vector2 gui, int slots)
        {
            for (int i = 0; i < draft.Count; i++)
                if (RowRect(i, slots, 8.75f).Contains(gui)) { draft.RemoveAt(i); return true; }
            for (int i = 0; i < candidates.Count; i++)
                if (RowRect(i, candidates.Count, 7.7f).Contains(gui))
                {
                    if (draft.Count < slots) draft.Add(candidates[i]);
                    return true;
                }
            return false;
        }

        void DrawSlots(int slots)
        {
            for (int i = 0; i < slots; i++)
            {
                var r = RowRect(i, slots, 8.75f);
                if (i < draft.Count) Ui.Button(r, draft[i].Name + " ×", ButtonBlue);
                else Ui.Button(r, "<color=#888888>빈 슬롯</color>", ButtonDark);
            }
            if (candidates.Count == 0 && draft.Count == 0) Ui.HudText(0f, 7.7f, 18f, 0.8f, "<color=#999999>지금 보낼 수 있는 주민이 없습니다</color>");
            for (int i = 0; i < candidates.Count; i++)
            {
                var v = candidates[i];
                Ui.Button(RowRect(i, candidates.Count, 7.7f), v.Name + " <color=#BBBBBB>" + (v.Child ? "아이" : v.Class.Name) + "</color>", ButtonGray);
            }
        }

        void DrawStartButton(string label, string problem)
        {
            if (problem == null) Ui.Button(StartDigRect(), label, ButtonGold);
            else Ui.Button(StartDigRect(), "<color=#AAAAAA>" + problem + "</color>", ButtonDark);
        }

        // ───────── 그리기 ─────────

        void DrawSky()
        {
            float dark = world.Darkness;
            float dusk = 1f - Mathf.Abs(dark - 0.5f) * 2f;          // 해 질 녘과 새벽에만 1에 가까워진다
            sky.color = Color.Lerp(Color.Lerp(DaySky, NightSky, dark), DuskSky, dusk * 0.6f);
            SyncBackdrop(dark, dusk);
            var shade = nightShade.color; shade.a = dark * 0.42f; nightShade.color = shade;

            float h = world.Hour;
            bool day = h >= 6f && h < 20f;
            float p = day ? (h - 6f) / 14f : ((h + 24f - 20f) % 24f) / 10f;
            // 해와 달은 지금 보고 있는 화면 안에서 떠오르고 진다
            float halfW = camSize * Mathf.Max(0.1f, Ui.Cam.aspect);
            float skyTop = Mathf.Max(camY + camSize - 1.2f, SurfaceY + 2.5f);
            var pos = new Vector3(camX + Mathf.Lerp(-0.85f, 0.85f, p) * halfW,
                                  SurfaceY + 1.5f + (skyTop - SurfaceY - 1.5f) * Mathf.Sin(p * Mathf.PI), 0f);
            float bodySize = Mathf.Max(1f, camSize / 8f);
            float sunSize = sunArt ? bodySize : bodySize * 1.2f;    // 그림은 제 크기(해 24px, 달 16px)를 기준으로 키운다
            sun.transform.localScale = new Vector3(sunSize, sunSize, 1f);
            moon.transform.localScale = new Vector3(bodySize, bodySize, 1f);
            sun.enabled = day; moon.enabled = !day;
            (day ? sun : moon).transform.localPosition = pos;
        }

        /// <summary>지하의 땅: 열린 굴, 파는 중인 칸, 지형 수정 모드에서 고를 수 있는 칸, 괴물이 남은 칸.</summary>
        void SyncTiles()
        {
            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 4f);
            for (int c = 0; c < World.Cols; c++)
                for (int r = 0; r < World.Rows; r++)
                {
                    var t = world.Tiles[c, r];
                    bool choosable = Flow.TerrainMode && Flow.TerrainTool < 0 && world.CanDig(t);
                    bool infested = t.State == TileState.Open && world.Infested(t);
                    TileView tv;
                    if (!tileViews.TryGetValue(t, out tv))
                    {
                        if (t.State == TileState.Soil && !choosable && !t.RuinEntrance) continue;   // 그릴 것이 없는 흙
                        tv = CreateTileView(t);
                        tileViews[t] = tv;
                    }

                    bool open = t.State == TileState.Open, digging = t.State == TileState.Digging;
                    float frac = digging && t.Job != null ? Mathf.Clamp01(t.Job.Progress / t.Job.Required) : 0f;

                    tv.Cave.enabled = open || digging;
                    var cave = tv.Cave.drawMode == SpriteDrawMode.Tiled ? Color.white : CaveColor;   // 그림이면 색을 입히지 않는다
                    cave.a = open ? 1f : 0.25f + 0.6f * frac;   // 파 들어갈수록 굴이 짙어진다
                    tv.Cave.color = cave;
                    tv.Floor.enabled = open;
                    tv.Shaft.enabled = tv.Ladder.enabled = open && t.LadderUp;

                    tv.Mark.enabled = t.RuinEntrance;                // 유적 입구: 금색으로 깜박인다
                    if (t.RuinEntrance) { var m = EntranceColor; m.a = 0.22f + 0.25f * pulse; tv.Mark.color = m; }

                    tv.Highlight.enabled = choosable || infested;
                    if (choosable)
                        tv.Highlight.color = new Color(1f, 0.85f, 0.25f, t == panelTile ? 0.45f : 0.08f + 0.12f * pulse);
                    else if (infested)     // 괴물이 남은 칸: 붉게. 토벌 모드에서는 깜박인다
                        tv.Highlight.color = new Color(0.9f, 0.25f, 0.2f, t == panelTile ? 0.45f : Flow.HuntMode ? 0.1f + 0.2f * pulse : 0.12f);

                    tv.ProgBack.enabled = digging;
                    tv.ProgFill.enabled = digging && frac > 0.001f;
                    if (digging)
                    {
                        tv.ProgFill.color = SelectColor;
                        float w = 6f * frac;
                        tv.ProgFill.transform.localPosition = new Vector3(-3f + w / 2f, World.RoomHeight + 0.35f, 0f);
                        tv.ProgFill.transform.localScale = new Vector3(Mathf.Max(w, 0.001f), 0.22f, 1f);
                    }
                }
        }

        TileView CreateTileView(Tile t)
        {
            var tv = new TileView();
            var g = Gfx.Group("Tile " + t.Col + "," + t.Row, transform, new Vector2(World.TileCenter(t.Col), World.LevelY(t.Row)));
            float up = World.LevelY(t.Row - 1) - World.LevelY(t.Row);     // 위층(또는 지상) 바닥까지의 높이
            var wall = ArtLibrary.Get("tile_cave_wall");
            var floor = ArtLibrary.Get("tile_cave_floor");
            var ladder = ArtLibrary.Get("tile_ladder");
            var caveSize = new Vector2(World.TileWidth, World.RoomHeight);
            tv.Cave = wall != null ? Gfx.Tiled("Cave", g, wall, new Vector2(0f, World.RoomHeight / 2f), caveSize, -8)
                                   : Gfx.Box("Cave", g, new Vector2(0f, World.RoomHeight / 2f), caveSize, CaveColor, -8);
            if (floor != null)
            {
                float fh = ArtLibrary.Size(floor).y;
                tv.Floor = Gfx.Tiled("Floor", g, floor, new Vector2(0f, -fh / 2f), new Vector2(World.TileWidth, fh), -7);
            }
            else tv.Floor = Gfx.Box("Floor", g, new Vector2(0f, -0.1f), new Vector2(World.TileWidth, 0.2f), new Color(0.4f, 0.32f, 0.24f), -7);
            tv.Shaft = wall != null ? Gfx.Tiled("Shaft", g, wall, new Vector2(0f, up / 2f), new Vector2(2.5f, up), -8)
                                    : Gfx.Box("Shaft", g, new Vector2(0f, up / 2f), new Vector2(2.5f, up), CaveColor, -8);
            tv.Ladder = ladder != null ? Gfx.Tiled("Ladder", g, ladder, new Vector2(0f, up / 2f), new Vector2(ArtLibrary.Size(ladder).x, up), -6)
                                       : Gfx.Box("Ladder", g, new Vector2(0f, up / 2f), new Vector2(0.5f, up), new Color(0.6f, 0.48f, 0.3f), -6);
            tv.Highlight = Gfx.Box("Highlight", g, new Vector2(0f, World.RoomHeight / 2f), new Vector2(World.TileWidth - 0.4f, World.RoomHeight - 0.3f), SelectColor, -7);
            tv.Mark = Gfx.Box("RuinMark", g, new Vector2(0f, World.RoomHeight / 2f), new Vector2(World.TileWidth - 0.2f, World.RoomHeight), EntranceColor, -7);
            tv.ProgBack = Gfx.Box("ProgBack", g, new Vector2(0f, World.RoomHeight + 0.35f), new Vector2(6.2f, 0.36f), new Color(0.05f, 0.05f, 0.07f), 7);
            tv.ProgFill = Gfx.Box("ProgFill", g, Vector2.zero, Vector2.one, SelectColor, 8);
            return tv;
        }

        /// <summary>
        /// 자원: 나무는 줄기와 잎, 바위와 광맥은 덩어리. 캘수록 작아지고 다시 차면 커진다.
        /// 그림이 있으면 그림을 같은 비율로 줄였다 키운다 (가로세로 비율은 그대로).
        /// </summary>
        void SyncNodes()
        {
            foreach (var n in world.Nodes)
            {
                NodeView nv;
                if (!nodeViews.TryGetValue(n, out nv))
                {
                    nv = new NodeView();
                    var g = Gfx.Group("Node", transform, new Vector2(n.X, World.LevelY(n.Level)));
                    var art = ArtLibrary.Get(NodeArtId(n));
                    if (art != null)
                    {
                        nv.HasArt = true;
                        nv.W = ArtLibrary.Size(art).x; nv.H = ArtLibrary.Size(art).y;
                        nv.Body = Gfx.SpriteBox("Node", g, art, Vector2.zero, -5);
                    }
                    else if (n.Type == ResourceType.Wood)
                    {
                        nv.W = 3.6f; nv.H = 5.5f;
                        nv.Trunk = Gfx.Box("Trunk", g, new Vector2(0f, 1.2f), new Vector2(0.5f, 2.4f), new Color(0.42f, 0.28f, 0.16f), -5);
                        nv.Body = Gfx.Box("Leaves", g, Vector2.zero, Vector2.one, new Color(0.22f, 0.5f, 0.24f), -4);
                    }
                    else
                    {
                        nv.W = 2.25f; nv.H = 1.5f;
                        nv.Body = Gfx.Box("Lump", g, Vector2.zero, Vector2.one, ResourceColors[(int)n.Type], -5);
                    }
                    nodeViews[n] = nv;
                }
                float k = n.Max > 0 ? (float)n.Amount / n.Max : 0f;
                nv.Body.enabled = n.Amount > 0;
                if (nv.HasArt)
                {
                    // 박스일 때와 같은 비율로 줄어든다 (가득 찼을 때 1, 다 캐면 나무 0.38, 덩어리 0.5)
                    float scale = n.Type == ResourceType.Wood ? (1.4f + 2.2f * k) / 3.6f : (1.0f + 1.0f * k) / 2.0f;
                    nv.Body.transform.localScale = new Vector3(scale, scale, 1f);
                }
                else if (n.Type == ResourceType.Wood)
                {
                    float size = 1.4f + 2.2f * k;
                    nv.Body.transform.localScale = new Vector3(size, size * 0.9f, 1f);
                    nv.Body.transform.localPosition = new Vector3(0f, 2.4f + size * 0.4f, 0f);
                }
                else
                {
                    float h = 0.5f + 1.0f * k;
                    nv.Body.transform.localScale = new Vector3(1.0f + 1.25f * k, h, 1f);
                    nv.Body.transform.localPosition = new Vector3(0f, h / 2f, 0f);
                }
            }
        }

        static string NodeArtId(ResourceNode n)
        {
            if (n.Type == ResourceType.Wood) return "res_tree";
            if (n.Type == ResourceType.Stone) return n.Level < 0 ? "res_rock" : "res_vein_stone";
            return "res_vein_iron";
        }

        /// <summary>자원 위 이름표의 높이 (자원이 놓인 바닥 기준). 그림이 크면 그 위로 올린다.</summary>
        float NodeLabelHeight(ResourceNode n)
        {
            NodeView nv;
            if (nodeViews.TryGetValue(n, out nv)) return nv.H + 0.4f;
            return n.Type == ResourceType.Wood ? 5.9f : 1.9f;
        }

        /// <summary>
        /// 성벽: 쌓인 벽돌을 그대로 그린다. 그림 대신 코드로 찍는다:
        /// 재료별 3~4색으로 윗면은 밝게, 아랫면과 오른쪽 이음매는 어둡게. 부서질수록 어두워진다.
        /// </summary>
        void SyncWalls()
        {
            const int W = World.WallCols, H = World.WallRows;
            const float cell = World.WallHalfWidth * 2f / W;
            foreach (var w in world.Walls)
            {
                WallView wv;
                if (!wallViews.TryGetValue(w, out wv))
                {
                    wv = new WallView();
                    var g = Gfx.Group("Wall", transform, new Vector2(w.X, SurfaceY));
                    Gfx.Box("Base", g, new Vector2(0f, 0.06f), new Vector2(World.WallHalfWidth * 2f + 0.4f, 0.12f), new Color(0.35f, 0.33f, 0.3f), -5);
                    wv.Tex = new Texture2D(W * WallCellPx, H * WallCellPx, TextureFormat.RGBA32, false);
                    wv.Tex.filterMode = FilterMode.Point;
                    wv.Tex.wrapMode = TextureWrapMode.Clamp;
                    wv.Buf = new Color32[W * WallCellPx * H * WallCellPx];
                    wv.Cells = Gfx.TextureQuad("Cells", g, wv.Tex, 1);
                    wv.Cells.transform.localScale = new Vector3(cell / WallCellPx, cell / WallCellPx, 1f);
                    wv.Cells.transform.localPosition = new Vector3(0f, H * cell / 2f + 0.12f, 0f);
                    wv.HpBack = Gfx.Box("HpBack", g, Vector2.zero, new Vector2(WallBarWidth + 0.1f, 0.24f), new Color(0.05f, 0.05f, 0.07f), 3);
                    wv.HpFill = Gfx.Box("Hp", g, Vector2.zero, Vector2.one, new Color(0.85f, 0.8f, 0.55f), 4);
                    wallViews[w] = wv;
                }

                float hp = w.State == WallState.Built && w.MaxHp > 0f ? Mathf.Clamp01(w.Hp / w.MaxHp) : 1f;
                wv.HpBack.enabled = w.State == WallState.Built;
                wv.HpFill.enabled = w.State == WallState.Built && hp > 0.001f;
                float bar = WallBarWidth * hp, barY = wv.Top + 0.12f + 0.5f;     // 쌓인 높이 바로 위
                wv.HpBack.transform.localPosition = new Vector3(0f, barY, 0f);
                wv.HpFill.transform.localPosition = new Vector3(-WallBarWidth / 2f + bar / 2f, barY, 0f);
                wv.HpFill.transform.localScale = new Vector3(Mathf.Max(bar, 0.001f), 0.14f, 1f);

                int key = w.Version * 16 + Mathf.RoundToInt(hp * 12f);
                if (key == wv.LastKey) continue;
                wv.LastKey = key;

                int[,] cells = w.State != WallState.Empty ? w.Cells : null;
                var pal = WallPalettes[(int)w.Material];
                float dim = 0.55f + 0.45f * hp;
                const int stride = W * WallCellPx;
                int rows = 0;
                if (cells != null)
                    for (int y = 0; y < H; y++)
                        for (int x = 0; x < W; x++)
                            if (cells[x, y] != 0) rows = y + 1;
                wv.Top = rows * cell;
                for (int y = 0; y < H; y++)
                    for (int x = 0; x < W; x++)
                    {
                        int c = cells != null ? cells[x, y] : 0;
                        for (int py = 0; py < WallCellPx; py++)
                            for (int px = 0; px < WallCellPx; px++)
                            {
                                Color32 col;
                                if (c == 0) col = new Color32(0, 0, 0, 0);
                                else
                                {
                                    if (py >= WallCellPx - 2) col = pal[0];                          // 윗면 (2px)
                                    else if (py == 0 || px == WallCellPx - 1) col = pal[3];          // 아랫면, 오른쪽 이음매
                                    else if (px == 0) col = pal[1];                                  // 왼쪽 가장자리 (빛을 받는 쪽)
                                    else col = c % 2 == 0 ? pal[1] : pal[2];                         // 몸통 (블록마다 살짝 다르게)
                                    col = Gfx.Dim(col, dim);
                                }
                                wv.Buf[(y * WallCellPx + py) * stride + x * WallCellPx + px] = col;
                            }
                    }
                wv.Tex.SetPixels32(wv.Buf);
                wv.Tex.Apply(false);
            }
        }

        const float WallBarWidth = 4f;

        /// <summary>성벽이 쌓인 높이 (바닥에서). 아직 그린 적이 없거나 비어 있으면 0.</summary>
        float WallTop(Wall w)
        {
            WallView wv;
            return wallViews.TryGetValue(w, out wv) ? wv.Top + 0.12f : 0f;
        }

        /// <summary>성벽 뒤의 뒷줄 주민이 쏜 투사체.</summary>
        void SyncShots()
        {
            int n = world.Shots.Count;
            while (shotViews.Count < n)
                shotViews.Add(Gfx.Box("Shot", transform, Vector2.zero, new Vector2(0.4f, 0.4f), new Color(0.85f, 0.75f, 1f), 9));
            for (int i = 0; i < shotViews.Count; i++)
            {
                shotViews[i].enabled = i < n;
                if (i < n) shotViews[i].transform.localPosition = new Vector3(world.Shots[i].X, world.Shots[i].Y, 0f);
            }
        }

        void SyncEntities()
        {
            foreach (var kv in entityViews) kv.Value.Seen = false;

            foreach (var v in world.Villagers)
            {
                if (v.Hidden) continue;                          // 유적 안의 탐험대, 숙소에 들어간 아이는 맵에서 사라진다 (안 보이면 박스도 지워진다)
                var view = ViewFor(v, v.Def, v.Child ? ChildW : VillagerW, v.Child ? ChildH : VillagerH, v);
                float cx = v.Encounter != null ? v.Encounter.CenterX : v.X;
                bool digging = v.Job != null && v.Path.Count == 0 && v.Encounter == null && !v.Downed;
                float bob = digging ? Mathf.Abs(Mathf.Sin(Time.time * 9f + v.X)) * 0.2f : 0f;   // 땅 파는 동작
                Track(view, v.X, v.Encounter != null ? v.Encounter.CenterX : float.NaN);
                Place(view, v.X + LungeOffset(v.Lunge, v.X, cx), v.Y + bob + v.Lift, v.Downed);
                Animate(view, v);
                SetSelected(view, selection.Contains(v));
                ShowHp(view, v.Hp / v.Def.MaxHp, v.Encounter != null || v.Hp < v.Def.MaxHp - 0.5f, view.H + 0.22f, new Color(0.35f, 0.85f, 0.4f));
            }
            foreach (var r in world.Raiders)
            {
                var view = ViewFor(r, r.Def, RaiderW, RaiderH);
                float cx = r.Encounter != null ? r.Encounter.CenterX : r.AtWall != null ? r.AtWall.X : r.X;
                Track(view, r.X, r.Encounter != null || r.AtWall != null ? cx : float.NaN);
                Place(view, r.X + LungeOffset(r.Lunge, r.X, cx), r.Y + r.Lift, false);
                SetSelected(view, false);
                ShowHp(view, r.Hp / r.Def.MaxHp, true, view.H + 0.22f, new Color(0.9f, 0.35f, 0.3f));
            }

            // 사라진 적의 박스를 지운다
            scratch.Clear();
            foreach (var kv in entityViews) if (!kv.Value.Seen) scratch.Add(kv.Key);
            foreach (var key in scratch)
            {
                Destroy(entityViews[key].Root.gameObject);
                entityViews.Remove(key);
            }
        }

        /// <summary>그림이 있으면 그림(16px = 1칸)으로, 없으면 boxW × boxH 박스로 그린다.</summary>
        EntityView ViewFor(object entity, UnitDef def, float boxW, float boxH, Villager who = null)
        {
            EntityView view;
            // 주민은 베이스 바디로 그린다 (그림 파일이 없을 때만 예전처럼 직업 그림이나 박스)
            var body = who != null ? BodyArt.Get(who.Child) : null;
            string key = body != null ? (who.Child ? "body/child" : "body/adult") : (def.SpriteId ?? "") + "/" + boxH;
            if (entityViews.TryGetValue(entity, out view) && view.Key != key)
            {
                Destroy(view.Root.gameObject);           // 아이가 자랐거나 직업이 바뀌어 그림이 달라졌다
                entityViews.Remove(entity);
            }
            if (!entityViews.TryGetValue(entity, out view))
            {
                view = new EntityView();
                view.Root = Gfx.Group(def.Name, transform, Vector2.zero);
                var art = body != null ? body.Stand : ArtLibrary.Get(def.SpriteId);
                if (art != null)
                {
                    var size = body != null ? new Vector2(body.W, body.H) : ArtLibrary.Size(art);
                    view.HasArt = true; view.W = size.x; view.H = size.y;
                    view.Anim = body;
                    view.IdleTime = Mathf.Abs(def.Name.GetHashCode() % 100) * 0.07f;      // 다 같이 똑같이 숨 쉬지 않게 어긋나게 시작한다
                    view.Body = Gfx.SpriteBox("Body", view.Root, art, Vector2.zero, 2);
                    if (body != null) view.Face = FaceView.Attach(view.Body.transform, body, 2);
                    view.Frame = new SpriteRenderer[4];
                    for (int i = 0; i < 4; i++) view.Frame[i] = Gfx.Box("Frame", view.Root, Vector2.zero, Vector2.one, SelectColor, 3);
                }
                else
                {
                    view.W = boxW; view.H = boxH;
                    view.Outline = Gfx.Box("Outline", view.Root, new Vector2(0f, boxH / 2f), new Vector2(boxW + 0.2f, boxH + 0.2f), SelectColor, 1);
                    view.Body = Gfx.Box("Body", view.Root, new Vector2(0f, boxH / 2f), new Vector2(boxW, boxH), new Color(def.R, def.G, def.B), 2);
                }
                view.HpBack = Gfx.Box("HpBack", view.Root, Vector2.zero, new Vector2(HpBarWidth + 0.1f, 0.24f), new Color(0.05f, 0.05f, 0.07f), 3);
                view.HpFill = Gfx.Box("Hp", view.Root, Vector2.zero, Vector2.one, Color.green, 4);
                view.Key = key;
                entityViews[entity] = view;
            }
            view.Seen = true;
            return view;
        }

        /// <summary>
        /// 움직임을 보고 바라보는 쪽을 정한다. 싸우는 중이면 상대 쪽(target)을, 아니면 움직이는 쪽을 본다.
        /// 그림은 오른쪽을 보고 있으므로 왼쪽을 볼 때 뒤집는다.
        /// </summary>
        static void Track(EntityView view, float x, float target)
        {
            float dx = float.IsNaN(view.LastX) ? 0f : x - view.LastX;
            view.LastX = x;
            view.Moving = Mathf.Abs(dx) > 0.0001f;
            if (view.Moving) view.Walked += Mathf.Abs(dx);
            if (!float.IsNaN(target) && Mathf.Abs(target - x) > 0.01f) view.FaceLeft = target < x;
            else if (view.Moving) view.FaceLeft = dx < 0f;
        }

        static void Place(EntityView view, float x, float y, bool lying)
        {
            view.Root.localPosition = new Vector3(x, y, 0f);
            view.Lying = lying;
            float w = view.W, h = view.H;
            var t = view.Body.transform;
            if (!view.HasArt)
            {
                // 쓰러진 주민은 눕힌다
                t.localScale = lying ? new Vector3(h, w * 0.6f, 1f) : new Vector3(w, h, 1f);
                t.localPosition = lying ? new Vector3(0f, w * 0.3f, 0f) : new Vector3(0f, h / 2f, 0f);
                return;
            }

            view.Body.flipX = view.FaceLeft;
            if (lying)
            {
                // 뒤로 넘어진다: 오른쪽을 보던 유닛은 머리가 왼쪽으로 가게 눕힌다 (피벗이 발밑이라 옆으로 반만큼 옮긴다)
                t.localRotation = Quaternion.Euler(0f, 0f, view.FaceLeft ? -90f : 90f);
                t.localPosition = new Vector3(view.FaceLeft ? -h / 2f : h / 2f, w / 2f, 0f);
            }
            else
            {
                // 걷는 동안에는 일정 거리마다 1px 통통 튄다
                // 걷기 프레임이 있는 베이스 바디는 튀지 않는다 (Animate가 프레임을 바꾼다)
                float bob = view.Moving && view.Anim == null ? (Mathf.FloorToInt(view.Walked / StepLength) % 2) * Px : 0f;
                t.localRotation = Quaternion.identity;
                t.localPosition = new Vector3(0f, bob, 0f);
            }
        }

        /// <summary>
        /// 베이스 바디의 동작과 피부색. 움직이면 간 거리에 맞춰 걷기 프레임을 넘기고(발이 미끄러지지 않게), 서 있으면 대기 프레임을 돌린다.
        /// 쓰러져 있으면 서 있는 한 장을 눕혀 둔다. 시간이 멈춰 있으면 대기 동작도 멈춘다.
        /// </summary>
        void Animate(EntityView view, Villager v)
        {
            var a = view.Anim;
            if (a == null) return;
            if (Flow.Speed > 0 && !world.AwaitingOmen && !world.AwaitingLook) view.IdleTime += Time.deltaTime;
            int set = 0, index = 0;                     // 0 서 있는 한 장, 1 대기, 2 걷기
            if (view.Lying) set = 0;
            else if (view.Moving)
            {
                view.WalkTime += Time.deltaTime * Flow.Speed;
                int step = Mathf.Max(1, BodyArt.WalkStep);                       // 건너뛰는 간격만큼 같은 그림을 오래 보여 준다 (박자는 그대로)
                set = 2; index = Mathf.FloorToInt(view.WalkTime * BodyArt.WalkFps / step) * step % BodyArt.WalkFrames;
            }
            else { set = 1; index = Mathf.FloorToInt(view.IdleTime / BodyArt.IdleFrameTime); }
            var s = a.Pick(set, index);
            if (view.Body.sprite != s) view.Body.sprite = s;
            var skin = BodyArt.Skin(v);
            view.Body.color = skin;
            if (view.Face != null) view.Face.Show(a, set, index, view.Body.flipX, skin, BodyArt.Eye(v), 1f);
        }

        /// <summary>노란 선택 테두리. 박스는 뒤에 깐 큰 박스, 그림은 둘레의 가는 네 변으로 그린다.</summary>
        static void SetSelected(EntityView view, bool on)
        {
            if (!view.HasArt) { view.Outline.enabled = on; return; }
            for (int i = 0; i < 4; i++) view.Frame[i].enabled = on;
            if (!on) return;
            float w = view.Lying ? view.H : view.W, h = view.Lying ? view.W : view.H;
            float th = Mathf.Max(Px, 2f / Ui.PixelsPerUnit);          // 화면에서 적어도 2픽셀
            float x0 = -w / 2f - th, x1 = w / 2f + th, y0 = -th, y1 = h + th;
            SetBar(view.Frame[0], (x0 + x1) / 2f, y1 - th / 2f, x1 - x0, th);   // 위
            SetBar(view.Frame[1], (x0 + x1) / 2f, y0 + th / 2f, x1 - x0, th);   // 아래
            SetBar(view.Frame[2], x0 + th / 2f, (y0 + y1) / 2f, th, y1 - y0);   // 왼쪽
            SetBar(view.Frame[3], x1 - th / 2f, (y0 + y1) / 2f, th, y1 - y0);   // 오른쪽
        }

        static void SetBar(SpriteRenderer sr, float x, float y, float w, float h)
        {
            sr.transform.localPosition = new Vector3(x, y, 0f);
            sr.transform.localScale = new Vector3(w, h, 1f);
        }

        /// <summary>지금 그려진 키 (쓰러져 있으면 누운 높이). 아직 그린 적이 없으면 fallback.</summary>
        float HeightOf(object entity, float fallback)
        {
            EntityView view;
            if (!entityViews.TryGetValue(entity, out view)) return fallback;
            return view.Lying ? view.W : view.H;
        }

        float HalfWidthOf(object entity, float fallback)
        {
            EntityView view;
            if (!entityViews.TryGetValue(entity, out view)) return fallback / 2f;
            return (view.Lying ? view.H : view.W) / 2f;
        }

        static void ShowHp(EntityView view, float fraction, bool visible, float y, Color color)
        {
            fraction = Mathf.Clamp01(fraction);
            view.HpBack.enabled = visible;
            view.HpFill.enabled = visible && fraction > 0.001f;
            view.HpBack.transform.localPosition = new Vector3(0f, y, 0f);
            float w = HpBarWidth * fraction;
            view.HpFill.color = color;
            view.HpFill.transform.localPosition = new Vector3(-HpBarWidth / 2f + w / 2f, y, 0f);
            view.HpFill.transform.localScale = new Vector3(Mathf.Max(w, 0.001f), 0.14f, 1f);
        }

        /// <summary>공격하는 순간 상대 쪽으로 살짝 튀어나갔다 돌아온다.</summary>
        static float LungeOffset(float timer, float x, float centerX)
        {
            if (timer <= 0f) return 0f;
            float k = Mathf.Sin(Mathf.Clamp01(timer / 0.22f) * Mathf.PI);
            return Mathf.Sign(centerX - x) * 0.5f * k;
        }

        /// <summary>격돌 지점에서 번쩍이는 불꽃.</summary>
        void SyncSparks()
        {
            foreach (var e in world.Encounters)
            {
                if (e.InRuin) continue;
                SpriteRenderer sr;
                if (!sparks.TryGetValue(e, out sr))
                {
                    sr = Gfx.Box("Spark", transform, Vector2.zero, Vector2.one, Color.white, 6);
                    sparks[e] = sr;
                }
                sr.enabled = e.Spark > 0f;
                if (!sr.enabled) continue;
                float size = 0.4f + 1.0f * (e.Spark / 0.18f);
                sr.transform.localPosition = new Vector3(e.CenterX + Random.Range(-0.3f, 0.3f), e.Y + 1.6f + Random.Range(-0.4f, 0.4f), 0f);
                sr.transform.localScale = new Vector3(size, size, 1f);
                sr.color = new Color(1f, 0.95f, 0.6f);
            }
            scratchEncounters.Clear();
            foreach (var kv in sparks) if (kv.Key.Finished) scratchEncounters.Add(kv.Key);
            foreach (var e in scratchEncounters)
            {
                Destroy(sparks[e].gameObject);
                sparks.Remove(e);
            }
        }

        // ───────── 글자와 창 (임시 UI) ─────────

        Rect ClockRect() { return Ui.HudRect(-16.4f, 10.5f, 6.8f, 1.0f); }

        void OnGUI()
        {
            if (Ui.Cam == null || world == null) return;
            Ui.EnsureStyles();
            GUI.color = Color.white;
            bool near = camSize <= NameZoomLimit;

            // 맵에 붙은 글자 (카메라를 따라 움직인다). 유적 레이어를 보는 동안은 유적의 글자만.
            if (Flow.RuinView) { near = false; DrawRuinLabels(); }
            if (near)
            {
                foreach (var f in world.Buildings)
                {
                    FacilityView fv;
                    float h = facilityViews.TryGetValue(f, out fv) ? fv.H : 4f;
                    string label = f.Type == FacilityType.Guild ? "<b>길드</b> (클릭)" : f.Info.Name;
                    if (f.Type == FacilityType.Lodging) label += " <color=#BBBBBB>" + world.Residents(f) + "/" + f.Info.Slots + "</color>";
                    else if (f.Job != null) label += " <color=#D9B26A>" + f.Info.Work + " " + f.Job.Workers.Count + "명</color>";
                    Ui.Text(f.X, World.LevelY(f.Level) + h + 0.45f, 7f, 0.8f, label);
                }
                Ui.Text(0f, SurfaceY + coreHeight + 0.6f, 6f, 0.7f, "<b>신상</b>");
                foreach (var v in world.Villagers)
                {
                    if (v.Hidden) continue;
                    string name = v.Name + (v.Child ? " <color=#FFC8E0>아이</color>" : "");
                    if (v.Downed) name += " <color=#999999>쓰러짐</color>";
                    else if (v.Encounter != null)
                    {
                        int vi = v.Encounter.Villagers.IndexOf(v);
                        if (vi >= 0 && vi < v.Encounter.Sim.Allies.Count && v.Encounter.Sim.Allies[vi].PlayerControlled) name += " <color=#66F2FF><b>계시</b></color>";
                    }
                    else if (v.Job != null) name += " <color=#D9B26A>" + v.Job.Label + (v.Path.Count > 0 ? "하러 가는 중" : " 중") + "</color>";
                    else if (v.GoingHome) name += " <color=#AAB8FF>숙소로</color>";
                    else if (v.HasOrder) name += " <color=#FFD855>대기</color>";
                    Ui.Text(v.X, v.Y + HeightOf(v, VillagerH) + 0.6f, 6f, 0.7f, name);
                }
                foreach (var n in world.Nodes)
                    Ui.Text(n.X, World.LevelY(n.Level) + NodeLabelHeight(n), 6f, 0.7f,
                        (n.Amount > 0 ? "" : "<color=#888888>") + NodeName(n) + " " + n.Amount + "/" + n.Max + (n.Amount > 0 ? "" : "</color>"));
                foreach (var w in world.Walls)
                {
                    if (w.State == WallState.Empty) Ui.Text(w.X, SurfaceY + 1.2f, 6f, 0.7f, "<color=#CCCCCC>성벽 자리 (클릭)</color>");
                    else if (w.State == WallState.Building && w.Job != null)
                        Ui.Text(w.X, SurfaceY + WallTop(w) + 1.2f, 6f, 0.7f, "<color=#D9B26A>쌓는 중 " + w.Job.Placed + "/" + World.WallPieces + "줄</color>");
                }
                foreach (var r in world.Raiders)
                    if (r.Lurking) Ui.Text(r.X, r.Y + HeightOf(r, RaiderH) + 0.6f, 6f, 0.7f, "<color=#FF9988>" + r.Def.Name + "</color>");
                foreach (var t in world.Tiles)
                {
                    if (t.State == TileState.Open && world.Infested(t))
                        Ui.Text(World.TileCenter(t.Col), World.LevelY(t.Row) + World.RoomHeight - 0.6f, 7f, 0.7f,
                            "<color=#FF9988><b>괴물 " + world.LairOf(t).Count + "마리</b> " + (t.Hunt != null ? "토벌 중" : "토벌 필요") + "</color>");
                    if (!t.RuinEntrance) continue;
                    var x = world.Expedition;
                    string label = x != null && x.Entrance == t ? (x.Inside ? "탐험 중 (클릭)" : "탐험대가 가는 중")
                                 : t.State == TileState.Open ? "(클릭)" : "파면 열림";
                    Ui.Text(World.TileCenter(t.Col), World.LevelY(t.Row) + World.RoomHeight - 0.6f, 7f, 0.7f, "<color=#ECD193><b>유적 입구</b> " + label + "</color>");
                }
            }
            foreach (var e in world.Encounters)
            {
                if (e.InRuin || Flow.RuinView) continue;
                float top = RaiderH;                     // 교전에 낀 유닛 중 가장 큰 키 위에 띄운다
                foreach (var v in e.Villagers) top = Mathf.Max(top, HeightOf(v, VillagerH));
                foreach (var r in e.Raiders) top = Mathf.Max(top, HeightOf(r, RaiderH));
                Ui.Text(e.CenterX, e.Y + top + 1.2f, 8f, 0.7f, "<color=#FFCC66><b>전투 중</b> (유닛 클릭: 두루마리)</color>");
            }

            // 드래그로 여러 명 고르는 상자
            Vector2 gui, wp;
            if (boxing && Ui.MousePosition(out gui, out wp))
            {
                var box = new Rect(Mathf.Min(pressGui.x, gui.x), Mathf.Min(pressGui.y, gui.y),
                                   Mathf.Abs(gui.x - pressGui.x), Mathf.Abs(gui.y - pressGui.y));
                Ui.Fill(box, new Color(1f, 0.85f, 0.25f, 0.18f));
            }

            // 화면에 고정된 글자
            DrawClock();

            int enemies = world.SurfaceRaiders + world.PendingSpawns;
            string status = "신상 " + Mathf.CeilToInt(world.CoreHp) + "/" + Mathf.RoundToInt(World.CoreMaxHp);
            if (enemies > 0) status += "     <color=#FF8866>남은 적 " + enemies + "</color>";
            Ui.HudText(13.5f, 10.5f, 12f, 1f, status);
            Ui.HudText(-7.5f, 10.5f, 10f, 1f, "창고   나무 " + world.Stock[0] + "   돌 " + world.Stock[1] + "   철 " + world.Stock[2]);
            DrawHudButtons();
            if (!Flow.RuinView) DrawOffscreenHints();
            else DrawRuinHud();

            if (panelKind == PanelKind.Battle) DrawFightPanel();
            else if (panelKind == PanelKind.Guild) DrawGuildPanel();
            else if (panelKind == PanelKind.Tile) DrawTilePanel();
            else if (panelKind == PanelKind.Gather) DrawGatherPanel();
            else if (panelKind == PanelKind.Wall) DrawWallPanel();
            else if (panelKind == PanelKind.Entrance) DrawEntrancePanel();
            else if (panelKind == PanelKind.Relics) DrawRelicsPanel();
            else if (panelKind == PanelKind.Facility) DrawFacilityPanel();
            else if (panelKind == PanelKind.Hunt) DrawHuntPanel();
            else if (panelKind == PanelKind.People) DrawPeoplePanel();
            else if (panelKind == PanelKind.Roster) DrawRoster();
            else if (panelKind == PanelKind.Menu) DrawMenu();
            else if (Flow.HuntMode && !Flow.RuinView)
            {
                var r = Ui.HudRect(0f, 9.4f, 24f, 0.9f);
                Ui.Fill(r, new Color(0.45f, 0.12f, 0.08f, 0.85f));
                GUI.Label(r, "<b>토벌 모드</b> — 붉게 깜박이는 칸(괴물이 남은 땅)을 클릭해 토벌대를 보내세요 (Esc나 길드에서 끄기)", Ui.Centered);
            }
            if (Flow.TerrainMode && !Flow.RuinView) DrawTerrainBar();
            if (world.InCombat && !Flow.RuinView) DrawWorldTurn();
            if (scroll.IsOpen) { DrawScrollMarker(); scroll.Draw(world); }

            if (Flow.RuinView)
            {
                Ui.HudText(0f, -9.9f, 39f, 0.8f,
                    "마우스 휠: 확대·축소     가운데 버튼 드래그 또는 A/D/W/S·방향키: 화면 이동     Space: 유적 가운데로");
                Ui.HudText(0f, -10.6f, 39f, 0.8f,
                    "'?' 방이나 가 본 방 클릭: 탐험대 이동     싸우는 방 클릭: 전투 현황     기지 보기: 레이어 닫기 (탐험은 계속됨)");
            }
            else if (!scroll.IsOpen)
            {
                Ui.HudText(0f, -9.9f, 39f, 0.8f,
                    "마우스 휠: 확대·축소     가운데 버튼 드래그 또는 A/D/W/S·방향키: 화면 이동     Space: 신상으로");
                Ui.HudText(0f, -10.6f, 39f, 0.8f,
                    "주민 클릭: 캐릭터 시트   끌어다 놓기: 이동   빈 곳 드래그: 여러 명 선택   오른쪽 클릭: 이동   P: 멈춤   1·2·3: 배속   Esc: 메뉴");
            }

            if (noticeTime > 0f)
            {
                var nr = Ui.HudRect(0f, 5.4f, 24f, 1.1f);
                Ui.Fill(nr, new Color(0f, 0f, 0f, 0.7f));
                GUI.Label(nr, notice, Ui.Centered);
            }
            if (tuneOpen) DrawTune();
            if (world.AwaitingOmen) DrawOmen();
            else if (lookPerson != null) DrawLook();

            if (world.Fallen)
            {
                Ui.Fill(new Rect(0, 0, Screen.width, Screen.height), new Color(0f, 0f, 0f, 0.65f));
                GUI.Label(Ui.HudRect(0f, 1.5f, 34f, 4f), "신상이 무너졌습니다", Ui.Title);
                Ui.HudText(0f, -1.5f, 30f, 2f, world.Day + "일차까지 버텼습니다     R 키: 새로 하기     Esc: 시작 화면으로");
            }
            settings.Draw();
        }

        /// <summary>월드 턴: 교전이 하나라도 있으면 모든 전투가 같은 1초 박자로 진행된다. 10박자마다 새 손패.</summary>
        void DrawWorldTurn()
        {
            int beat = world.CombatBeats % BattleConfig.Sockets;
            var r = Ui.HudRect(0f, 9.45f, 15.6f, 0.8f);
            Ui.Fill(r, new Color(0.08f, 0.06f, 0.05f, 0.85f));
            GUI.Label(new Rect(r.x + 6f, r.y, r.width * 0.42f, r.height), "<b>월드 턴 " + (world.CombatBeats / BattleConfig.Sockets + 1) + "</b>  <color=#BBBBBB>" + (beat + 1) + "/" + BattleConfig.Sockets + "</color>", Ui.Label);
            for (int i = 0; i < BattleConfig.Sockets; i++)
            {
                var b = Ui.HudRect(-0.2f + i * 0.78f, 9.45f, 0.62f, 0.46f);
                Color c = i < beat ? new Color(0.55f, 0.42f, 0.25f, 1f) : new Color(0.25f, 0.22f, 0.2f, 1f);
                Ui.Fill(b, c);
                if (i == beat) Ui.Fill(new Rect(b.x, b.y, b.width * Mathf.Clamp01(world.CombatClock), b.height), new Color(1f, 0.75f, 0.3f, 1f));
            }
        }

        /// <summary>두루마리를 연 유닛 머리 위의 표시.</summary>
        void DrawScrollMarker()
        {
            var e = scroll.Fight; var u = scroll.Unit;
            if (e == null || u == null) return;
            float x, y, h;
            if (u.IsAlly && u.Index < e.Villagers.Count) { var v = e.Villagers[u.Index]; x = v.X; y = v.Y + v.Lift; h = HeightOf(v, VillagerH); }
            else if (!u.IsAlly && u.Index < e.Raiders.Count) { var rr = e.Raiders[u.Index]; x = rr.X; y = rr.Y + rr.Lift; h = HeightOf(rr, RaiderH); }
            else return;
            string color = u.IsAlly ? (u.PlayerControlled ? "#66F2FF" : "#FFE27A") : "#FF8866";
            Ui.Text(x, y + h + 1.3f + Mathf.Sin(Time.unscaledTime * 5f) * 0.12f, 2f, 0.8f, "<color=" + color + "><b>▼</b></color>");
        }

        /// <summary>화면 밖에 있는 적과 교전을 좌우 가장자리에 알려 준다.</summary>
        void DrawOffscreenHints()
        {
            float halfW = camSize * Mathf.Max(0.1f, Ui.Cam.aspect);
            float left = camX - halfW, right = camX + halfW;
            int enemiesL = 0, enemiesR = 0, fightsL = 0, fightsR = 0, villagersL = 0, villagersR = 0;
            foreach (var r in world.Raiders)
            {
                if (r.Lurking) continue;
                if (r.X < left) enemiesL++; else if (r.X > right) enemiesR++;
            }
            foreach (var e in world.Encounters) { if (e.InRuin) continue; if (e.CenterX < left) fightsL++; else if (e.CenterX > right) fightsR++; }
            foreach (var v in world.Villagers) { if (v.Hidden) continue; if (v.X < left) villagersL++; else if (v.X > right) villagersR++; }
            string l = HintText(enemiesL, fightsL, villagersL), r2 = HintText(enemiesR, fightsR, villagersR);
            if (l != null) Ui.HudText(-16.6f, 4.6f, 6f, 2.4f, "◀ 왼쪽\n" + l);
            if (r2 != null) Ui.HudText(16.6f, 4.6f, 6f, 2.4f, "오른쪽 ▶\n" + r2);
        }

        static string HintText(int enemies, int fights, int villagers)
        {
            if (enemies == 0 && fights == 0 && villagers == 0) return null;
            string t = "";
            if (enemies > 0) t += "<color=#FF8866>적 " + enemies + "</color>  ";
            if (fights > 0) t += "<color=#FFCC66>전투 " + fights + "</color>  ";
            if (villagers > 0) t += "주민 " + villagers;
            return t;
        }

        /// <summary>화면 왼쪽 위의 작은 시계.</summary>
        void DrawClock()
        {
            var r = ClockRect();
            Ui.Fill(r, new Color(0f, 0f, 0f, 0.55f));
            bool night = world.IsNight;
            float ppu = Screen.height / (2f * Ui.HalfHeight);
            var icon = new Rect(r.x + 0.25f * ppu, r.y + 0.25f * ppu, 0.5f * ppu, 0.5f * ppu);
            Ui.Fill(icon, night ? new Color(0.8f, 0.85f, 1f) : new Color(1f, 0.85f, 0.35f));
            int hour = (int)world.Hour;
            int minute = (int)((world.Hour - hour) * 60f) / 10 * 10;
            string text = world.Day + "일차  " + hour.ToString("00") + ":" + minute.ToString("00") + (night ? "  밤" : "  낮");
            GUI.Label(new Rect(r.x + 0.6f * ppu, r.y, r.width - 0.6f * ppu, r.height), text, Ui.Centered);

            // 시간 배속 버튼 (멈춤, 1·2·3배)
            for (int i = 0; i < GameFlow.SpeedCount; i++)
            {
                int sp = GameFlow.Speeds[i];
                bool on = Flow.Speed == sp, dev = sp > GameFlow.MaxSpeed;
                Ui.Button(SpeedRect(i), sp == 0 ? "멈춤" : sp + "배", on ? (sp == 0 ? ButtonRed : dev ? ButtonBlue : ButtonGold) : dev ? new Color(0.12f, 0.16f, 0.26f, 0.95f) : ButtonDark);
            }
            if (Flow.Speed == 0 && !world.AwaitingOmen)
            {
                var pr = Ui.HudRect(0f, 5.4f, 12f, 0.9f);
                if (noticeTime <= 0f) { Ui.Fill(pr, new Color(0.4f, 0.1f, 0.08f, 0.75f)); GUI.Label(pr, "<b>시간이 멈춰 있습니다</b>  (P 또는 1·2·3)", Ui.Centered); }
            }
        }

        /// <summary>전투 현황 창 (유적 안의 교전): 양쪽의 체력.</summary>
        void DrawFightPanel()
        {
            Ui.Fill(PanelRect(), PanelBack);
            var sim = panelFight.Sim;
            Ui.HudText(0f, 10.4f, 12f, 0.8f, "<b>전투 현황</b>   경과 " + (int)sim.Time + "초");
            Ui.HudText(-7.6f, 10.4f, 4f, 0.8f, "<color=#88DD99>아군</color>");
            Ui.HudText(7.6f, 10.4f, 4f, 0.8f, "<color=#FF8866>적</color>");
            for (int i = 0; i < sim.Allies.Count; i++) DrawPanelRow(sim.Allies[i], -4.7f, 9.55f - i * 0.95f, new Color(0.35f, 0.85f, 0.4f));
            for (int i = 0; i < sim.Enemies.Count; i++) DrawPanelRow(sim.Enemies[i], 4.7f, 9.55f - i * 0.95f, new Color(0.9f, 0.35f, 0.3f));
            Ui.Button(CloseButtonRect(), "닫기 (Esc)", ButtonGray);
        }

        static void DrawPanelRow(BattleUnit u, float x, float y, Color barColor)
        {
            string text = "<b>" + u.Def.Name + "</b>  ";
            if (u.Dead) text += "<color=#888888>쓰러짐</color>";
            else
            {
                text += Mathf.CeilToInt(u.Hp) + "/" + Mathf.RoundToInt(u.Def.MaxHp);
                if (u.Guarding) text += " <color=#9FC0FF>방어</color>";
            }
            Ui.HudText(x, y, 8.8f, 0.7f, text);
            Ui.Fill(Ui.HudRect(x, y - 0.42f, 7.6f, 0.16f), new Color(0f, 0f, 0f, 0.6f));
            float frac = Mathf.Clamp01(u.Hp / u.Def.MaxHp);
            if (frac > 0f) Ui.Fill(Ui.HudRect(x - 3.8f + 3.8f * frac, y - 0.42f, 7.6f * frac, 0.16f), barColor);
        }

        /// <summary>길드 창: 토벌 의뢰(토벌 모드 켜기·끄기). 땅 파기는 지형 수정 모드로 옮겨 갔다.</summary>
        void DrawGuildPanel()
        {
            Ui.Fill(PanelRect(), PanelBack);
            int lairs = 0;
            foreach (var t in world.Tiles) if (t.State == TileState.Open && world.Infested(t)) lairs++;
            Ui.HudText(0f, 10.4f, 16f, 0.8f, "<b>길드</b>   괴물이 남은 땅 " + lairs + "곳");
            Ui.HudText(0f, 9.4f, 18f, 0.8f, Flow.HuntMode
                ? "토벌 모드가 켜져 있습니다. 붉은 칸을 클릭해 토벌대를 보내세요."
                : "판 땅에 남은 괴물을 물리칠 토벌대를 보냅니다. 땅 파기와 시설 짓기는 '지형 수정' 버튼에서.");
            if (Flow.HuntMode) Ui.Button(GuildToggleRect(), "토벌 종료", ButtonRed);
            else Ui.Button(GuildToggleRect(), "의뢰: 괴물 토벌", ButtonGold);
            Ui.Button(CancelDigRect(), "허물기", ButtonRed);
            Ui.Button(CloseButtonRect(), "닫기 (Esc)", ButtonGray);
        }

        /// <summary>땅 파기 창: 조건, 주민을 넣는 슬롯, 진행 상황.</summary>
        void DrawTilePanel()
        {
            Ui.Fill(PanelRect(), PanelBack);
            var t = panelTile;
            string where = "지하 " + (t.Row + 1) + "층 땅";
            Ui.Button(CloseButtonRect(), "닫기 (Esc)", ButtonGray);

            if (t.State == TileState.Digging && t.Job != null)
            {
                var job = t.Job;
                Ui.HudText(0f, 10.4f, 14f, 0.8f, "<b>" + where + " 파는 중</b>");
                string names = "";
                foreach (var v in job.Workers) names += (names.Length > 0 ? ", " : "") + v.Name + (v.Downed ? "(쓰러짐)" : "");
                Ui.HudText(0f, 9.5f, 18f, 0.8f, "일꾼: " + names);
                float frac = Mathf.Clamp01(job.Progress / job.Required);
                Ui.Fill(Ui.HudRect(0f, 8.6f, 14f, 0.5f), new Color(0f, 0f, 0f, 0.6f));
                if (frac > 0f) Ui.Fill(Ui.HudRect(-7f + 7f * frac, 8.6f, 14f * frac, 0.5f), SelectColor);
                Ui.HudText(0f, 8.6f, 14f, 0.5f, Mathf.RoundToInt(frac * 100f) + "%");
                Ui.HudText(0f, 7.7f, 18f, 0.8f, "일꾼이 자리에 도착하면 파기 시작합니다. 여럿이, 힘이 셀수록 빨라집니다.");
                Ui.Button(CancelDigRect(), "파기 취소", ButtonRed);
                return;
            }

            Ui.HudText(0f, 10.4f, 14f, 0.8f, "<b>" + where + " 파기</b>");
            if (!world.CanDig(t))
            {
                Ui.HudText(0f, 8.6f, 18f, 0.8f, "아직 닿을 수 없는 땅입니다. 위나 옆의 땅을 먼저 파세요 (괴물이 남은 칸 옆은 안 됩니다).");
                return;
            }

            int slots = World.SlotsFor(t.Row);
            string cond = "조건: " + World.RequiredFor(t.Row) + "명 이상";
            if (World.NeedsFront(t.Row)) cond += " · 앞줄(탱커) 1명 포함";
            cond += "     한 명이 팔 때 " + Mathf.RoundToInt(World.DigSeconds(t.Row)) + "초     괴물이 나올 위험: " + World.DangerName(t.Row);
            Ui.HudText(0f, 9.6f, 18f, 0.7f, cond);

            DrawSlots(slots);
            DrawStartButton("파기 시작", world.CheckParty(t, draft));
        }

        /// <summary>자원 수집 창.</summary>
        void DrawGatherPanel()
        {
            Ui.Fill(PanelRect(), PanelBack);
            Ui.Button(CloseButtonRect(), "닫기 (Esc)", ButtonGray);
            var n = panelNode;
            string name = NodeName(n);
            Ui.HudText(0f, 10.4f, 16f, 0.8f, "<b>" + name + "</b>   남은 양 " + n.Amount + "/" + n.Max
                + "     창고의 " + World.ResourceNames[(int)n.Type] + " " + world.Stock[(int)n.Type]);
            if (n.Job != null)
            {
                string names = "";
                foreach (var v in n.Job.Workers) names += (names.Length > 0 ? ", " : "") + v.Def.Name;
                Ui.HudText(0f, 9.3f, 18f, 0.8f, "캐는 중: " + names);
                Ui.HudText(0f, 8.3f, 18f, 0.8f, "캔 자원은 바로 창고로 들어갑니다. 다 캐면 일꾼은 자동으로 풀려납니다.");
                Ui.Button(CancelDigRect(), "수집 그만", ButtonRed);
                return;
            }
            Ui.HudText(0f, 9.6f, 18f, 0.7f, "최대 " + World.GatherSlots + "명     한 명이 " + Mathf.RoundToInt(World.GatherSeconds)
                + "초에 1개     다 캐도 시간이 지나면 다시 찹니다");
            DrawSlots(World.GatherSlots);
            DrawStartButton("수집 시작", world.CheckGather(n, draft));
        }

        static string NodeName(ResourceNode n)
        {
            if (n.Type == ResourceType.Wood) return "나무";
            if (n.Type == ResourceType.Stone) return n.Level < 0 ? "바위" : "돌 광맥";
            return "철 광맥";
        }

        /// <summary>성벽 창: 재료 고르기와 쌓을 주민, 쌓는 중의 진행, 다 쌓은 성벽의 내구.</summary>
        void DrawWallPanel()
        {
            Ui.Fill(PanelRect(), PanelBack);
            Ui.Button(CloseButtonRect(), "닫기 (Esc)", ButtonGray);
            var w = panelWall;
            string mat = World.ResourceNames[(int)w.Material];

            if (w.State == WallState.Building && w.Job != null)
            {
                Ui.HudText(0f, 10.4f, 14f, 0.8f, "<b>" + mat + " 성벽 쌓는 중</b>");
                Ui.HudText(0f, 9.4f, 18f, 0.8f, "쌓는 주민: " + w.Job.Workers[0].Def.Name);
                Ui.HudText(0f, 8.5f, 18f, 0.8f, w.Job.Placed + "/" + World.WallPieces + "줄"
                    + (w.Job.Workers[0].Path.Count > 0 ? "     (성벽 자리로 가는 중)" : ""));
                Ui.HudText(0f, 7.6f, 18f, 0.8f, "주민이 자리에 서 있는 동안 한 줄씩 올라갑니다. 내구는 재료가 정합니다.");
                Ui.Button(CancelDigRect(), "쌓기 취소", ButtonRed);
                return;
            }
            if (w.State == WallState.Built)
            {
                Ui.HudText(0f, 10.4f, 14f, 0.8f, "<b>" + mat + " 성벽</b>");
                Ui.HudText(0f, 9.4f, 18f, 0.8f, "내구 " + Mathf.CeilToInt(w.Hp) + "/" + Mathf.RoundToInt(w.MaxHp));
                Ui.HudText(0f, 8.5f, 18f, 0.8f, mat + " 성벽의 기본 내구 " + Mathf.RoundToInt(World.WallBaseHp[(int)w.Material]));
                Ui.HudText(0f, 7.6f, 18f, 0.8f, "적은 성벽을 부숴야 지나갑니다. 주민은 그냥 지나다니고, 뒷줄은 성벽 뒤에서 쏩니다.");
                Ui.Button(CancelDigRect(), "허물기", ButtonRed);
                return;
            }

            Ui.HudText(0f, 10.4f, 16f, 0.8f, "<b>성벽 쌓기</b>   자원 " + World.WallCost + "개");
            for (int i = 0; i < 3; i++)
            {
                string label = World.ResourceNames[i] + " (재고 " + world.Stock[i] + ")  내구 " + Mathf.RoundToInt(World.WallBaseHp[i]);
                var c = ResourceColors[i] * (i == wallMaterial ? 0.95f : 0.4f); c.a = 0.95f;
                Ui.Button(RowRect(i, 3, 9.6f), (i == wallMaterial ? "▶ " : "") + label, c);
            }
            DrawSlots(1);
            DrawStartButton("쌓기 시작", world.CheckBuild(w, (ResourceType)wallMaterial, draft));
        }
        // ───────── 유적 레이어 ─────────

        /// <summary>레이어를 놓을 자리: 입구 타일 위쪽 지하, 맵 카메라가 갈 수 있는 범위 한가운데.</summary>
        static Vector2 LayerOrigin(Tile t)
        {
            float half = Ruin.Width * RoomW / 2f + 2f;
            float x = Mathf.Clamp(World.TileCenter(t.Col), -World.MapHalfWidth + half, World.MapHalfWidth - half);
            float bottom = World.LevelY(World.Rows - 1) - 2.5f, top = Ui.HalfHeight;
            return new Vector2(x, (bottom + top) / 2f);
        }

        static Vector2 RoomCenter(Vector2 origin, int x, int y)
        {
            return new Vector2(origin.x + (x - (Ruin.Width - 1) / 2f) * RoomW, origin.y + ((Ruin.Height - 1) / 2f - y) * RoomH);
        }

        static float RoomFloor(Vector2 center) { return center.y - (RoomH - RoomInset) / 2f; }

        void OpenRuinView()
        {
            var x = world.Expedition;
            if (x == null || !x.Inside || Flow.RuinView) return;
            Flow.BaseCamX = camX; Flow.BaseCamY = camY; Flow.BaseCamSize = camSize;   // 기지 카메라는 맡겨 두었다가 닫을 때 되돌린다
            Flow.RuinView = true;
            var o = LayerOrigin(x.Entrance);
            camX = o.x; camY = o.y; camSize = RuinCamSize;
            Ui.SetView(camX, camY, camSize);
            ClosePanel();
            selection.Clear();
        }

        void CloseRuinView()
        {
            if (!Flow.RuinView) return;
            Flow.RuinView = false;
            camX = Flow.BaseCamX; camY = Flow.BaseCamY; camSize = Flow.BaseCamSize;
            Ui.SetView(camX, camY, camSize);
            pressed = null; dragging = false; boxing = false;
            closedThisFrame = true;                              // 이 프레임의 클릭은 기지로 넘기지 않는다
            if (panelKind == PanelKind.Battle && panelFight != null && panelFight.InRuin) ClosePanel();
        }

        /// <summary>유적 레이어를 탐험 상태에 맞춘다. 탐험이 끝나면 레이어를 닫고 결과를 알린다.</summary>
        void SyncRuin()
        {
            var x = world.Expedition;
            if (lastExpedition != null && x != lastExpedition && lastExpedition.Inside)
            {
                var done = lastExpedition;
                bool wiped = done.Workers.Count > 0 && done.Workers.TrueForAll(v => v.Downed);
                if (wiped) notice = "<color=#E3A3AB>탐험대가 모두 쓰러져 입구로 실려 나왔습니다.</color> 입구는 남아 있습니다.";
                else notice = "탐험대가 <color=#ECD193>" + (done.Relic != null ? done.Relic.Name : "유물") + "</color>을(를) 들고 돌아왔습니다.";
                noticeTime = 6f;
            }
            lastExpedition = x;

            var ruin = x != null && x.Inside ? x.Ruin : null;
            if (layer != null && layer.Ruin != ruin) { Destroy(layer.Root.gameObject); layer = null; }
            if (ruin == null) { CloseRuinView(); return; }
            if (layer == null) layer = CreateLayer(x);
            layer.Root.gameObject.SetActive(Flow.RuinView);
            if (!Flow.RuinView) return;

            var tint = ruin.Info.Tint;
            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 5f);
            for (int rx = 0; rx < Ruin.Width; rx++)
                for (int ry = 0; ry < Ruin.Height; ry++)
                {
                    var room = ruin.Rooms[rx, ry];
                    Color c;
                    if (!ruin.Revealed(room)) c = Color.Lerp(Hex(tint[0]), FogColor, 0.6f);          // 가려진 방
                    else if (!room.Visited) c = Hex(tint[1]);                                          // "?" 방
                    else if (room.Type == RoomType.Entrance) c = Hex(tint[3]);
                    else if (room.Type == RoomType.Relic) c = Color.Lerp(Hex(tint[2]), RelicColor, 0.6f);
                    else c = Hex(tint[2]);
                    if (x.Fight != null && room == x.Room) c = Color.Lerp(c, FightColor, 0.4f + 0.4f * pulse);
                    if (room == hoverRoom && ruin.Revealed(room)) c = Color.Lerp(c, Color.white, 0.25f);
                    layer.Rooms[rx, ry].color = c;
                }
            // 길(문): 양쪽 방이 보이고 한쪽이라도 가 본 곳만
            for (int rx = 0; rx < Ruin.Width; rx++)
                for (int ry = 0; ry < Ruin.Height; ry++)
                {
                    var a = ruin.Rooms[rx, ry];
                    if (rx + 1 < Ruin.Width) ShowDoor(layer.DoorsRight[rx, ry], ruin, a, ruin.Rooms[rx + 1, ry], tint);
                    if (ry + 1 < Ruin.Height) ShowDoor(layer.DoorsDown[rx, ry], ruin, a, ruin.Rooms[rx, ry + 1], tint);
                }

            // 탐험대와 크리처
            var from = RoomCenter(layer.Origin, x.Room.X, x.Room.Y);
            var to = x.Route.Count > 0 ? RoomCenter(layer.Origin, x.Route[0].X, x.Route[0].Y) : from;
            var pos = Vector2.Lerp(from, to, x.Step);
            float floor = RoomFloor(from) + (RoomFloor(to) - RoomFloor(from)) * x.Step;
            bool fight = x.Fight != null;
            float gap = fight ? 1.3f : 1.8f;
            int used = 0;
            for (int i = 0; i < x.Workers.Count; i++)
            {
                var v = x.Workers[i];
                float ux = pos.x + (i - (x.Workers.Count - 1) / 2f) * gap - (fight ? 1.7f : 0f);
                PlaceRuinUnit(used++, v.Def, ux, floor, false, v.Downed, v);
            }
            if (fight)
            {
                var sim = x.Fight.Sim;
                for (int j = 0; j < sim.Enemies.Count; j++)
                {
                    if (sim.Enemies[j].Dead) continue;
                    PlaceRuinUnit(used++, sim.Enemies[j].Def, pos.x + 1.6f + j * 1.3f, floor, true, false);
                }
            }
            for (int i = used; i < layer.Units.Count; i++) layer.Units[i].Root.gameObject.SetActive(false);
        }

        static void ShowDoor(SpriteRenderer door, Ruin ruin, RuinRoom a, RuinRoom b, uint[] tint)
        {
            bool on = ruin.Linked(a, b) && ruin.Revealed(a) && ruin.Revealed(b) && (a.Visited || b.Visited);
            door.enabled = on;
            if (on) door.color = a.Visited && b.Visited ? Hex(tint[2]) : Hex(tint[1]);
        }

        RuinLayer CreateLayer(Expedition x)
        {
            var L = new RuinLayer();
            L.Ruin = x.Ruin;
            L.Origin = LayerOrigin(x.Entrance);
            L.Root = Gfx.Group("RuinLayer", transform, Vector2.zero);
            var tint = x.Ruin.Info.Tint;
            Gfx.Box("Veil", L.Root, Vector2.zero, new Vector2(1200f, 800f), new Color(0.03f, 0.03f, 0.06f, 0.78f), OrderVeil);
            Gfx.Box("Frame", L.Root, L.Origin, new Vector2(Ruin.Width * RoomW + 0.8f, Ruin.Height * RoomH + 0.8f), Hex(tint[0]), OrderRuinFrame);
            L.Rooms = new SpriteRenderer[Ruin.Width, Ruin.Height];
            L.DoorsRight = new SpriteRenderer[Ruin.Width - 1, Ruin.Height];
            L.DoorsDown = new SpriteRenderer[Ruin.Width, Ruin.Height - 1];
            var roomSize = new Vector2(RoomW - RoomInset, RoomH - RoomInset);
            for (int rx = 0; rx < Ruin.Width; rx++)
                for (int ry = 0; ry < Ruin.Height; ry++)
                {
                    var c = RoomCenter(L.Origin, rx, ry);
                    L.Rooms[rx, ry] = Gfx.Box("Room", L.Root, c, roomSize, Hex(tint[1]), OrderRuinRoom);
                    if (rx + 1 < Ruin.Width)      // 옆방으로 가는 문: 바닥에 붙은 통로
                        L.DoorsRight[rx, ry] = Gfx.Box("DoorR", L.Root, new Vector2(c.x + RoomW / 2f, RoomFloor(c) + 1.7f), new Vector2(RoomInset + 0.2f, 3.4f), Hex(tint[2]), OrderRuinRoom);
                    if (ry + 1 < Ruin.Height)     // 아래층으로 가는 구멍
                        L.DoorsDown[rx, ry] = Gfx.Box("DoorD", L.Root, new Vector2(c.x, c.y - RoomH / 2f), new Vector2(2.4f, RoomInset + 0.2f), Hex(tint[2]), OrderRuinRoom);
                }
            return L;
        }

        /// <summary>유적 안의 유닛 하나: 맵과 같은 그림(없으면 박스). 크리처는 왼쪽을 본다.</summary>
        void PlaceRuinUnit(int index, UnitDef def, float x, float floor, bool faceLeft, bool downed, Villager who = null)
        {
            while (layer.Units.Count <= index) layer.Units.Add(new RuinUnit());
            var u = layer.Units[index];
            if (u.Def != def)
            {
                if (u.Root != null) Destroy(u.Root.gameObject);
                u.Def = def;
                u.Face = null; u.Anim = null;
                u.Root = Gfx.Group(def.Name, layer.Root, Vector2.zero);
                var body = who != null ? BodyArt.Get(who.Child) : null;       // 탐험대는 맵과 같은 베이스 바디
                var art = body != null ? body.Stand : ArtLibrary.Get(def.SpriteId);
                u.HasArt = art != null;
                u.IsBody = body != null;
                if (u.HasArt)
                {
                    var size = body != null ? new Vector2(body.W, body.H) : ArtLibrary.Size(art);
                    u.W = size.x; u.H = size.y;
                    u.Body = Gfx.SpriteBox("Body", u.Root, art, Vector2.zero, OrderRuinUnit);
                    if (body != null) { u.Anim = body; u.Face = FaceView.Attach(u.Body.transform, body, OrderRuinUnit); }
                }
                else
                {
                    u.W = VillagerW; u.H = VillagerH;
                    u.Body = Gfx.Box("Body", u.Root, Vector2.zero, Vector2.one, new Color(def.R, def.G, def.B), OrderRuinUnit);
                }
            }
            u.Root.gameObject.SetActive(true);
            u.Root.localPosition = new Vector3(x, floor, 0f);
            var t = u.Body.transform;
            if (u.HasArt)
            {
                u.Body.flipX = faceLeft;
                var tone = u.IsBody && who != null ? BodyArt.Skin(who) : Color.white;
                u.Body.color = downed ? new Color(tone.r * 0.6f, tone.g * 0.6f, tone.b * 0.65f) : tone;
                if (u.Face != null && who != null) u.Face.Show(u.Anim, 0, 0, faceLeft, tone, BodyArt.Eye(who), downed ? 0.6f : 1f);
                t.localRotation = downed ? Quaternion.Euler(0f, 0f, 90f) : Quaternion.identity;   // 쓰러진 사람은 업혀 다닌다 (눕혀서 그림)
                t.localPosition = downed ? new Vector3(u.H / 2f, u.W / 2f, 0f) : Vector3.zero;
            }
            else
            {
                u.Body.color = downed ? new Color(def.R, def.G, def.B) * 0.5f : new Color(def.R, def.G, def.B);
                t.localScale = downed ? new Vector3(u.H, u.W * 0.6f, 1f) : new Vector3(u.W, u.H, 1f);
                t.localPosition = downed ? new Vector3(0f, u.W * 0.3f, 0f) : new Vector3(0f, u.H / 2f, 0f);
            }
        }

        RuinRoom RoomAt(Vector2 wp)
        {
            if (layer == null) return null;
            for (int rx = 0; rx < Ruin.Width; rx++)
                for (int ry = 0; ry < Ruin.Height; ry++)
                {
                    var c = RoomCenter(layer.Origin, rx, ry);
                    if (Mathf.Abs(wp.x - c.x) <= RoomW / 2f && Mathf.Abs(wp.y - c.y) <= RoomH / 2f) return layer.Ruin.Rooms[rx, ry];
                }
            return null;
        }

        /// <summary>유적 레이어에서의 클릭: 방을 누르면 탐험대가 그 방으로 간다. 싸우는 방을 누르면 전투 현황.</summary>
        void HandleRuinMouse(Mouse mouse, Vector2 gui, Vector2 wp)
        {
            dropMarker.enabled = false;
            pressed = null; dragging = false; boxing = false;
            var x = world.Expedition;
            hoverRoom = RoomAt(wp);
            if (x == null || !x.Inside || !mouse.leftButton.wasPressedThisFrame) return;
            var room = hoverRoom;
            if (room == null || !layer.Ruin.Revealed(room)) { ClosePanel(); return; }
            if (x.Fight != null)
            {
                if (room == x.Room) OpenFightPanel(x.Fight);
                else { notice = "싸움이 끝나야 움직일 수 있습니다"; noticeTime = 2f; }
                return;
            }
            if (room == x.Room && x.Route.Count == 0) return;
            if (!world.MoveExpedition(room)) { notice = "지금은 그 방으로 갈 수 없습니다"; noticeTime = 2f; }
        }

        /// <summary>유적의 방 위에 붙는 글자.</summary>
        void DrawRuinLabels()
        {
            if (layer == null) return;
            var x = world.Expedition;
            var ruin = layer.Ruin;
            foreach (var room in ruin.Rooms)
            {
                if (!ruin.Revealed(room)) continue;
                var c = RoomCenter(layer.Origin, room.X, room.Y);
                float top = c.y + (RoomH - RoomInset) / 2f - 0.6f;
                if (!room.Visited) { GUI.Label(Ui.GuiRect(c.x, c.y, 3f, 2f), "?", Ui.Title); continue; }
                string label = null;
                if (room.Type == RoomType.Entrance) label = x != null && x.Relic != null ? "<b>입구</b> (나가기 가능)" : "<b>입구</b>";
                else if (room.Type == RoomType.Relic) label = room.Cleared ? "<color=#ECD193><b>유물 방</b> (얻음)</color>" : "<color=#ECD193><b>유물 방</b></color>";
                if (x != null && x.Fight != null && room == x.Room) label = "<color=#F6D3D4><b>전투 중</b> (클릭)</color>";
                if (label != null) Ui.Text(c.x, top, RoomW, 0.7f, label);
            }
        }

        Rect RuinButtonRect() { return Ui.HudRect(3.6f, 10.5f, 4.6f, 0.9f); }
        Rect RelicButtonRect() { return Ui.HudRect(-0.9f, 10.5f, 3.8f, 0.9f); }
        Rect LeaveButtonRect() { return Ui.HudRect(13.5f, -8.1f, 6f, 0.9f); }

        bool RuinButtonVisible { get { return world.Expedition != null && world.Expedition.Inside; } }
        static Rect SpeedRect(int i) { return Ui.HudRect(-18.95f + i * 1.7f, 9.45f, 1.6f, 0.8f); }
        Rect PeopleButtonRect() { return Ui.HudRect(-16.4f, 8.45f, 6.8f, 0.9f); }
        Rect TerrainButtonRect() { return Ui.HudRect(-16.4f, 7.4f, 6.8f, 0.9f); }
        Rect TestSpawnButtonRect() { return Ui.HudRect(-16.4f, 6.35f, 6.8f, 0.9f); }
        Rect TestBirthButtonRect() { return Ui.HudRect(-16.4f, 5.3f, 6.8f, 0.9f); }
        Rect TuneButtonRect() { return Ui.HudRect(-16.4f, world.Sandbox ? 4.25f : 6.35f, 6.8f, 0.9f); }
        Rect MenuButtonRect() { return Ui.HudRect(18.0f, 9.45f, 3.6f, 0.8f); }

        /// <summary>화면 위쪽의 유물·유적 버튼, 유적 레이어의 나가기 버튼, 왼쪽의 주민·지형 수정 버튼, 아래쪽의 지형 수정 도구.</summary>
        bool ClickHud(Vector2 gui)
        {
            for (int i = 0; i < GameFlow.SpeedCount; i++)
                if (SpeedRect(i).Contains(gui))
                {
                    int sp = GameFlow.Speeds[i];
                    if (!world.AwaitingOmen) Flow.Speed = sp;
                    if (sp > 0) lastSpeed = sp;
                    return true;
                }
            if (MenuButtonRect().Contains(gui)) { bool open = panelKind == PanelKind.Menu; ClosePanel(); if (!open) panelKind = PanelKind.Menu; return true; }
            if (!Flow.RuinView && world.Sandbox && TestSpawnButtonRect().Contains(gui))
            {
                // 실험용 맵: 보고 있는 곳 근처(성벽 안쪽)에 적 3마리를 불러온다
                float x = Mathf.Clamp(camX, -40f, 40f);
                world.SpawnTestRaiders(x >= 0f ? x + 14f : x - 14f, 3);
                notice = "적 3마리를 불러왔습니다"; noticeTime = 2f;
                return true;
            }
            if (!Flow.RuinView && world.Sandbox && TestBirthButtonRect().Contains(gui))
            {
                // 실험용 맵: 지상의 성인 둘 사이에서 아이가 태어난다 (외형 정하기 창이 바로 뜬다)
                if (world.SpawnTestBirth() == null) { notice = "지상에 쉬고 있는 성인이 둘 이상 있어야 합니다"; noticeTime = 2.5f; }
                return true;
            }
            if (!Flow.RuinView && TuneButtonRect().Contains(gui)) { tuneOpen = !tuneOpen; tuneDrag = -1; tuneHeld = false; return true; }
            if (!Flow.RuinView)
            {
                if (PeopleButtonRect().Contains(gui))
                {
                    bool open = panelKind == PanelKind.Roster;
                    ClosePanel();
                    if (!open) panelKind = PanelKind.Roster;
                    return true;
                }
                if (TerrainButtonRect().Contains(gui))
                {
                    Flow.TerrainMode = !Flow.TerrainMode;
                    Flow.TerrainTool = -1;
                    if (panelKind == PanelKind.Tile) ClosePanel();
                    return true;
                }
                if (Flow.TerrainMode)
                    for (int i = 0; i <= Facilities.All.Length + 1; i++)
                        if (TerrainToolRect(i).Contains(gui))
                        {
                            if (i == Facilities.All.Length + 1) { Flow.TerrainMode = false; Flow.TerrainTool = -1; }
                            else Flow.TerrainTool = i - 1;                // 0번 = 땅 파기(-1), 그 뒤로 시설
                            if (panelKind == PanelKind.Tile) ClosePanel();
                            return true;
                        }
            }
            if (RelicButtonRect().Contains(gui)) { bool open = panelKind == PanelKind.Relics; ClosePanel(); if (!open) panelKind = PanelKind.Relics; return true; }
            if (RuinButtonVisible && RuinButtonRect().Contains(gui))
            {
                if (Flow.RuinView) CloseRuinView(); else OpenRuinView();
                return true;
            }
            if (Flow.RuinView && LeaveButtonRect().Contains(gui))
            {
                if (world.CanLeaveRuin) world.LeaveRuin();
                return true;
            }
            return false;
        }

        void DrawHudButtons()
        {
            DrawCard();
            Ui.Button(MenuButtonRect(), "메뉴 (Esc)", panelKind == PanelKind.Menu ? ButtonBlue : ButtonDark);
            if (!Flow.RuinView)
            {
                int kids = 0;
                foreach (var v in world.Villagers) if (v.Child) kids++;
                Ui.Button(PeopleButtonRect(), "주민 " + world.Villagers.Count + (kids > 0 ? " (아이 " + kids + ")" : ""), panelKind == PanelKind.Roster ? ButtonBlue : ButtonDark);
                Ui.Button(TerrainButtonRect(), Flow.TerrainMode ? "지형 수정 끄기" : "지형 수정", Flow.TerrainMode ? ButtonGold : ButtonDark);
                if (world.Sandbox) Ui.Button(TestSpawnButtonRect(), "적 불러오기 (시험)", ButtonRed);
                if (world.Sandbox) Ui.Button(TestBirthButtonRect(), "아이 태어나기 (시험)", ButtonBlue);
                Ui.Button(TuneButtonRect(), "속도 조절", tuneOpen ? ButtonBlue : ButtonDark);
            }
            Ui.Button(RelicButtonRect(), "유물 " + world.Relics.Count, ButtonDark);
            if (RuinButtonVisible) Ui.Button(RuinButtonRect(), Flow.RuinView ? "기지 보기" : "유적 (탐험 중)", Flow.RuinView ? ButtonBlue : ButtonGold);
        }

        /// <summary>유적 레이어를 보는 동안 아래쪽에 뜨는 탐험대 현황.</summary>
        void DrawRuinHud()
        {
            var x = world.Expedition;
            if (x == null || !x.Inside) return;
            var box = Ui.HudRect(0f, -7.9f, 39f, 2.6f);
            Ui.Fill(box, new Color(0.04f, 0.05f, 0.08f, 0.9f));
            var info = x.Ruin.Info;
            string state = x.Fight != null ? "<color=#E3A3AB>크리처와 싸우는 중</color>"
                         : x.Route.Count > 0 ? "이동 중"
                         : x.Relic != null ? (x.Room == x.Ruin.Entrance ? "입구에 도착 — 나갈 수 있습니다" : "유물을 얻었습니다. 입구 방으로 돌아가면 나갈 수 있습니다")
                         : "가고 싶은 방을 클릭하세요";
            Ui.HudText(-10f, -6.95f, 18f, 0.8f, "<b>" + info.Name + "</b>     " + state);
            for (int i = 0; i < x.Workers.Count; i++)
            {
                var v = x.Workers[i];
                string text = "<b>" + v.Def.Name + "</b>  " + (v.Downed ? "<color=#888888>쓰러짐</color>" : Mathf.CeilToInt(v.Hp) + "/" + Mathf.RoundToInt(v.Def.MaxHp));
                Ui.HudText(-14.5f + i * 8.6f, -7.9f, 8.4f, 0.7f, text);
                Ui.Fill(Ui.HudRect(-14.5f + i * 8.6f, -8.45f, 7f, 0.16f), new Color(0f, 0f, 0f, 0.6f));
                float frac = Mathf.Clamp01(v.Hp / v.Def.MaxHp);
                if (frac > 0f) Ui.Fill(Ui.HudRect(-14.5f + i * 8.6f - 3.5f + 3.5f * frac, -8.45f, 7f * frac, 0.16f), new Color(0.35f, 0.85f, 0.4f));
            }
            if (world.CanLeaveRuin) Ui.Button(LeaveButtonRect(), "나가기", ButtonGold);
            else Ui.Button(LeaveButtonRect(), "<color=#888888>나가기 (유물을 들고 입구에서)</color>", ButtonDark);
        }

        // ───────── 속도 조절 창 (주민의 이동 속도와 걷기 프레임 속도) ─────────
        // 왼쪽의 '속도 조절' 버튼으로 연다. 막대를 끌어 바꾸면 바로 적용되고, 값은 PlayerPrefs에 남아 다음에 켤 때도 그대로다.

        const float TuneSpeedMin = 0.2f, TuneSpeedMax = 6f;      // 이동 속도 (어른 기준, 초당 칸)
        const float TuneFpsMin = 1f, TuneFpsMax = 24f;           // 걷기 프레임 (초당 장)
        const float AdultMoveSpeed = 10f;                        // People.BuildDef의 어른 이동 속도 (배율을 초당 칸으로 보여 주려고)
        const string TuneSpeedKey = "tune.villagerSpeed", TuneFpsKey = "tune.walkFps", TuneStepKey = "tune.walkStep";

        static Rect TuneRect() { return Ui.HudRect(-5.4f, 3.0f, 14.4f, 5.0f); }
        static Rect TuneSliderRect(int i) { return Ui.HudRect(-4.2f, 3.4f - i * 1.3f, 7.6f, 0.36f); }
        static Rect TuneResetRect() { return Ui.HudRect(-8.6f, 1.05f, 4.6f, 0.75f); }
        static Rect TuneStepRect() { return Ui.HudRect(-2.5f, 1.05f, 7.2f, 0.75f); }
        static Rect TuneCloseRect() { return Ui.HudRect(1.2f, 5.05f, 0.8f, 0.6f); }

        void LoadTune()
        {
            World.VillagerSpeedFactor = Mathf.Clamp(PlayerPrefs.GetFloat(TuneSpeedKey, World.VillagerSpeedFactor), TuneSpeedMin / AdultMoveSpeed, TuneSpeedMax / AdultMoveSpeed);
            BodyArt.WalkFps = Mathf.Clamp(PlayerPrefs.GetFloat(TuneFpsKey, BodyArt.WalkFps), TuneFpsMin, TuneFpsMax);
            BodyArt.WalkStep = Mathf.Clamp(PlayerPrefs.GetInt(TuneStepKey, BodyArt.WalkStep), 1, 3);
            world.ApplyVillagerSpeed();
        }

        void SaveTune()
        {
            PlayerPrefs.SetFloat(TuneSpeedKey, World.VillagerSpeedFactor);
            PlayerPrefs.SetFloat(TuneFpsKey, BodyArt.WalkFps);
            PlayerPrefs.SetInt(TuneStepKey, BodyArt.WalkStep);
            PlayerPrefs.Save();
        }

        void SetTune(int i, float t)
        {
            t = Mathf.Clamp01(t);
            if (i == 0)
            {
                float cells = Mathf.Round(Mathf.Lerp(TuneSpeedMin, TuneSpeedMax, t) * 20f) / 20f;      // 0.05칸 단위
                World.VillagerSpeedFactor = cells / AdultMoveSpeed;
                world.ApplyVillagerSpeed();
            }
            else BodyArt.WalkFps = Mathf.Round(Mathf.Lerp(TuneFpsMin, TuneFpsMax, t) * 2f) / 2f;        // 0.5장 단위
        }

        /// <summary>창이 입력을 썼으면 true (맵으로 넘기지 않는다).</summary>
        bool HandleTune()
        {
            var mouse = Mouse.current;
            Vector2 gui, wp;
            if (mouse == null || !Ui.MousePosition(out gui, out wp)) return false;
            if (!mouse.leftButton.isPressed)
            {
                if (tuneDrag >= 0) SaveTune();
                tuneDrag = -1; tuneHeld = false;
                return false;
            }
            if (mouse.leftButton.wasPressedThisFrame)
            {
                tuneHeld = TuneRect().Contains(gui);
                if (!tuneHeld) return false;
                if (TuneCloseRect().Contains(gui)) { tuneOpen = false; tuneHeld = false; return true; }
                if (TuneResetRect().Contains(gui))
                {
                    World.VillagerSpeedFactor = World.DefaultVillagerSpeedFactor;
                    BodyArt.WalkFps = BodyArt.DefaultWalkFps;
                    BodyArt.WalkStep = BodyArt.DefaultWalkStep;
                    world.ApplyVillagerSpeed();
                    SaveTune();
                    return true;
                }
                if (TuneStepRect().Contains(gui)) { BodyArt.WalkStep = BodyArt.WalkStep % 3 + 1; SaveTune(); return true; }      // 1 → 2 → 3 → 1
                for (int i = 0; i < 2; i++)
                {
                    var s = TuneSliderRect(i);
                    var hit = new Rect(s.x - 10f, s.y - s.height * 1.4f, s.width + 20f, s.height * 3.8f);     // 막대보다 넉넉하게 잡힌다
                    if (hit.Contains(gui)) tuneDrag = i;
                }
            }
            if (tuneDrag >= 0)
            {
                var s = TuneSliderRect(tuneDrag);
                SetTune(tuneDrag, (gui.x - s.x) / s.width);
            }
            return tuneHeld;
        }

        void DrawTune()
        {
            Ui.Fill(TuneRect(), PanelBack);
            Ui.HudText(-5.4f, 5.05f, 10f, 0.7f, "<b>속도 조절</b>  <color=#999999>(주민)</color>");
            Ui.Button(TuneCloseRect(), "×", ButtonDark);
            float cells = World.VillagerSpeedFactor * AdultMoveSpeed;
            DrawTuneRow(0, "이동 속도", cells.ToString("0.00") + "칸/초", Mathf.InverseLerp(TuneSpeedMin, TuneSpeedMax, cells));
            DrawTuneRow(1, "걷기 프레임", BodyArt.WalkFps.ToString("0.0") + "장/초", Mathf.InverseLerp(TuneFpsMin, TuneFpsMax, BodyArt.WalkFps));
            Ui.Button(TuneResetRect(), "기본값으로", ButtonGray);
            int shown = (BodyArt.WalkFrames + BodyArt.WalkStep - 1) / BodyArt.WalkStep;
            Ui.Button(TuneStepRect(), (BodyArt.WalkStep == 1 ? "프레임 모두 사용" : BodyArt.WalkStep == 2 ? "한 장씩 건너뜀" : "두 장씩 건너뜀") + "  <color=#BBBBBB>(" + shown + "장)</color>", ButtonBlue);
        }

        void DrawTuneRow(int i, string label, string value, float t)
        {
            var s = TuneSliderRect(i);
            float y = 3.4f - i * 1.3f;
            Ui.HudText(-10.4f, y, 3.6f, 0.7f, label);
            Ui.Fill(s, new Color(0f, 0f, 0f, 0.6f));
            Ui.Fill(new Rect(s.x, s.y, s.width * t, s.height), tuneDrag == i ? SelectColor : new Color(0.45f, 0.6f, 0.85f));
            float kw = s.height * 0.7f;
            Ui.Fill(new Rect(s.x + s.width * t - kw / 2f, s.y - s.height * 0.6f, kw, s.height * 2.2f), Color.white);
            Ui.HudText(0.4f, y, 2.4f, 0.7f, "<b>" + value + "</b>");
        }

        // ───────── 외형 정하기 (지금은 피부색) ─────────
        // 새 게임의 첫 주민과 태어난 아이는 이 창에서 외형을 정해야 시간이 다시 흐른다 (World.LookQueue).
        // 실험용 맵에서는 주민 카드의 '외형 수정'으로 아무 주민이나 다시 고칠 수 있다.

        const int LookCols = 6;
        static Rect LookPanelRect() { return Ui.HudRect(0f, 0.2f, 25f, 15.6f); }
        static Rect LookPreviewRect() { return Ui.HudRect(-7.2f, -0.3f, 8.4f, 12.4f); }
        // group 0 = 피부색, 1 = 눈 색
        static Rect LookSwatchRect(int group, int i) { return Ui.HudRect(0.9f + (i % LookCols) * 1.95f, (group == 0 ? 4.0f : -0.9f) - (i / LookCols) * 2.0f, 1.6f, 1.1f); }
        Rect LookConfirmRect() { return lookEditing ? Ui.HudRect(7.3f, -6.3f, 4.6f, 1.0f) : Ui.HudRect(5.2f, -6.3f, 8.8f, 1.0f); }
        static Rect LookCancelRect() { return Ui.HudRect(2.6f, -6.3f, 4.2f, 1.0f); }

        void OpenLook(Villager v, bool editing)
        {
            if (v == null) return;
            lookPerson = v; lookEditing = editing;
            lookR = v.SkinR; lookG = v.SkinG; lookB = v.SkinB;
            lookEyeR = v.EyeR; lookEyeG = v.EyeG; lookEyeB = v.EyeB;
        }

        void CloseLook(bool keep)
        {
            if (lookPerson == null) return;
            if (!keep)
            {
                lookPerson.SkinR = lookR; lookPerson.SkinG = lookG; lookPerson.SkinB = lookB;
                lookPerson.EyeR = lookEyeR; lookPerson.EyeG = lookEyeG; lookPerson.EyeB = lookEyeB;
            }
            world.ConfirmLook(lookPerson);
            lookPerson = null;
        }

        void HandleLook(Keyboard kb)
        {
            if (kb != null)
            {
                if (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame) { CloseLook(true); return; }
                if (lookEditing && kb.escapeKey.wasPressedThisFrame) { CloseLook(false); return; }
            }
            var mouse = Mouse.current;
            Vector2 gui, wp;
            if (mouse == null || !mouse.leftButton.wasPressedThisFrame || !Ui.MousePosition(out gui, out wp)) return;
            for (int i = 0; i < Looks.Skins.Length; i++)
                if (LookSwatchRect(0, i).Contains(gui)) { Looks.SetSkin(lookPerson, i); return; }
            for (int i = 0; i < Looks.Eyes.Length; i++)
                if (LookSwatchRect(1, i).Contains(gui)) { Looks.SetEye(lookPerson, i); return; }
            if (LookConfirmRect().Contains(gui)) { CloseLook(true); return; }
            if (lookEditing && LookCancelRect().Contains(gui)) CloseLook(false);
        }

        void DrawLook()
        {
            var v = lookPerson;
            Ui.Fill(new Rect(0, 0, Screen.width, Screen.height), new Color(0.02f, 0.02f, 0.05f, 0.72f));
            Ui.Fill(LookPanelRect(), PanelBack);
            string title = lookEditing ? "외형 수정" : v.Child ? "새로 태어난 아이" : "첫 주민의 모습";
            GUI.Label(Ui.HudRect(0f, 6.9f, 24f, 1.4f), "<b>" + title + "</b> — " + v.Name, Ui.Centered);

            // 왼쪽: 지금 모습 (대기 동작)
            var pv = LookPreviewRect();
            Ui.Fill(pv, new Color(0.13f, 0.14f, 0.19f, 1f));
            var body = BodyArt.Get(v.Child);
            if (body != null && body.Stand.texture != null)
            {
                var pad = new Rect(pv.x + pv.width * 0.06f, pv.y + pv.height * 0.04f, pv.width * 0.88f, pv.height * 0.92f);
                DrawBody(pad, body, 1, Mathf.FloorToInt(Time.unscaledTime / BodyArt.IdleFrameTime), v, 0f, 0f, BodyArt.FrameW, BodyArt.FrameH);
            }
            else GUI.Label(pv, "<color=#999999>베이스 바디 그림이 없습니다\n(Resources/Art/Units/unit_base_woman)</color>", Ui.Centered);

            // 오른쪽: 피부색
            Ui.HudText(5.8f, 5.3f, 11f, 0.8f, "<b>피부색</b>");
            DrawSwatches(0, Looks.Skins, Looks.SkinNames, Looks.SkinIndex(v));
            Ui.HudText(5.8f, 0.4f, 11f, 0.8f, "<b>눈 색</b>");
            DrawSwatches(1, Looks.Eyes, Looks.EyeNames, Looks.EyeIndex(v));
            Ui.HudText(5.8f, -4.9f, 12f, 0.7f, "<color=#999999>머리·옷은 그림이 준비되면 여기에 더해집니다</color>");
            Ui.Button(LookConfirmRect(), lookEditing ? "확정" : "이 모습으로 정하기 (Enter)", ButtonGold);
            if (lookEditing) Ui.Button(LookCancelRect(), "취소 (Esc)", ButtonGray);
        }

        void DrawSwatches(int group, int[][] colors, string[] names, int picked)
        {
            for (int i = 0; i < colors.Length; i++)
            {
                var r = LookSwatchRect(group, i);
                if (i == picked) Ui.Fill(new Rect(r.x - 4f, r.y - 4f, r.width + 8f, r.height + 8f), SelectColor);
                var c = colors[i];
                Ui.Fill(r, new Color(c[0] / 255f, c[1] / 255f, c[2] / 255f, 1f));
                GUI.Label(new Rect(r.x - 10f, r.y + r.height + 2f, r.width + 20f, r.height * 0.55f), i == picked ? "<b>" + names[i] + "</b>" : "<color=#BBBBBB>" + names[i] + "</color>", Ui.Small);
            }
        }

        /// <summary>
        /// 베이스 바디 한 프레임(set: 0 서 있는 한 장, 1 대기, 2 걷기)의 일부(프레임 왼쪽 위 기준 px, y는 위에서 아래로)를 칸에 맞춰 그린다.
        /// 비율은 그대로, 아래쪽 맞춤. 몸에는 피부색을 곱하고 그 위에 눈색·눈매·눈썹을 겹친다.
        /// </summary>
        void DrawBody(Rect area, BodySprites body, int set, int index, Villager v, float px, float py, float pw, float ph)
        {
            float k = Mathf.Min(area.width / pw, area.height / ph);
            float dw = pw * k, dh = ph * k;
            var dst = new Rect(area.x + (area.width - dw) / 2f, area.y + area.height - dh, dw, dh);
            var skin = BodyArt.Skin(v);
            DrawBodyLayer(dst, body.Pick(set, index), skin, px, py, pw, ph);
            if (body.Eyes != null) DrawBodyLayer(dst, body.Eyes.Pick(set, index), BodyArt.Eye(v), px, py, pw, ph);
            if (body.Lash != null) DrawBodyLayer(dst, body.Lash.Pick(set, index), skin, px, py, pw, ph);
            if (body.Brow != null) DrawBodyLayer(dst, body.Brow.Pick(set, index), Color.white, px, py, pw, ph);
        }

        static void DrawBodyLayer(Rect dst, Sprite frame, Color tint, float px, float py, float pw, float ph)
        {
            if (frame == null || frame.texture == null) return;
            var tex = frame.texture;
            var fr = frame.rect;
            var uv = new Rect((fr.x + px) / tex.width, (fr.y + fr.height - py - ph) / tex.height, pw / tex.width, ph / tex.height);
            var old = GUI.color;
            GUI.color = tint;
            GUI.DrawTextureWithTexCoords(dst, tex, uv);
            GUI.color = old;
        }

        // ───────── 새벽 문구 ─────────

        static Rect OmenRect(int i) { return Ui.HudRect(0f, 4.4f - i * 1.45f, 16f, 1.2f); }

        void HandleOmen()
        {
            var mouse = Mouse.current;
            Vector2 gui, wp;
            if (mouse == null || !mouse.leftButton.wasPressedThisFrame || !Ui.MousePosition(out gui, out wp)) return;
            var offer = world.OmenOffer;
            for (int i = 0; i < offer.Length; i++)
                if (OmenRect(i).Contains(gui)) { world.ChooseOmen(offer[i]); return; }
            if (OmenRect(offer.Length).Contains(gui)) world.ChooseOmen(-1);
        }

        /// <summary>새벽 6시: 시간이 멈추고 유적을 떠올리게 하는 문구 5개 중 하나를 고른다 (고르지 않아도 된다).</summary>
        void DrawOmen()
        {
            Ui.Fill(new Rect(0, 0, Screen.width, Screen.height), new Color(0.02f, 0.02f, 0.06f, 0.75f));
            GUI.Label(Ui.HudRect(0f, 7.6f, 30f, 1.6f), "<b>새벽</b> — " + world.Day + "일차", Ui.Title);
            Ui.HudText(0f, 6.0f, 30f, 0.9f, "꿈에서 본 문구 하나를 고르면, 오늘 들어가는 유적이 그쪽으로 기웁니다 (고른 유적 60%, 나머지 각각 10%).");
            var offer = world.OmenOffer;
            for (int i = 0; i < offer.Length; i++)
                Ui.Button(OmenRect(i), "「" + RuinCatalog.Kinds[offer[i]].Omen + "」", new Color(0.3f, 0.26f, 0.42f, 0.95f));
            Ui.Button(OmenRect(offer.Length), "<color=#BBBBBB>고르지 않음 (다섯 곳이 각각 20%)</color>", ButtonGray);
        }

        // ───────── 유적 입구 창, 유물 목록 ─────────

        void DrawEntrancePanel()
        {
            Ui.Fill(PanelRect(), PanelBack);
            Ui.Button(CloseButtonRect(), "닫기 (Esc)", ButtonGray);
            var t = panelTile;
            Ui.HudText(0f, 10.4f, 16f, 0.8f, "<b>유적 입구</b>   지하 " + (t.Row + 1) + "층");
            var x = world.Expedition;
            if (x != null && x.Entrance == t)
            {
                string names = "";
                foreach (var v in x.Workers) names += (names.Length > 0 ? ", " : "") + v.Def.Name;
                if (!x.Inside)
                {
                    Ui.HudText(0f, 9.3f, 18f, 0.8f, "탐험대가 입구로 가는 중: " + names);
                    Ui.HudText(0f, 8.4f, 18f, 0.8f, "모두 도착하면 유적 안으로 들어갑니다.");
                    Ui.Button(CancelDigRect(), "탐험 취소", ButtonRed);
                }
                else
                {
                    Ui.HudText(0f, 9.3f, 18f, 0.8f, "탐험대가 유적 안에 있습니다: " + names);
                    Ui.Button(StartDigRect(), "유적 보기", ButtonGold);
                }
                return;
            }
            string omen = world.OmenPick >= 0 ? "오늘 고른 문구 「" + RuinCatalog.Kinds[world.OmenPick].Omen + "」" : "오늘은 문구를 고르지 않았습니다";
            Ui.HudText(0f, 9.6f, 18f, 0.7f, omen + "     " + World.ExpeditionMin + "~" + World.ExpeditionMax + "명     들어간 동안은 밤 방어에 참여하지 못합니다");
            DrawSlots(World.ExpeditionMax);
            DrawStartButton("입장", world.CheckExpedition(t, draft));
        }

        void DrawRelicsPanel()
        {
            Ui.Fill(PanelRect(), PanelBack);
            Ui.Button(CloseButtonRect(), "닫기 (Esc)", ButtonGray);
            Ui.HudText(0f, 10.4f, 16f, 0.8f, "<b>창고의 유물</b>   " + world.Relics.Count + "개   <color=#AAAAAA>(효과는 아직 없음)</color>");
            if (world.Relics.Count == 0) { Ui.HudText(0f, 8.8f, 18f, 0.8f, "<color=#999999>아직 얻은 유물이 없습니다. 5일마다 지하에 유적 입구가 생깁니다.</color>"); return; }
            int shown = Mathf.Min(4, world.Relics.Count);
            for (int i = 0; i < shown; i++)
            {
                var r = world.Relics[world.Relics.Count - 1 - i];      // 최근 것부터
                Ui.HudText(0f, 9.5f - i * 0.75f, 18f, 0.7f, "<color=#ECD193>" + r.Name + "</color>  —  " + RuinCatalog.Kinds[r.Kind].Name + ", " + r.Day + "일차");
            }
            if (world.Relics.Count > shown) Ui.HudText(-6f, 6.65f, 6f, 0.7f, "<color=#999999>외 " + (world.Relics.Count - shown) + "개</color>");
        }

        // ───────── 시설 (지형 수정 모드) ─────────

        static Rect TerrainToolRect(int i) { return Ui.HudRect(-17.5f + i * 3.5f, -8.55f, 3.4f, 0.85f); }

        /// <summary>아래쪽의 지형 수정 도구: 땅 파기, 시설 네 가지, 끝내기.</summary>
        void DrawTerrainBar()
        {
            Ui.Fill(Ui.HudRect(0f, -8.1f, 39.4f, 2.1f), new Color(0.04f, 0.05f, 0.08f, 0.88f));
            int n = Facilities.All.Length;
            for (int i = 0; i <= n + 1; i++)
            {
                var r = TerrainToolRect(i);
                if (i == n + 1) { Ui.Button(r, "끝내기 (Esc)", ButtonRed); continue; }
                bool on = Flow.TerrainTool == i - 1;
                string label = i == 0 ? "땅 파기" : Facilities.All[i - 1].Name;
                Ui.Button(r, (on ? "▶ " : "") + label, on ? ButtonGold : ButtonGray);
            }
            string hint;
            if (Flow.TerrainTool < 0) hint = "<b>지형 수정</b> — 노랗게 깜박이는 땅을 클릭해 주민에게 파기를 맡기세요. 숨어 있던 괴물은 판 칸에 남습니다 (길드에서 토벌)";
            else
            {
                var info = Facilities.All[Flow.TerrainTool];
                string use = info.Type == FacilityType.Lodging ? "침대 " + info.Slots + "개: 주민 수의 상한, 밤에 아이가 쉬는 곳"
                           : info.Type == FacilityType.Guild ? "괴물이 남은 땅에 토벌대를 보냅니다 (하나만, 지상)"
                           : info.Type == FacilityType.RelicVault ? "유물을 모아 둡니다 (하나만, 지상)"
                           : "아이 " + info.Slots + "명이 " + info.Work + "하며 " + StatsOf(info.Activity) + "이(가) 자랍니다";
                hint = "<b>" + info.Name + "</b> (" + Facilities.CostText(info) + ") — " + use + ". 지상이나 판 땅 한 칸을 클릭해 짓습니다 (오른쪽 클릭: 땅 파기로)";
            }
            Ui.HudText(0f, -7.55f, 38f, 0.8f, hint);
        }

        /// <summary>그 활동으로 오르는 능력치 이름들.</summary>
        static string StatsOf(Activity a)
        {
            string t = "";
            for (int s = 0; s < People.StatCount; s++)
                if (People.Rate(a, (Stat)s) > 0f) t += (t.Length > 0 ? "·" : "") + People.StatNames[s];
            return t;
        }

        void TryPlace(Vector2 wp)
        {
            var type = (FacilityType)Flow.TerrainTool;
            int level; float cx; Tile tile;
            string why = world.CheckPlace(type, wp.x, wp.y, out level, out cx, out tile);
            if (why != null) { notice = why; noticeTime = 2f; return; }
            world.PlaceFacility(type, wp.x, wp.y);
        }

        /// <summary>시설을 고른 동안 마우스 자리에 미리보기를 띄운다. 지을 수 없는 자리는 빨갛다.</summary>
        void UpdateGhost()
        {
            Vector2 gui, wp;
            ghost.enabled = Flow.TerrainMode && Flow.TerrainTool >= 0 && !Flow.RuinView && panelKind == PanelKind.None && Ui.MousePosition(out gui, out wp);
            if (!ghost.enabled) return;
            Ui.MousePosition(out gui, out wp);
            var info = Facilities.All[Flow.TerrainTool];
            int level; float cx; Tile tile;
            bool ok = world.CheckPlace(info.Type, wp.x, wp.y, out level, out cx, out tile) == null;
            ghost.color = ok ? new Color(0.4f, 1f, 0.5f, 0.35f) : new Color(1f, 0.3f, 0.25f, 0.35f);
            float w = level < 0 ? info.Width : World.TileWidth - 0.6f, h = level < 0 ? info.Height : World.RoomHeight - 0.4f;
            ghost.transform.localPosition = new Vector3(cx, World.LevelY(level) + h / 2f, 0f);
            ghost.transform.localScale = new Vector3(w, h, 1f);
        }

        /// <summary>
        /// 시설 그리기: 그림(ArtLibrary)이 있으면 그림, 없으면 색 박스. 지하 시설은 굴 높이에 맞게 줄인다.
        /// 허문 시설은 지운다.
        /// </summary>
        void SyncFacilities()
        {
            foreach (var f in world.Buildings)
            {
                if (facilityViews.ContainsKey(f)) continue;
                var fv = new FacilityView();
                var info = f.Info;
                float floor = World.LevelY(f.Level);
                fv.Root = Gfx.Group(info.Name, transform, new Vector2(f.X, floor));
                var art = ArtLibrary.Get(info.ArtId);
                float maxW = f.Level < 0 ? 999f : World.TileWidth - 0.6f, maxH = f.Level < 0 ? 999f : World.RoomHeight - 0.4f;
                if (art != null)
                {
                    var size = ArtLibrary.Size(art);
                    float k = Mathf.Min(1f, Mathf.Min(maxW / size.x, maxH / size.y));
                    fv.Body = Gfx.SpriteBox("Body", fv.Root, art, Vector2.zero, -6);
                    fv.Body.transform.localScale = new Vector3(k, k, 1f);
                    fv.H = size.y * k;
                }
                else
                {
                    float w = Mathf.Min(info.Width, maxW), h = Mathf.Min(info.Height, maxH);
                    fv.Body = Gfx.Box("Body", fv.Root, new Vector2(0f, h / 2f), new Vector2(w, h), new Color(info.R, info.G, info.B), -6);
                    fv.H = h;
                }
                facilityViews[f] = fv;
            }
            scratchFacilities.Clear();
            foreach (var kv in facilityViews) if (!world.Buildings.Contains(kv.Key)) scratchFacilities.Add(kv.Key);
            foreach (var f in scratchFacilities)
            {
                Destroy(facilityViews[f].Root.gameObject);
                facilityViews.Remove(f);
            }
        }

        /// <summary>시설 창: 숙소는 묵는 인원, 그 밖의 시설은 일하는 아이와 보낼 수 있는 아이. 허물기.</summary>
        void DrawFacilityPanel()
        {
            Ui.Fill(PanelRect(), PanelBack);
            Ui.Button(CloseButtonRect(), "닫기 (Esc)", ButtonGray);
            Ui.Button(CancelDigRect(), "허물기", ButtonRed);
            var f = panelFacility;
            var info = f.Info;
            string where = f.Level < 0 ? "지상" : "지하 " + (f.Level + 1) + "층";
            Ui.HudText(0f, 10.4f, 16f, 0.8f, "<b>" + info.Name + "</b>   " + where + "     <color=#999999>허물면 자원 절반을 돌려받습니다</color>");
            if (f.Type == FacilityType.Lodging)
            {
                string names = "";
                foreach (var v in world.Villagers) if (v.Home == f) names += (names.Length > 0 ? ", " : "") + v.Name;
                Ui.HudText(0f, 9.3f, 18f, 0.8f, "묵는 사람 " + world.Residents(f) + "/" + info.Slots + (names.Length > 0 ? ": " + names : ""));
                Ui.HudText(0f, 8.4f, 18f, 0.8f, "밤이 되면 아이들이 숙소로 들어가 쉽니다 (지금은 아이만 들어갑니다).");
                Ui.HudText(0f, 7.6f, 18f, 0.8f, "<color=#999999>침대가 남아 있으면 이틀마다 새 주민이 찾아옵니다 (주민 " + world.Villagers.Count + " / 침대 " + world.Beds + ")</color>");
                return;
            }
            if (f.Type == FacilityType.RelicVault)
            {
                Ui.HudText(0f, 9.3f, 18f, 0.8f, "모아 둔 유물 " + world.Relics.Count + "개 (위쪽 '유물' 버튼에서 목록을 봅니다)");
                Ui.HudText(0f, 8.4f, 18f, 0.8f, "<color=#999999>유물의 쓰임새는 아직 정하지 않았습니다.</color>");
                return;
            }
            Ui.HudText(0f, 9.6f, 18f, 0.7f, "아이가 " + info.Work + "하면 " + StatsOf(info.Activity) + "이(가) 자랍니다 (아이는 2배, 밤에는 쉼)");
            var students = f.Job != null ? f.Job.Workers : null;
            for (int i = 0; i < info.Slots; i++)
            {
                var r = RowRect(i, info.Slots, 8.75f);
                if (students != null && i < students.Count) Ui.Button(r, students[i].Name + " ×", ButtonBlue);
                else Ui.Button(r, "<color=#888888>빈 자리</color>", ButtonDark);
            }
            if (candidates.Count == 0) Ui.HudText(0f, 7.7f, 18f, 0.8f, "<color=#999999>지금 보낼 수 있는 아이가 없습니다</color>");
            for (int i = 0; i < candidates.Count; i++)
                Ui.Button(RowRect(i, candidates.Count, 7.7f), candidates[i].Name + " <color=#BBBBBB>아이 " + candidates[i].AgeDays + "일</color>", ButtonGray);
        }

        /// <summary>토벌 창: 남은 괴물, 토벌대 슬롯, 진행 상황.</summary>
        void DrawHuntPanel()
        {
            Ui.Fill(PanelRect(), PanelBack);
            Ui.Button(CloseButtonRect(), "닫기 (Esc)", ButtonGray);
            var t = panelTile;
            string monsters = "";
            foreach (var r in world.LairOf(t)) monsters += (monsters.Length > 0 ? ", " : "") + r.Def.Name + " " + Mathf.CeilToInt(r.Hp);
            Ui.HudText(0f, 10.4f, 16f, 0.8f, "<b>토벌 의뢰</b>   지하 " + (t.Row + 1) + "층     <color=#FF9988>" + (monsters.Length > 0 ? monsters : "괴물 없음") + "</color>");
            var h = t.Hunt;
            if (h != null)
            {
                string names = "";
                foreach (var v in h.Workers) names += (names.Length > 0 ? ", " : "") + v.Name + (v.Downed ? "(쓰러짐)" : "");
                Ui.HudText(0f, 9.3f, 18f, 0.8f, "토벌대: " + names);
                if (h.Fight != null)
                {
                    Ui.HudText(0f, 8.4f, 18f, 0.8f, "<color=#FFCC66>괴물과 싸우는 중입니다.</color>");
                    Ui.Button(FightButtonRect(), "전투 현황 보기", ButtonGold);
                }
                else
                {
                    Ui.HudText(0f, 8.4f, 18f, 0.8f, "토벌대가 그 칸 옆에 도착하면 싸움이 시작됩니다.");
                    Ui.Button(CancelDigRect(), "토벌 취소", ButtonRed);
                }
                return;
            }
            Ui.HudText(0f, 9.6f, 18f, 0.7f, "1~" + World.HuntMax + "명     이기면 그 칸을 쓸 수 있고, 지면 괴물은 그대로 남습니다");
            DrawSlots(World.HuntMax);
            DrawStartButton("토벌 시작", world.CheckHunt(t, draft));
        }

        // ───────── 주민 정보: 작은 카드 → 자세한 시트, 주민 목록 ─────────
        // 다른 경영 게임처럼 단계를 나눈다. 주민을 클릭하면 왼쪽 아래에 작은 카드(누구인지, 체력, 하는 일)만 뜨고,
        // 카드의 '자세히'를 눌러야 능력치·직업·아이템이 있는 시트가 화면 왼쪽에 열린다. 맵은 계속 보인다.

        bool CardVisible { get { return cardPerson != null && panelKind != PanelKind.People && !Flow.RuinView && !scroll.IsOpen; } }

        void OpenCard(Villager v)
        {
            if (panelKind == PanelKind.People) { panelPerson = v; return; }
            if (panelKind == PanelKind.Roster) ClosePanel();
            cardPerson = v;
        }

        void OpenSheet(Villager v)
        {
            ClosePanel();
            panelKind = PanelKind.People;
            panelPerson = v;
            cardPerson = v;
        }

        static string RoleText(Villager p)
        {
            if (p.Child) return "<color=#FFC8E0>아이</color> · 성인까지 " + (People.ChildDays - p.AgeDays) + "일";
            if (p.ClassId == null) return "<color=#999999>무직</color>";
            return p.Class.Name + " Lv" + p.ClassLevelOf(p.ClassId);
        }

        static string StateText(Villager v)
        {
            if (v.Downed) return "<color=#999999>쓰러짐</color>";
            if (v.Encounter != null) return "<color=#FFCC66>전투 중</color>";
            if (v.Sheltered) return "<color=#AAB8FF>숙소에서 쉬는 중</color>";
            if (v.GoingHome) return "<color=#AAB8FF>숙소로 가는 중</color>";
            if (v.InRuin) return "<color=#ECD193>유적 탐험 중</color>";
            if (v.Job != null) return "<color=#D9B26A>" + v.Job.Label + " 중</color>";
            if (v.HasOrder) return "<color=#FFD855>대기</color>";
            return "<color=#BBBBBB>쉬는 중</color>";
        }

        void DrawHpBar(float cx, float cy, float w, Villager v)
        {
            float frac = Mathf.Clamp01(v.Hp / v.Def.MaxHp);
            Ui.Fill(Ui.HudRect(cx, cy, w, 0.28f), new Color(0f, 0f, 0f, 0.6f));
            if (frac > 0f) Ui.Fill(Ui.HudRect(cx - w / 2f + w * frac / 2f, cy, w * frac, 0.28f), new Color(0.35f, 0.85f, 0.4f));
        }

        // ── 작은 카드 (왼쪽 아래)

        static Rect CardRect() { return Ui.HudRect(-15.2f, -4.7f, 9.0f, 3.8f); }
        static Rect CardPortraitRect() { return Ui.HudRect(-18.0f, -4.7f, 3.0f, 3.3f); }
        // 실험용 맵에서는 '자세히' 옆에 '외형 수정' 버튼이 붙는다
        Rect CardDetailRect() { return world.Sandbox ? Ui.HudRect(-14.25f, -6.05f, 2.1f, 0.7f) : Ui.HudRect(-13.1f, -6.05f, 4.4f, 0.7f); }
        static Rect CardLookRect() { return Ui.HudRect(-11.95f, -6.05f, 2.1f, 0.7f); }
        static Rect CardCloseRect() { return Ui.HudRect(-11.15f, -3.15f, 0.7f, 0.6f); }

        void ClickCard(Vector2 gui)
        {
            if (CardCloseRect().Contains(gui)) { cardPerson = null; return; }
            if (world.Sandbox && CardLookRect().Contains(gui)) { OpenLook(cardPerson, true); return; }
            if (CardDetailRect().Contains(gui) || CardPortraitRect().Contains(gui)) OpenSheet(cardPerson);
        }

        void DrawCard()
        {
            if (!CardVisible) return;
            var v = cardPerson;
            Ui.Fill(CardRect(), PanelBack);
            DrawPortrait(CardPortraitRect(), v);
            const float cx = -13.1f, w = 4.6f;
            Ui.HudText(cx, -3.25f, w, 0.7f, "<b>" + v.Name + "</b>");
            Ui.HudText(cx, -3.9f, w, 0.6f, RoleText(v));
            DrawHpBar(cx, -4.5f, w - 0.4f, v);
            Ui.HudText(cx, -5.1f, w, 0.6f, StateText(v));
            Ui.Button(CardDetailRect(), "자세히", ButtonGray);
            if (world.Sandbox) Ui.Button(CardLookRect(), "외형 수정", ButtonBlue);
            Ui.Button(CardCloseRect(), "×", ButtonDark);
        }

        // ── 주민 목록 ('주민' 버튼)

        Rect RosterRect() { return Ui.HudRect(-10.0f, 2.2f, 19.6f, 9.0f); }
        Rect RosterRowRect(int i) { return Ui.HudRect(-10.0f, 5.2f - i * 0.78f, 19f, 0.72f); }
        const int RosterRows = 9;

        void ClickRoster(Vector2 gui)
        {
            for (int i = 0; i < world.Villagers.Count && i < RosterRows; i++)
                if (RosterRowRect(i).Contains(gui))
                {
                    var v = world.Villagers[i];
                    ClosePanel();
                    cardPerson = v;
                    if (!v.Hidden) { camX = v.X; camY = v.Y + 1.5f; }   // 그 주민에게 카메라를 옮긴다
                    return;
                }
        }

        void DrawRoster()
        {
            Ui.Fill(RosterRect(), PanelBack);
            Ui.HudText(-10.0f, 6.2f, 19f, 0.8f, "<b>주민</b> " + world.Villagers.Count + "명 / 침대 " + world.Beds + "     <color=#999999>누르면 그 주민에게 갑니다</color>");
            for (int i = 0; i < world.Villagers.Count && i < RosterRows; i++)
            {
                var p = world.Villagers[i];
                var r = RosterRowRect(i);
                Ui.Fill(r, i % 2 == 0 ? new Color(1f, 1f, 1f, 0.05f) : new Color(0f, 0f, 0f, 0f));
                Ui.HudText(-16.6f, 5.2f - i * 0.78f, 5.4f, 0.7f, "<b>" + p.Name + "</b>");
                Ui.HudText(-11.4f, 5.2f - i * 0.78f, 5.4f, 0.7f, RoleText(p));
                Ui.HudText(-4.6f, 5.2f - i * 0.78f, 7.6f, 0.7f, StateText(p));
            }
            if (world.Villagers.Count > RosterRows) Ui.HudText(-10.0f, -1.9f, 19f, 0.6f, "<color=#999999>외 " + (world.Villagers.Count - RosterRows) + "명</color>");
        }

        // ── 자세한 시트 (화면 왼쪽)

        Rect PeopleRect() { return Ui.HudRect(-10.4f, 1.0f, 18.8f, 11.6f); }
        static Rect SheetPortraitRect() { return Ui.HudRect(-17.9f, 5.05f, 3.2f, 3.4f); }
        static Rect SheetCloseRect() { return Ui.HudRect(-2.3f, 6.25f, 2.6f, 0.65f); }
        static Rect ItemRect(int i) { return Ui.HudRect(-10.4f + (i - 2) * 3.65f, -3.0f, 3.5f, 0.7f); }
        static Rect TakeItemRect() { return Ui.HudRect(-10.4f, -3.9f, 7f, 0.7f); }
        const float StatBarLeft = -15.0f, StatBarWidth = 7f, StatBarMax = 400f;    // 막대가 꽉 차는 능력치

        void ClickPeople(Vector2 gui)
        {
            if (SheetCloseRect().Contains(gui)) { cardPerson = panelPerson; ClosePanel(); return; }
            var v = panelPerson;
            if (v == null || v.Child) return;
            for (int i = 0; i < People.Classes.Length; i++)
                if (ItemRect(i).Contains(gui))
                {
                    string why = world.CheckGiveItem(v, i);
                    if (why != null) { notice = why; noticeTime = 2f; }
                    else world.GiveItem(v, i);
                    return;
                }
            if (v.ClassId != null && TakeItemRect().Contains(gui)) world.TakeItem(v);
        }

        void DrawPeoplePanel()
        {
            var v = panelPerson;
            if (v == null) return;
            var d = v.Def;
            Ui.Fill(PeopleRect(), PanelBack);
            Ui.Button(SheetCloseRect(), "접기 (Esc)", ButtonGray);

            // 머리: 초상화, 이름, 직업, 상태, 체력
            DrawPortrait(SheetPortraitRect(), v);
            const float hx = -11.6f, hw = 9f;
            Ui.HudText(hx, 6.25f, hw, 0.8f, "<b>" + v.Name + "</b>");
            string sub = RoleText(v);
            if (!v.Child && v.ClassId != null)
            {
                int lv = v.ClassLevelOf(v.ClassId);
                sub += lv < People.MaxClassLevel
                    ? " <color=#999999>(경험 " + Mathf.FloorToInt(v.ExpOf(v.ClassId)) + "/" + Mathf.CeilToInt(People.ExpForLevel(lv + 1)) + ")</color>"
                    : " <color=#999999>(최대)</color>";
            }
            Ui.HudText(hx, 5.55f, hw, 0.6f, sub);
            Ui.HudText(hx, 4.9f, hw, 0.6f, StateText(v) + "   체력 " + Mathf.CeilToInt(v.Hp) + "/" + Mathf.RoundToInt(d.MaxHp));
            DrawHpBar(hx, 4.35f, hw - 1f, v);

            // 능력치 막대와 그 능력치가 만드는 전투 수치
            for (int s = 0; s < People.StatCount; s++)
            {
                float y = 2.75f - s * 0.66f;
                int value = v.StatValue((Stat)s);
                Ui.HudText(-17.4f, y, 4.2f, 0.6f, People.StatNames[s] + " <b>" + value + "</b>");
                Ui.Fill(Ui.HudRect(StatBarLeft + StatBarWidth / 2f, y, StatBarWidth, 0.26f), new Color(0f, 0f, 0f, 0.6f));
                float frac = Mathf.Clamp01(value / StatBarMax);
                if (frac > 0f) Ui.Fill(Ui.HudRect(StatBarLeft + StatBarWidth * frac / 2f, y, StatBarWidth * frac, 0.26f), StatColors[s]);
                Ui.HudText(-4.4f, y, 6.4f, 0.6f, "<color=#CCCCCC>" + StatEffect(v, (Stat)s) + "</color>");
            }

            string exps = "";
            for (int i = 0; i < People.Classes.Length; i++)
            {
                var c = People.Classes[i];
                if (v.ExpOf(c.Id) <= 0f) continue;
                exps += (exps.Length > 0 ? "  " : "") + c.Name + " Lv" + v.ClassLevelOf(c.Id);
            }
            Ui.HudText(-10.4f, -1.4f, 18f, 0.6f, "<color=#BBBBBB>" + (d.Magic ? "마법 속성" : "물리 속성")
                + (d.SkillPower > 1.001f ? " · 직업 스킬 ×" + d.SkillPower.ToString("0.00") : "")
                + " · 직업 경험: " + (exps.Length > 0 ? exps : "없음") + "</color>");

            if (v.Child)
            {
                Ui.HudText(-10.4f, -2.4f, 18f, 0.6f, "아이는 작업·전투에 나가지 않고 밤에는 숙소에 들어갑니다.");
                Ui.HudText(-10.4f, -3.05f, 18f, 0.6f, "시설에서 일하면 능력치가 2배로 자랍니다 (시설을 클릭해 보내기).");
                Ui.HudText(-10.4f, -3.9f, 18f, 0.55f, "<color=#999999>훈련장 힘 · 학교 지능 · 교회 정신력 · 식당 체력 · 놀이터 민첩 · 대장간 강인함</color>");
            }
            else
            {
                Ui.HudText(-10.4f, -2.3f, 18f, 0.6f, "직업 아이템 <color=#999999>(들고 있던 것은 창고로)</color>");
                for (int i = 0; i < People.Classes.Length; i++)
                {
                    var c = People.Classes[i];
                    bool mine = v.ClassId == c.Id;
                    Ui.Button(ItemRect(i), mine ? "▶ " + c.Name : c.Item + " <color=#BBBBBB>" + world.Items[i] + "</color>",
                        mine ? ButtonBlue : world.CheckGiveItem(v, i) == null ? ButtonGold : ButtonDark);
                }
                if (v.ClassId != null) Ui.Button(TakeItemRect(), v.Class.Item + " 거두기 (무직으로)", ButtonRed);
                else Ui.HudText(-10.4f, -3.9f, 18f, 0.6f, "<color=#999999>아이템을 주면 직업이 정해집니다</color>");
            }
            DrawTileList(v);
        }

        // ── 시트 오른쪽: 이 주민이 전투에서 받는 타일과 범위 그림

        static Rect TileListRect() { return Ui.HudRect(9.0f, 1.0f, 19.2f, 11.6f); }

        void DrawTileList(Villager v)
        {
            Ui.Fill(TileListRect(), PanelBack);
            Ui.HudText(9.0f, 6.25f, 18.6f, 0.8f, "<b>타일</b>  <color=#999999>장 수 · 대기(초) · <color=#8FB8FF>마나</color> · 효과 · 범위 (파랑 = 자신, 빨강 = 맞는 칸)</color>");
            var kinds = new List<TileDef>();
            var counts = new List<int>();
            kinds.Add(TileCatalog.Move); counts.Add(v.Def.Speed);              // 이동 타일은 덱이 아니라 속도만큼 매 턴 받는다
            foreach (var t in TileCatalog.BuildDeck(v.Def, true))
            {
                int k = kinds.IndexOf(t);
                if (k < 0) { kinds.Add(t); counts.Add(1); } else counts[k]++;
            }
            for (int i = 0; i < kinds.Count && i < 9; i++)
            {
                var t = kinds[i];
                float y = 5.2f - i * 1.12f;
                var name = Ui.HudRect(1.7f, y, 3.8f, 0.95f);
                Ui.Fill(name, new Color(t.R, t.G, t.B, 1f));
                GUI.Label(name, "<color=#20140C><b>" + t.Name + "</b></color>", Ui.Small);
                Ui.HudText(4.5f, y, 1.6f, 0.7f, "<color=#BBBBBB>×" + counts[i] + (t == TileCatalog.Move ? "/턴" : "") + "</color>");
                Ui.HudText(6.6f, y, 2.6f, 0.7f, t.Cost + "초" + (t.Mana > 0 ? "  <color=#8FB8FF>" + t.Mana + "</color>" : ""));
                Ui.HudText(10.3f, y, 4.6f, 0.7f, "<color=#CCCCCC>" + TileEffect(v.Def, t) + "</color>");
                DrawPattern(Ui.HudRect(15.6f, y, 5.8f, 1.0f), v.Def, t);
            }
        }

        static string TileEffect(UnitDef d, TileDef t)
        {
            switch (t.Kind)
            {
                case TileKind.Move: return "1칸 이동 · 점프 2칸";
                case TileKind.Guard: return "피해 -" + Mathf.RoundToInt(t.GuardCut * 100f) + "%  " + t.GuardTime.ToString("0.#") + "초";
                case TileKind.Heal:
                    return (t.Power > 0f ? "체력 +" + Mathf.RoundToInt(t.Power * 100f) + "%" : "")
                         + (t.ManaRestore > 0f ? (t.Power > 0f ? " " : "") + "마나 +" + Mathf.RoundToInt(t.ManaRestore * 100f) + "%" : "");
            }
            string s = "위력 ×" + t.Power.ToString("0.##") + (t.Hits > 1 ? " ×" + t.Hits + "타" : "");
            if (BattleSim.IsRanged(d, t)) s += "  사거리 " + BattleSim.RangeOf(d, t);
            return s;
        }

        /// <summary>
        /// 공격 타일의 범위 그림 (옆에서 본 격자, 세로는 필드 높이). 오른쪽이 앞이다.
        /// 근접: 파랑이 자신(가로 1 × 세로 2), 빨강이 맞는 칸. 원거리: 왼쪽에 자신, 한 칸 띄우고 겨냥한 칸 둘레의 맞는 칸.
        /// </summary>
        void DrawPattern(Rect area, UnitDef d, TileDef t)
        {
            if (t.Kind != TileKind.Melee && t.Kind != TileKind.Ranged) return;
            bool ranged = BattleSim.IsRanged(d, t);
            int c0 = ranged ? -t.Splash : -t.Back;                 // 그릴 칸의 가로 범위 (근접은 자신이 0, 원거리는 겨냥한 칸이 0)
            int c1 = ranged ? t.Splash + t.Pierce : Mathf.Max(1, t.Reach);
            int rows = BattleConfig.FieldHeight;
            int lead = ranged ? 2 : 0;                             // 원거리: 맨 왼쪽에 자신, 그다음 한 칸은 '멀리 떨어져 있다'는 빈칸
            float cs = Mathf.Floor(Mathf.Min(area.height / rows, area.width / (c1 - c0 + 1 + lead)));
            if (cs < 3f) return;
            var blank = new Color(0f, 0f, 0f, 0.4f);
            var self = new Color(0.45f, 0.65f, 0.95f, 1f);
            var hit = new Color(0.9f, 0.25f, 0.2f, 1f);
            for (int r = 0; r < rows; r++)
            {
                float py = area.yMax - (r + 1) * cs;
                if (ranged)
                {
                    Ui.Fill(new Rect(area.x, py, cs - 1f, cs - 1f), r <= 1 ? self : blank);
                    if (r == 0) GUI.Label(new Rect(area.x + cs, py - cs, cs, cs * 2f), "<color=#999999>…</color>", Ui.Small);
                }
                for (int c = c0; c <= c1; c++)
                {
                    bool mine = !ranged && c == 0;
                    bool struck = !mine && r >= t.RowLo && r <= t.RowHi;
                    Ui.Fill(new Rect(area.x + (c - c0 + lead) * cs, py, cs - 1f, cs - 1f), mine && r <= 1 ? self : struck ? hit : blank);
                }
            }
        }

        static readonly Color[] StatColors =
        {
            Hex(0xe3a3ab), Hex(0xb6a3d6), Hex(0xa8c99a), Hex(0xecd193), Hex(0xc9a165), Hex(0x8aa6d6),
        };

        static string StatEffect(Villager v, Stat s)
        {
            var d = v.Def;
            switch (s)
            {
                case Stat.Strength: return "공격력 " + Mathf.RoundToInt(d.Attack);
                case Stat.Intellect: return "마법 공격 " + Mathf.RoundToInt(d.MagicAttack);
                case Stat.Vitality: return "최대 체력 " + Mathf.RoundToInt(d.MaxHp);
                case Stat.Agility:
                    int next = (d.Speed + 1) * (int)People.AgilityPerSpeed - v.StatValue(Stat.Agility);
                    return "이동 타일 " + d.Speed + "장 (+1까지 " + next + ")";
                case Stat.Toughness: return "방어 " + Mathf.RoundToInt(d.Defense);
                default: return "마법 방어 " + Mathf.RoundToInt(d.MagicDefense);
            }
        }

        /// <summary>
        /// 초상화. 지금은 맵 도트 그림이 있으면 그 그림을 크게, 없으면 주민 색으로 임시 얼굴을 그린다.
        /// 나중에 파츠 조합식 초상화로 바뀐다.
        /// </summary>
        void DrawPortrait(Rect r, Villager v)
        {
            Ui.Fill(r, new Color(0.04f, 0.04f, 0.06f, 1f));
            var inner = new Rect(r.x + 4f, r.y + 4f, r.width - 8f, r.height - 8f);
            Ui.Fill(inner, new Color(v.R * 0.35f + 0.1f, v.G * 0.35f + 0.1f, v.B * 0.35f + 0.12f, 1f));
            // 베이스 바디가 있으면 그 머리와 어깨를 피부색을 입혀 보여 준다 (머리·눈·옷 그림이 생기면 그 위에 겹친다)
            var body = BodyArt.Get(v.Child);
            if (body != null && body.Stand.texture != null)
            {
                DrawBody(inner, body, 0, 0, v, 14f, 0f, 44f, 54f);
                return;
            }
            // 초상화 그림이 있으면 그 그림을 칸에 맞춰 (가로세로 비율 그대로, 아래쪽 맞춤)
            var portrait = v.Child ? null : ArtLibrary.Get(v.PortraitId);
            if (portrait != null && portrait.texture != null)
            {
                var pr = portrait.textureRect;
                float ptw = portrait.texture.width, pth = portrait.texture.height;
                var puv = new Rect(pr.x / ptw, pr.y / pth, pr.width / ptw, pr.height / pth);
                float pk = Mathf.Min(inner.width / pr.width, inner.height / pr.height);
                float pw = pr.width * pk, ph = pr.height * pk;
                GUI.DrawTextureWithTexCoords(new Rect(inner.x + (inner.width - pw) / 2f, inner.y + inner.height - ph, pw, ph), portrait.texture, puv);
                return;
            }
            var art = ArtLibrary.Get(v.Def.SpriteId);
            if (art != null && art.texture != null)
            {
                // 그림의 위쪽 2/3(머리와 상반신)을 칸에 맞춰 크게 보여 준다
                var tr = art.textureRect;
                float tw = art.texture.width, th = art.texture.height;
                float cropH = tr.height * 0.66f;
                var uv = new Rect(tr.x / tw, (tr.y + tr.height - cropH) / th, tr.width / tw, cropH / th);
                float k = Mathf.Min(inner.width / tr.width, inner.height / cropH);
                float dw = tr.width * k, dh = cropH * k;
                GUI.DrawTextureWithTexCoords(new Rect(inner.x + (inner.width - dw) / 2f, inner.y + inner.height - dh, dw, dh), art.texture, uv);
                return;
            }
            // 임시 얼굴: 16칸 격자에 머리카락(주민 색)·얼굴·눈·옷을 네모로 찍는다. 아이는 머리가 크고 몸이 작다
            float u = inner.width / 16f;
            float top = inner.y + (v.Child ? 2.5f : 1.5f) * u;
            float headW = v.Child ? 9f : 8f, headH = v.Child ? 8f : 8.5f;
            float hx = inner.x + (16f - headW) / 2f * u;
            var hair = new Color(v.R, v.G, v.B);
            var skin = new Color(0.98f, 0.86f, 0.74f);
            var cloth = v.Child ? new Color(0.75f, 0.72f, 0.66f) : new Color(0.42f, 0.4f, 0.46f);
            Ui.Fill(new Rect(hx - u, top - u, (headW + 2f) * u, (headH * 0.75f) * u), hair);                 // 뒷머리
            Ui.Fill(new Rect(hx, top + u, headW * u, headH * u), skin);                                       // 얼굴
            Ui.Fill(new Rect(hx, top, headW * u, 2.2f * u), hair);                                            // 앞머리
            float eyeY = top + headH * 0.55f * u;
            Ui.Fill(new Rect(hx + headW * 0.22f * u, eyeY, 1.2f * u, 1.6f * u), new Color(0.2f, 0.18f, 0.25f)); // 눈
            Ui.Fill(new Rect(hx + headW * 0.62f * u, eyeY, 1.2f * u, 1.6f * u), new Color(0.2f, 0.18f, 0.25f));
            float bodyTop = top + (headH + 1f) * u;
            Ui.Fill(new Rect(inner.x + 3f * u, bodyTop, 10f * u, inner.yMax - bodyTop), cloth);              // 옷
            GUI.color = new Color(1f, 1f, 1f, 0.5f);
            GUI.Label(new Rect(inner.x, inner.yMax - 0.9f * u * 1.6f, inner.width, u * 1.4f), "초상화 자리", Ui.Small);
            GUI.color = Color.white;
        }

        // ───────── 게임 중 메뉴: 저장, 설정, 시작 화면으로 ─────────

        static Rect MenuRect() { return Ui.HudRect(0f, 2.0f, 13f, 8.6f); }
        static Rect MenuButton(int i) { return Ui.HudRect(0f, 4.4f - i * 1.25f, 9f, 0.95f); }

        void ClickMenu(Vector2 gui)
        {
            if (MenuButton(0).Contains(gui)) { ClosePanel(); return; }
            if (MenuButton(1).Contains(gui))
            {
                string why = Flow.SaveNow();
                notice = why ?? world.Day + "일차를 저장했습니다";
                noticeTime = 2.5f;
                return;
            }
            if (MenuButton(2).Contains(gui)) { settings.Open = true; return; }
            if (MenuButton(3).Contains(gui)) Flow.ShowTitle();
        }

        void DrawMenu()
        {
            Ui.Fill(MenuRect(), PanelBack);
            Ui.HudText(0f, 5.65f, 12f, 0.9f, "<b>메뉴</b>");
            Ui.Button(MenuButton(0), "계속하기", ButtonGold);
            string why = world.CheckSave();
            Ui.Button(MenuButton(1), why == null ? "저장하기" : "<color=#888888>저장하기</color>", why == null ? ButtonGray : ButtonDark);
            Ui.Button(MenuButton(2), "설정", ButtonGray);
            Ui.Button(MenuButton(3), "시작 화면으로", ButtonRed);
            Ui.HudText(0f, -0.65f, 12f, 0.7f, why != null ? "<color=#999999>" + why + "</color>" : "<color=#999999>저장하지 않은 진행은 시작 화면으로 나가면 사라집니다</color>");
            Ui.HudText(0f, -1.3f, 12f, 0.7f, "<color=#999999>" + (GameSettings.AutoSave ? "자동 저장: 새벽마다 (적이 없을 때)" : "자동 저장: 꺼짐") + "</color>");
        }
    }
}
