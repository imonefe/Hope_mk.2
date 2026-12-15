using System.IO;
using UnityEngine;
using Tetrinia.Village;

namespace Tetrinia.View
{
    /// <summary>설정 값. PlayerPrefs에 저장되어 다음 실행에도 남는다.</summary>
    public static class GameSettings
    {
        public static bool Fullscreen;
        public static int Resolution = 1;
        public static bool AutoSave = true;
        public static bool StartPaused = true;

        public static readonly int[] Widths = { 1280, 1600, 1920, 2560 };
        public static readonly int[] Heights = { 720, 900, 1080, 1440 };

        public static void Load()
        {
            Fullscreen = PlayerPrefs.GetInt("fullscreen", 0) == 1;
            Resolution = Mathf.Clamp(PlayerPrefs.GetInt("resolution", 1), 0, Widths.Length - 1);
            AutoSave = PlayerPrefs.GetInt("autosave", 1) == 1;
            StartPaused = PlayerPrefs.GetInt("startPaused", 1) == 1;
        }

        public static void Save()
        {
            PlayerPrefs.SetInt("fullscreen", Fullscreen ? 1 : 0);
            PlayerPrefs.SetInt("resolution", Resolution);
            PlayerPrefs.SetInt("autosave", AutoSave ? 1 : 0);
            PlayerPrefs.SetInt("startPaused", StartPaused ? 1 : 0);
            PlayerPrefs.Save();
        }

        /// <summary>화면 모드와 해상도를 적용한다 (에디터의 Game 창에서는 바뀌지 않는다).</summary>
        public static void Apply()
        {
            Screen.SetResolution(Widths[Resolution], Heights[Resolution],
                Fullscreen ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed);
        }
    }

    /// <summary>저장 파일 한 칸 (persistentDataPath/save.json). 내용은 World.ToSave()를 JsonUtility로 바꾼 글자다.</summary>
    public static class SaveSystem
    {
        static string FilePath { get { return Path.Combine(Application.persistentDataPath, "save.json"); } }

        public static bool HasSave { get { return File.Exists(FilePath); } }

        public static void Save(World world)
        {
            File.WriteAllText(FilePath, JsonUtility.ToJson(world.ToSave()));
        }

        public static SaveData Peek()
        {
            if (!HasSave) return null;
            try { return JsonUtility.FromJson<SaveData>(File.ReadAllText(FilePath)); }
            catch (System.Exception e) { Debug.LogWarning("저장 파일을 읽지 못했습니다: " + e.Message); return null; }
        }

        public static World Load()
        {
            var data = Peek();
            return data == null ? null : World.FromSave(data, System.Environment.TickCount & 0xFFFF);
        }
    }

    /// <summary>
    /// 설정 창. 시작 화면과 게임 중 메뉴가 함께 쓴다. 화면 고정 좌표(Ui.HudRect)로 그리고,
    /// 클릭은 그리는 쪽의 Update에서 Click()으로 넘겨받는다 (다른 창과 같은 방식).
    /// </summary>
    public class SettingsPanel
    {
        public bool Open;

        static Rect Back() { return Ui.HudRect(0f, 0f, 22f, 11f); }
        static Rect Choice(int row, int i, int count)
        {
            float w = count == 4 ? 3.3f : 5.4f, gap = 0.2f;
            float total = count * w + (count - 1) * gap;
            return Ui.HudRect(-1.6f - total / 2f + w / 2f + i * (w + gap) + 4.5f, 3.0f - row * 1.4f, w, 0.9f);
        }
        static Rect CloseRect() { return Ui.HudRect(0f, -4.3f, 6f, 0.9f); }

        static readonly string[] Labels = { "화면 모드", "해상도", "자동 저장 (새벽마다)", "새로 시작·불러온 직후 시간" };

        /// <summary>클릭을 처리한다. 창 안을 눌렀으면 true.</summary>
        public bool Click(Vector2 gui)
        {
            if (!Open) return false;
            if (CloseRect().Contains(gui)) { Open = false; GameSettings.Save(); return true; }
            for (int i = 0; i < 2; i++)
                if (Choice(0, i, 2).Contains(gui)) { GameSettings.Fullscreen = i == 1; GameSettings.Save(); GameSettings.Apply(); return true; }
            for (int i = 0; i < GameSettings.Widths.Length; i++)
                if (Choice(1, i, 4).Contains(gui)) { GameSettings.Resolution = i; GameSettings.Save(); GameSettings.Apply(); return true; }
            for (int i = 0; i < 2; i++)
                if (Choice(2, i, 2).Contains(gui)) { GameSettings.AutoSave = i == 0; GameSettings.Save(); return true; }
            for (int i = 0; i < 2; i++)
                if (Choice(3, i, 2).Contains(gui)) { GameSettings.StartPaused = i == 0; GameSettings.Save(); return true; }
            return Back().Contains(gui);
        }

        public void Draw()
        {
            if (!Open) return;
            Ui.Fill(new Rect(0, 0, Screen.width, Screen.height), new Color(0f, 0f, 0f, 0.5f));
            Ui.Fill(Back(), new Color(0.06f, 0.07f, 0.1f, 0.97f));
            Ui.HudText(0f, 4.6f, 20f, 1f, "<b>설정</b>");
            for (int row = 0; row < Labels.Length; row++)
                Ui.HudText(-7.2f, 3.0f - row * 1.4f, 7f, 0.9f, Labels[row]);
            Option(0, 0, 2, "창 모드", !GameSettings.Fullscreen);
            Option(0, 1, 2, "전체 화면", GameSettings.Fullscreen);
            for (int i = 0; i < GameSettings.Widths.Length; i++)
                Option(1, i, 4, GameSettings.Widths[i] + "×" + GameSettings.Heights[i], GameSettings.Resolution == i);
            Option(2, 0, 2, "켬", GameSettings.AutoSave);
            Option(2, 1, 2, "끔", !GameSettings.AutoSave);
            Option(3, 0, 2, "멈춘 채로", GameSettings.StartPaused);
            Option(3, 1, 2, "바로 흐르게", !GameSettings.StartPaused);
            Ui.HudText(0f, -2.8f, 20f, 0.8f, "<color=#999999>해상도와 화면 모드는 빌드한 게임에서 바뀝니다 (에디터의 Game 창은 그대로).</color>");
            Ui.Button(CloseRect(), "닫기", new Color(0.25f, 0.25f, 0.28f, 0.95f));
        }

        static void Option(int row, int i, int count, string label, bool on)
        {
            Ui.Button(Choice(row, i, count), on ? "▶ " + label : label,
                on ? new Color(0.75f, 0.6f, 0.1f, 0.95f) : new Color(0.2f, 0.21f, 0.26f, 0.95f));
        }
    }
}
