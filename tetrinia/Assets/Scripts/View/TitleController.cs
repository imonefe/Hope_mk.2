using UnityEngine;
using UnityEngine.InputSystem;

namespace Tetrinia.View
{
    /// <summary>시작 화면: 새로 하기, 이어 하기(저장이 있을 때), 실험용 맵, 설정, 끝내기.</summary>
    public class TitleController : MonoBehaviour
    {
        public GameFlow Flow;

        readonly SettingsPanel settings = new SettingsPanel();
        string message; float messageTime;
        Village.SaveData save;

        static Rect ButtonRect(int i) { return Ui.HudRect(0f, -0.6f - i * 1.35f, 9f, 1.05f); }

        void Start()
        {
            Ui.SetupCamera();
            Ui.Cam.backgroundColor = new Color(0.05f, 0.06f, 0.1f);
            save = SaveSystem.Peek();
        }

        void Update()
        {
            Ui.FitCamera();
            if (messageTime > 0f) messageTime -= Time.unscaledDeltaTime;
            var kb = Keyboard.current;
            if (kb != null && kb.escapeKey.wasPressedThisFrame && settings.Open) { settings.Open = false; GameSettings.Save(); }

            Vector2 gui, world;
            if (!Ui.Clicked(out gui, out world)) return;
            if (settings.Click(gui)) return;
            if (ButtonRect(0).Contains(gui)) { Flow.NewGame(); return; }
            if (ButtonRect(1).Contains(gui))
            {
                if (save == null) { message = "저장된 게임이 없습니다"; messageTime = 2f; }
                else if (!Flow.ContinueGame()) { message = "저장 파일을 불러오지 못했습니다"; messageTime = 3f; }
                return;
            }
            if (ButtonRect(2).Contains(gui)) { Flow.NewSandbox(); return; }
            if (ButtonRect(3).Contains(gui)) { settings.Open = true; return; }
            if (ButtonRect(4).Contains(gui)) Application.Quit();
        }

        void OnGUI()
        {
            if (Ui.Cam == null) return;
            Ui.EnsureStyles();
            GUI.Label(Ui.HudRect(0f, 5.2f, 30f, 3f), "테트리니아", Ui.Title);
            Ui.HudText(0f, 3.2f, 30f, 0.9f, "<color=#999999>(가제)  신상 하나와 주민 한 명에서 시작하는 마을</color>");

            var gold = new Color(0.75f, 0.6f, 0.1f, 0.95f);
            var gray = new Color(0.22f, 0.23f, 0.28f, 0.95f);
            Ui.Button(ButtonRect(0), "새로 하기", gold);
            Ui.Button(ButtonRect(1), save != null ? "이어 하기  <color=#DDDDDD>(" + save.Day + "일차, " + save.SavedAt + ")</color>" : "<color=#777777>이어 하기 (저장 없음)</color>", save != null ? gray : new Color(0.12f, 0.12f, 0.15f, 0.95f));
            Ui.Button(ButtonRect(2), "실험용 맵  <color=#BBBBBB>(시험용 마을)</color>", new Color(0.2f, 0.35f, 0.45f, 0.95f));
            Ui.Button(ButtonRect(3), "설정", gray);
            Ui.Button(ButtonRect(4), "끝내기", gray);
            if (messageTime > 0f) Ui.HudText(0f, -8.0f, 20f, 0.9f, "<color=#FF9988>" + message + "</color>");
            settings.Draw();
        }
    }
}
