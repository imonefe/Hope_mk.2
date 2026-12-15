using System.Collections.Generic;

namespace Tetrinia.EditorTools
{
    /// <summary>
    /// 맵에 쓰는 도트 그림의 목록과 규격. ArtRaw 폴더에 이 이름(확장자 .png)으로 원본을 넣으면 정리 도구가 이 크기로 맞춘다.
    /// 16px = 1칸. 반복 타일은 가장자리가 이어지게 맞춘다.
    /// </summary>
    public static class ArtSpecs
    {
        const ArtAnchor Bottom = ArtAnchor.Bottom, Center = ArtAnchor.Center, Top = ArtAnchor.Top;
        const ArtFit One = ArtFit.Sprite, RepX = ArtFit.RepeatX, RepY = ArtFit.RepeatY, RepXY = ArtFit.RepeatXY;

        public static readonly ArtSpec[] All =
        {
            // 캐릭터는 키 약 48px(3칸), 약 3등신. 캔버스 32×48, 무기를 든 캐릭터는 48×48. 큰 적은 키 60~64px.
            // 크기는 그림 생성 격자와 같다 (세로 그림 1024×1536 → 2:3, 정사각 1024×1024 → 1:1, 가로 그림 1536×1024 → 3:2)
            // 주민
            new ArtSpec("unit_shieldbearer", "방패병", 32, 48, Bottom, One, false, true),
            new ArtSpec("unit_squire", "견습 기사", 48, 48, Bottom, One, false, true),
            new ArtSpec("unit_runecaster", "마법사", 48, 48, Bottom, One, false, true),
            new ArtSpec("unit_dualblade", "쌍검 도적", 32, 48, Bottom, One, false, true),
            new ArtSpec("unit_archer", "궁수", 32, 48, Bottom, One, false, true),
            new ArtSpec("unit_adel", "아델 (처음 주민)", 22, 60, Bottom, One, false, true),
            new ArtSpec("portrait_adel", "아델 초상화", 46, 50, Bottom, One, false, true),
            // 밤의 습격자
            new ArtSpec("enemy_skeleton_shield", "해골 방패병", 32, 48, Bottom, One, false, true),
            new ArtSpec("enemy_ogre", "오우거", 48, 72, Bottom, One, false, true),
            new ArtSpec("enemy_goblin_raider", "고블린 약탈자", 32, 48, Bottom, One, false, true),
            new ArtSpec("enemy_goblin_archer", "고블린 궁수", 32, 48, Bottom, One, false, true),
            // 지하 괴물
            new ArtSpec("cave_worm", "땅굴 벌레", 48, 32, Bottom, One, false, true),
            new ArtSpec("cave_spider", "동굴 거미", 48, 32, Bottom, One, false, true),
            new ArtSpec("cave_mushroom", "독버섯 정령", 32, 48, Bottom, One, false, true),
            // 건물: 캐릭터 키의 2~2.5배 (96~120px)
            new ArtSpec("bld_guild", "길드", 168, 112, Bottom, One, false, true),
            new ArtSpec("bld_lodging", "숙소", 144, 96, Bottom, One, false, true),
            new ArtSpec("bld_training", "훈련장", 144, 96, Bottom, One, false, true),
            new ArtSpec("bld_school", "학교", 144, 96, Bottom, One, false, true),
            new ArtSpec("bld_church", "교회", 112, 112, Bottom, One, false, true),
            new ArtSpec("bld_dining", "식당", 128, 80, Bottom, One, false, true),
            new ArtSpec("bld_playground", "놀이터", 128, 64, Bottom, One, false, true),
            new ArtSpec("bld_forge", "대장간", 128, 96, Bottom, One, false, true),
            new ArtSpec("bld_relic", "유물 창고", 112, 112, Bottom, One, false, true),
            new ArtSpec("bld_core", "신상", 47, 109, Bottom, One, false, true),
            // 자원: 나무는 캐릭터 키의 2배, 바위와 광맥은 허리 높이(약 24px)
            new ArtSpec("res_tree", "나무", 64, 96, Bottom, One, false, true),
            new ArtSpec("res_rock", "바위", 36, 24, Bottom, One, false, true),
            new ArtSpec("res_vein_stone", "돌 광맥", 36, 24, Bottom, One, false, true),
            new ArtSpec("res_vein_iron", "철 광맥", 36, 24, Bottom, One, false, true),
            // 땅 타일
            new ArtSpec("tile_soil", "흙", 16, 16, Center, RepXY, true, false),
            new ArtSpec("tile_grass_top", "잔디 윗면", 16, 8, Top, RepX, false, false),
            new ArtSpec("tile_cave_wall", "굴 안쪽 벽", 16, 16, Center, RepXY, true, false),
            new ArtSpec("tile_cave_floor", "굴 바닥", 16, 4, Top, RepX, false, false),
            new ArtSpec("tile_bedrock", "기반암", 16, 16, Center, RepXY, true, false),
            new ArtSpec("tile_ladder", "사다리", 8, 16, Center, RepY, false, false),
            // 하늘과 배경
            new ArtSpec("sky_sun", "해", 24, 24, Center, One, false, false),
            new ArtSpec("sky_moon", "달", 16, 16, Center, One, false, false),
            new ArtSpec("bg_far", "먼 산과 숲", 640, 96, Bottom, RepX, false, true),
        };

        static Dictionary<string, ArtSpec> byId;

        public static ArtSpec Find(string id)
        {
            if (byId == null)
            {
                byId = new Dictionary<string, ArtSpec>();
                foreach (var s in All) byId[s.Id] = s;
            }
            ArtSpec spec;
            return byId.TryGetValue(id, out spec) ? spec : null;
        }
    }
}
