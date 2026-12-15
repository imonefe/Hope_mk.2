using UnityEngine;
using UnityEngine.InputSystem;

namespace Tetrinia.View
{
    /// <summary>그래픽 도우미. 색 박스, 도트 그림 한 장, 반복 타일을 만든다.</summary>
    public static class Gfx
    {
        static Sprite white;
        static Material material;
        static bool materialTried;

        public static Sprite White
        {
            get
            {
                if (white == null)
                {
                    var tex = new Texture2D(1, 1);
                    tex.filterMode = FilterMode.Point;
                    tex.SetPixel(0, 0, Color.white);
                    tex.Apply();
                    white = Sprite.Create(tex, new Rect(0, 0, 1, 1), new Vector2(0.5f, 0.5f), 1f);
                }
                return white;
            }
        }

        /// <summary>조명이 없어도 보이도록 Unlit 재질을 쓴다. 못 찾으면 기본 재질을 그대로 둔다.</summary>
        public static void ApplyMaterial(SpriteRenderer sr)
        {
            if (!materialTried)
            {
                materialTried = true;
                var shader = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
                if (shader == null) shader = Shader.Find("Sprites/Default");
                if (shader != null) material = new Material(shader);
            }
            if (material != null) sr.sharedMaterial = material;
        }

        public static SpriteRenderer Box(string name, Transform parent, Vector2 pos, Vector2 size, Color color, int order)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(pos.x, pos.y, 0f);
            go.transform.localScale = new Vector3(size.x, size.y, 1f);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = White;
            sr.color = color;
            sr.sortingOrder = order;
            ApplyMaterial(sr);
            return sr;
        }

