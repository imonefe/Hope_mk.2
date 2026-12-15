using System;
using System.Collections.Generic;
using UnityEngine;

namespace Tetrinia.View
{
    /// <summary>
    /// 도트 그림을 한곳에서 불러온다. Assets/Resources/Art/&lt;분류&gt;/&lt;이름&gt;.png를 읽고, 없으면 null을 돌려준다.
    /// 한 번 찾아본 이름은 (없었다는 사실까지) 기억한다. 그림이 없으면 화면 쪽은 지금처럼 색 박스로 그린다.
    /// 그림 정리는 에디터 메뉴 Tetrinia > Art > Process Raw가 한다 (ArtRaw 폴더의 원본 → 이 폴더).
    /// </summary>
    public static class ArtLibrary
    {
        public const int PixelsPerUnit = 16;     // 16px = 1칸
        public const string ResourceRoot = "Art";

        static readonly Dictionary<string, Sprite> cache = new Dictionary<string, Sprite>();

        /// <summary>
        /// 이 프로젝트는 Play를 누를 때 도메인을 다시 불러오지 않으므로(Enter Play Mode 설정) 정적 변수가 남는다.
        /// Play마다 기억을 비워서, 그사이 새로 정리한 그림이 바로 보이게 한다.
        /// </summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetCache() { cache.Clear(); }

        /// <summary>파일 이름의 앞부분으로 분류 폴더를 정한다.</summary>
        public static string Folder(string id)
        {
            if (Starts(id, "unit_") || Starts(id, "enemy_") || Starts(id, "cave_")) return "Units";
            if (Starts(id, "bld_")) return "Buildings";
            if (Starts(id, "portrait_")) return "Portraits";
            if (Starts(id, "res_")) return "Nodes";
            if (Starts(id, "tile_")) return "Tiles";
            if (Starts(id, "sky_") || Starts(id, "bg_")) return "Sky";
            return "Misc";
        }

        static bool Starts(string s, string prefix) { return s.StartsWith(prefix, StringComparison.Ordinal); }

        public static Sprite Get(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            Sprite s;
            if (cache.TryGetValue(id, out s)) return s;
            s = Resources.Load<Sprite>(ResourceRoot + "/" + Folder(id) + "/" + id);
            cache[id] = s;
            return s;
        }

        /// <summary>그림의 크기 (칸 단위).</summary>
        public static Vector2 Size(Sprite s)
        {
            return new Vector2(s.rect.width / s.pixelsPerUnit, s.rect.height / s.pixelsPerUnit);
        }
    }
}