        /// <summary>도트 그림 한 장. 크기는 그림 그대로(16px = 1칸)이고, 위치는 그림의 피벗 기준이다.</summary>
        public static SpriteRenderer SpriteBox(string name, Transform parent, Sprite sprite, Vector2 pos, int order)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(pos.x, pos.y, 0f);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.sortingOrder = order;
            ApplyMaterial(sr);
            return sr;
        }

        /// <summary>도트 타일을 size(칸)만큼 반복해 까는 판. 그림의 피벗이 가운데면 pos가 가운데, 바닥이면 pos가 아래 변의 가운데다.</summary>
        public static SpriteRenderer Tiled(string name, Transform parent, Sprite sprite, Vector2 pos, Vector2 size, int order)
        {
            var sr = SpriteBox(name, parent, sprite, pos, order);
            sr.drawMode = SpriteDrawMode.Tiled;
            sr.tileMode = SpriteTileMode.Continuous;
            sr.size = size;
            return sr;
        }

        public static Transform Group(string name, Transform parent, Vector2 pos)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(pos.x, pos.y, 0f);
            return go.transform;
        }

        public static SpriteRenderer TextureQuad(string name, Transform parent, Texture2D tex, int order)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 1f);
            sr.sortingOrder = order;
            ApplyMaterial(sr);
            return sr;
        }

        public static Color32 Dim(Color32 c, float k)
        {
            return new Color32((byte)(c.r * k), (byte)(c.g * k), (byte)(c.b * k), c.a);
        }
    }

    /// <summary>임시 UI 도우미. 화면 좌표 변환, 글자 스타일, 마우스 입력을 모아 둔다.</summary>
    public static class Ui
    {
        public const float HalfWidth = 20f, HalfHeight = 11.25f;   // 640×360 기준, 16px = 1유닛

        public static Camera Cam;
        public static GUIStyle Label, Centered, Title, Small;
        static Font font;
        static int styledForHeight;

        public static void SetupCamera()
        {
            Cam = Camera.main;
            if (Cam == null)
            {
                var go = new GameObject("Main Camera");
                go.tag = "MainCamera";
                Cam = go.AddComponent<Camera>();
            }
            Cam.orthographic = true;
            Cam.backgroundColor = new Color(0.07f, 0.08f, 0.11f);
            FitCamera();
        }

        /// <summary>고정 화면(시작 화면 등)용: 카메라를 원점에 두고 기준 크기에 맞춘다.</summary>
        public static void FitCamera()
        {
            if (Cam == null) return;
            Cam.transform.position = new Vector3(0f, 0f, -10f);
            Cam.orthographicSize = Mathf.Max(HalfHeight, HalfWidth / Mathf.Max(0.1f, Cam.aspect));
        }

        /// <summary>움직이는 화면(마을 맵)용: 카메라 위치와 확대 정도를 직접 정한다.</summary>
        public static void SetView(float centerX, float centerY, float halfHeight)
        {
            if (Cam == null) return;
            Cam.transform.position = new Vector3(centerX, centerY, -10f);
            Cam.orthographicSize = halfHeight;
        }

        /// <summary>카메라와 상관없이 화면에 고정된 자리. 화면 중심이 (0,0)이고 세로가 22.5칸인 좌표를 쓴다.</summary>
        public static Rect HudRect(float centerX, float centerY, float w, float h)
        {
            float ppu = Screen.height / (2f * HalfHeight);
            float cx = Screen.width / 2f + centerX * ppu, cy = Screen.height / 2f - centerY * ppu;
            return new Rect(cx - w * ppu / 2f, cy - h * ppu / 2f, w * ppu, h * ppu);
        }

        public static void HudText(float centerX, float centerY, float w, float h, string text)
        {
            GUI.Label(HudRect(centerX, centerY, w, h), text, Centered);
        }

        public static float PixelsPerUnit { get { return Screen.height / (2f * Cam.orthographicSize); } }

        /// <summary>화면 고정 좌표(HudRect)의 1유닛이 몇 픽셀인지.</summary>
        public static float PixelsPerUnitHud { get { return Screen.height / (2f * HalfHeight); } }

        public static Vector2 ToGui(Vector3 world)
        {
            Vector3 sp = Cam.WorldToScreenPoint(world);
            return new Vector2(sp.x, Screen.height - sp.y);
        }

        public static Rect GuiRect(float worldCenterX, float worldCenterY, float worldW, float worldH)
        {
            Vector2 c = ToGui(new Vector3(worldCenterX, worldCenterY, 0f));
            float ppu = PixelsPerUnit;
            return new Rect(c.x - worldW * ppu / 2f, c.y - worldH * ppu / 2f, worldW * ppu, worldH * ppu);
        }

        /// <summary>OnGUI 안에서만 부른다.</summary>
        public static void EnsureStyles()
        {
            if (Label != null && styledForHeight == Screen.height) return;
            styledForHeight = Screen.height;
            if (font == null)
                font = Font.CreateDynamicFontFromOSFont(new[] { "Malgun Gothic", "맑은 고딕", "Apple SD Gothic Neo", "Arial" }, 16);
            int size = Mathf.Max(10, Mathf.RoundToInt(Screen.height / 52f));

            Label = new GUIStyle(GUI.skin.label);
            Label.font = font; Label.fontSize = size; Label.richText = true; Label.wordWrap = true;
            Label.alignment = TextAnchor.UpperLeft;
            Label.normal.textColor = Color.white;

            Centered = new GUIStyle(Label);
            Centered.alignment = TextAnchor.MiddleCenter;
            Centered.wordWrap = false;
            Centered.clipping = TextClipping.Overflow;

            Small = new GUIStyle(Centered);
            Small.fontSize = Mathf.Max(9, Mathf.RoundToInt(size * 0.8f));

            Title = new GUIStyle(Centered);
            Title.fontSize = size * 3;
            Title.fontStyle = FontStyle.Bold;
        }

        public static void Text(float worldX, float worldY, float worldW, float worldH, string text)
        {
            GUI.Label(GuiRect(worldX, worldY, worldW, worldH), text, Centered);
        }

        public static void Fill(Rect r, Color c)
        {
            var old = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = old;
        }

        public static void Button(Rect r, string text, Color background)
        {
            Fill(r, background);
            GUI.Label(r, "<b>" + text + "</b>", Centered);
        }

        /// <summary>마우스 위치. 화면(GUI) 좌표와 월드 좌표.</summary>
        public static bool MousePosition(out Vector2 gui, out Vector2 world)
        {
            gui = Vector2.zero; world = Vector2.zero;
            var mouse = Mouse.current;
            if (mouse == null || Cam == null) return false;
            Vector2 sp = mouse.position.ReadValue();
            gui = new Vector2(sp.x, Screen.height - sp.y);
            Vector3 wp = Cam.ScreenToWorldPoint(new Vector3(sp.x, sp.y, 10f));
            world = new Vector2(wp.x, wp.y);
            return true;
        }

        /// <summary>이번 프레임에 왼쪽 클릭이 있었으면 화면(GUI) 좌표와 월드 좌표를 돌려준다.</summary>
        public static bool Clicked(out Vector2 gui, out Vector2 world)
        {
            gui = Vector2.zero; world = Vector2.zero;
            var mouse = Mouse.current;
            if (mouse == null || Cam == null || !mouse.leftButton.wasPressedThisFrame) return false;
            Vector2 sp = mouse.position.ReadValue();
            gui = new Vector2(sp.x, Screen.height - sp.y);
            Vector3 wp = Cam.ScreenToWorldPoint(new Vector3(sp.x, sp.y, 10f));
            world = new Vector2(wp.x, wp.y);
            return true;
        }
    }
}
